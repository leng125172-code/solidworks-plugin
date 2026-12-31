using Environment=System.Environment;
using System;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SWOffline.Profiles;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
#if ENGINEER_BUILD
        const int ReviewGroupId=17330866;
#else
        const int ReviewGroupId=17330865;
#endif
        ISldWorks application;
        ICommandManager manager;
        bool ownsGroup,reviewing;

#if ENGINEER_BUILD
        // Read-only automation discovery. IDs are allocated by this CAD session.
        string commands;
        public string CommandIds()=>application==null?"":commands;
#endif
        void RegisterReview(ISldWorks sw,int cookie){
            application=sw;
            manager=sw.GetCommandManager(cookie);
            if(manager.GetCommandGroup(ReviewGroupId)!=null)
                throw new InvalidOperationException("Group already in use");
            int errors=0;
            var group=manager.CreateCommandGroup2(ReviewGroupId,"安装板助手",
                "检查当前图纸的尺寸标注","安装板助手",-1,true,ref errors);
            if(group==null)throw new InvalidOperationException("Command group");
            ownsGroup=true;
            var item=group.AddCommandItem2("复核当前图纸",-1,"查找文字重叠、尺寸压线和失去关联的标注",
                "尺寸复核",-1,nameof(ReviewSheet),nameof(CanReview),1,1);
            var profiles=group.AddCommandItem2("模板配置",-1,"管理图框、比例、标注样式和标题栏映射",
                "模板配置",-1,nameof(ConfigureProfiles),nameof(CanConfigure),2,1);
            var draft=group.AddCommandItem2("出图、补标与另存",-1,"打开零件、工程图，或在装配体中选择零件出图。再次点击复核并另存",
                "坐标补标",-1,nameof(DraftCommand),nameof(CanDraft),3,1);
            group.HasToolbar=false;
            group.HasMenu=true;
            if(draft<0 || item<0 || profiles<0 || !group.Activate() || group.get_CommandID(draft)<=0 || group.get_CommandID(item)<=0 || group.get_CommandID(profiles)<=0)
                throw new InvalidOperationException("Review command");
#if ENGINEER_BUILD
            commands=string.Join(",",group.get_CommandID(profiles),group.get_CommandID(item),group.get_CommandID(draft));
#endif
            Mark("profiles-command",group.get_CommandID(profiles)+" "+Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"));
            Mark("review-command",group.get_CommandID(item).ToString());
            Mark("draft-command",group.get_CommandID(draft).ToString());
        }
        bool RemoveReview(){
            // Detach first so reentrant command callbacks cannot reuse the manager.
            var local=manager;
            var remove=ownsGroup;
            pending=null;
            ownsGroup=false;
            manager=null;
            application=null;
            bool ok=false;
            try {
                ok=!remove || local.RemoveCommandGroup2(ReviewGroupId,false)==1;
            } catch { ok=false; }
            finally {
                // Balance only the one GetCommandManager(cookie) acquired by this add-in.
                // Never final-release the application, documents or shared geometry.
                try {
                    if(local!=null && Marshal.IsComObject(local))Marshal.ReleaseComObject(local);
                } catch { ok=false; }
            }
            return ok;
        }

        static string TemplateSeed(){
#if ENGINEER_BUILD
            return Path.Combine(Path.GetDirectoryName(typeof(Probe).Assembly.Location),"templates.json");
#else
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SWOffline","templates.json");
#endif
        }
        internal static string ProfilePath(){
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if !ENGINEER_BUILD
            Guid run;
            if(Guid.TryParseExact(Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out run))
                return Path.Combine(local,"SWOffline","fixtures",run.ToString("N"),"profiles.json");
#endif
            return Path.Combine(local,"SWPlateAssistant","profiles.json");
        }
        internal static SheetZones MatchZones(IDrawingDoc drawing,DrawingProfile profile){
            if(profile.frameMm==0 && profile.reserved.Count==0)return null;
            var sheet=(ISheet)drawing.GetCurrentSheet();
            double w=0,h=0;
            sheet.GetSize(ref w,ref h);
            var zones=profile.Zones();
            if(!zones.Fits(w*1000,h*1000))return null;
            var actual=sheet.GetTemplateName();
            try{
                return string.Equals(actual,DrawingProfile.Resolve(profile.format,true),StringComparison.OrdinalIgnoreCase)?zones:null;
            }catch(InvalidDataException){return null;}
        }
        public int CanConfigure()=>!reviewing && application!=null?1:0;
        public void ConfigureProfiles(){
            if(CanConfigure()!=1)return;
            reviewing=true;
            try{
                var seed=TemplateSeed();
                var store=new ProfileStore(ProfilePath());
                var owner=new Owner(((IFrame)application.Frame()).GetHWndx64());
                var data=store.LoadForEditor(seed,()=>MessageBox.Show(owner,
                    "个人配置缺失或损坏。打开上次备份供核对？保存才会恢复，取消保留现场。",
                    "恢复模板配置",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
                if(data==null)return;
                using(var editor=new ProfileEditor(store,data))editor.ShowDialog(owner);
            }catch(InvalidDataException ex){
                MessageBox.Show(ex.Message,"模板配置未打开",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }catch{MessageBox.Show("模板配置未能打开，原配置已保留。","安装板助手",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            finally{reviewing=false;}
        }
        public int CanReview(){
            try {return !reviewing && application?.IActiveDoc2 is IDrawingDoc ? 1:0;}
            catch {return 0;}
        }
        sealed class Owner : IWin32Window {
            public IntPtr Handle {get;}
            public Owner(long handle){Handle=new IntPtr(handle);}
        }
        // A reopened file has no pending draft or cached design stamp.
        // Check its native notes against the current configuration, read only.
        System.Collections.Generic.Dictionary<string,double> ReviewScheduledNotes(IModelDoc2 doc,IDrawingDoc drawing,SheetZones zones,DrawingProfile profile){
            var inspected=new System.Collections.Generic.HashSet<IModelDoc2>();
            var sheet=(IView)drawing.GetFirstView();
            bool HasCallout(){
                for(var item=(IView)sheet.GetNextView();item!=null;item=(IView)item.GetNextView())
                    if(PlateCoordinates.All(item).Any(d=>d.IsHoleCallout()))return true;
                return false;
            }
            var callouts=new Lazy<bool>(HasCallout);
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView()){
                if(!(v.ReferencedDocument is IPartDoc) || string.IsNullOrWhiteSpace(v.ReferencedConfiguration))continue;
                var part=(IModelDoc2)v.ReferencedDocument;
                SectionRoute(part,v.ReferencedConfiguration,doc,true);
                bool scheduled=ModelHoleSchedule.HasSchedule(part,v.ReferencedConfiguration);
                if(!scheduled && !inspected.Add(part))
                    continue;
                Require(part.ConfigurationManager.ActiveConfiguration.Name==v.ReferencedConfiguration,
                    "H20 当前零件配置与工程图不同，无法核对孔注。");
                var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
                if(!scheduled && (bodies==null || bodies.Length!=1))continue;
                Require(bodies!=null && bodies.Length==1,"H20 无法确认逐孔清单对应的单实体。");
                var body=(IBody2)bodies[0];
                Require(!LayeredReader.Candidate(body,scheduled,out bool roundOpening),
                    "G73 检测到可能的综合板结构，缺少交付摘要。请从已有图补标入口重新核对槽窗、加工面及剖视后另存。");
                if(!scheduled && !roundOpening && !callouts.Value)continue;
                var views=new PlateViews(drawing,true,true);
                var pattern=new Pattern(views.Main);
                if(scheduled)Require(pattern.Scheduled!=null,"H20 逐孔清单与工程图不匹配。");
                int required=pattern.Scheduled?.Length??pattern.Holes.Length;
                PlateConsent.CheckCoverage(views.Main.Name,required,callouts.Value);
                CheckPlateNotes(views,pattern,true);
                if(pattern.Rear)PlateViews.CheckRearEdges(views.Main);
                if(!scheduled)return null;
                if(pattern.Scheduled.Any(b=>b.Size.Compound)){
                    ModelHoleSchedule.SealCopy(doc,pattern.HoleStamp,false);
                    PlateConsent.Side(views.Side!=null,views.Main.Name);
                    views.Thickness(doc,false);
                    for(int axis=0;axis<2;axis++)
                        Require(PlateCoordinates.MatchesAxis(application,views.Main,axis,pattern.Datum[axis],
                            pattern.Locations(axis),pattern.Datum,pattern.Far),"组合孔坐标引用与模型不一致。");
                }
                if(pattern.Scheduled.Any(b=>b.Size.NeedsSection)){
                    if(pattern.Slot==null && SheetPlan.ThreeViewPlate(pattern.Scheduled) && views.All.Count==3){
                        ModelHoleSchedule.SealCopy(doc,pattern.HoleStamp,false);
                        ModelHoleSchedule.CheckThreeViews(views,pattern.Scheduled,pattern.HoleStamp);
                        views.Thickness(doc,false);
                        return null;
                    }
                    var reopened=new Draft{Document=doc,Profile=profile,Drills=ExistingDrills(views,pattern.Scheduled)};
                    CheckDrillCuts(reopened,views,pattern.Scheduled,zones,false);
                    return DrillReferences(reopened,views);
                }
                return null;
            }
            return null;
        }

        public void ReviewSheet(){
            if(CanReview()!=1)return;
            reviewing=true;
            try {
                var doc=application.IActiveDoc2;
                var drawing=(IDrawingDoc)doc;
                var seed=TemplateSeed();
                var set=new ProfileStore(ProfilePath()).Load(seed);
                var profile=pending!=null && ReferenceEquals(pending.Document,doc)?pending.Profile:set.profiles.Single(p=>p.name==set.Default);
                var zones=MatchZones(drawing,profile);
                var expected=pending!=null && IsCurrent(pending)?pending.ExpectedLabels:null;
                bool drill=pending?.Drills!=null && IsCurrent(pending);
                System.Collections.Generic.Dictionary<string,double> refs=null;
                var indices=new System.Collections.Generic.List<DetailIndex>();
                string drillIssue=null;
                bool current=pending!=null && IsCurrent(pending);
                bool layered=current && (pending.Layers!=null || pending.Axial!=null);
                try{
                    ModelHoleSchedule.CheckSeal(doc,current?pending.HoleStamp:null);
                    if(!current && DesignValue(doc,"",SectionDesign.Layers)!=null){
                        layered=true;
                        refs=ReviewDeliveredLayers(doc,profile,zones);
                    }else if(!current && DesignValue(doc,"",AxialKey)!=null){
                        ReviewDeliveredAxial(doc,profile,zones);
                        layered=true;
                    }else if(current && pending.Shaft!=null)CheckShaft(doc,pending,out _,indices);
                    else if(!current && DesignValue(doc,"",ShaftKey)!=null)CheckShaft(doc,null,out _,indices);
                    else if(current && pending.Groove!=null){
                        CheckGroove(doc,pending,out _);
                        Require(pending.GrooveRecord!=null,"G46 缺少双端槽设计记录。");
                    }else if(!current && DesignValue(doc,"",GrooveKey)!=null)CheckGroove(doc,null,out _);
                    else if(current && pending.ChannelPreview){
                        CheckChannelDrawing(doc,pending,out _);
                        Require(pending.ChannelRecord!=null,"C46 缺少通道设计记录。");
                    }else if(!current && DesignValue(doc,"",ChannelKey)!=null)CheckChannelDrawing(doc,null,out _);
                    else if(current && pending.Consent!=null){
                        if(pending.Consent.CoordinatesOnly)throw new InvalidDataException(PlateConsent.PreviewReason);
                        VerifyPlate(pending,zones);
                        if(drill)refs=DrillReferences(pending,new PlateViews(drawing,allowBack:true,allowSections:true));
                    }
                    else if(!current)refs=ReviewScheduledNotes(doc,drawing,zones,profile);
                    else if(layered){
                        Require(pending.Ready,"G57 预览未完成。");
                        if(pending.Axial!=null)CheckAxial(pending);else refs=CheckLayers(pending);
                    }
                }catch(InvalidDataException e){drillIssue=e.Message;}
                catch(InvalidOperationException){drillIssue="H20 无法唯一核对逐孔清单和工程图引用。";}
                catch(COMException){drillIssue="H20 逐孔设计或孔注读取失败，请解析引用后重试。";}
                var data=SheetReview.Read(drawing,zones,profile.clearanceMm,expected,drill || layered ||
                    refs!=null,refs,profile.decimals,indices);
                if(drillIssue!=null)data.Add(drillIssue);
                // Layer and axial reopen paths already validate their own title links.
                if(!current && !layered && profile.fields.Count>0){
                    try{TitleFields.ReviewReopened(doc,profile);}
                    catch(InvalidDataException e){data.Add(e.Message);}
                    catch(COMException){data.Add("T04 标题栏读取失败，请解析视图引用后重新复核。");}
                }
                if(profile.fourCorners && zones==null)data.Add("四角模板与当前纸幅或图纸格式不匹配，无法复核四区。");
                if(current && layered && pending.Ready && data.Count!=pending.Count)
                    data.Add("G57 尺寸数量已变化，请核对新增或缺失项。");
                using(var dialog=new Form{Text="安装板助手 · 当前图纸复核",Width=750,Height=450,
                    StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
                    var title=new Label{Dock=DockStyle.Top,Height=62,Padding=new Padding(10),
                        Text=$"视图 {data.ViewCount}    尺寸 {data.Count}    需要检查 {data.Findings.Count} 项\r\n{(zones==null?"未匹配禁放区，请人工核对图框与标题栏。":"已按模板 "+profile.name+" 检查标注位置。")}请手动核对漏标和加工要求。"};
                    if(data.Findings.Any(f=>f.StartsWith("D01 ",StringComparison.Ordinal)))
                        title.Text+=" D01 原标注已无法定位。";
                    if(drillIssue!=null && (drillIssue.StartsWith("H10 ",StringComparison.Ordinal) ||
                        drillIssue.StartsWith("H42 ",StringComparison.Ordinal))){
                        title.Height+=28;
                        title.Text+="\r\n"+drillIssue;
                    }
                    var list=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
                    list.Items.AddRange(data.Findings.ToArray());
                    if(list.Items.Count==0)list.Items.Add(data.Count==0?"本页没有可检查的尺寸。":"未发现标注冲突。核对无误后，关闭此窗口，在副本中点“出图、补标与另存”。");
                    var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(4)};
                    var close=new Button{Text="关闭",Width=96,Height=30,DialogResult=DialogResult.Cancel};
                    var locate=new Button{Text="定位标注",Width=112,Height=30,Enabled=false};
                    list.SelectedIndexChanged+=(sender,args)=>{
                        int n=list.SelectedIndex;
                        locate.Enabled=n>=0 && n<data.Targets.Count && data.Targets[n].Length>0;
                    };
                    if(data.Findings.Count>0)list.SelectedIndex=0;
                    locate.Click+=(sender,args)=>{
                        try {
                            var targets=data.Targets[list.SelectedIndex];
                            if(!Object.ReferenceEquals(doc,application.IActiveDoc2))
                                throw new InvalidOperationException();
                            doc.ClearSelection2(true);
                            for(int i=0;i<targets.Length;i++){
                                if(!targets[i].Select3(i>0,null))throw new InvalidOperationException();
                            }
                            if(((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)!=targets.Length)
                                throw new InvalidOperationException();
                            doc.ViewZoomToSelection();
                            dialog.DialogResult=DialogResult.OK;
                        } catch {title.Text="定位未完成，请关闭窗口后按标注名称手工核对。";}
                    };
                    list.DoubleClick+=(sender,args)=>locate.PerformClick();
                    footer.Controls.Add(close);footer.Controls.Add(locate);
                    dialog.Controls.Add(list);dialog.Controls.Add(title);dialog.Controls.Add(footer);
                    dialog.CancelButton=close;
                    dialog.ShowDialog(new Owner(((IFrame)application.Frame()).GetHWndx64()));
                }
            } catch {
                MessageBox.Show("复核未完成，请人工检查当前页。","安装板助手",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {reviewing=false;}
        }
    }
}
