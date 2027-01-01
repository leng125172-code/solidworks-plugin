using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Environment=System.Environment;

namespace SWOffline {
    public sealed partial class Probe {
        const string DraftTitle="安装板助手 · 出图、补标与另存";
        sealed class Draft {
            internal string Work,Output,PartSource,PartConfiguration;
            internal IModelDoc2 Document;
            internal SelectedParts Batch;
            internal DrawingProfile Profile;
            internal DrawingFormats Formats=DrawingFormats.Default;
            internal bool Ready,ChannelPreview;
            internal ShaftJob Shaft;
            internal AxialJob Axial;
            internal UndercutProfile Groove;
            internal LayeredPlate Layers;
            internal LayeredCutLayout[] LayerCuts;
            internal int LayerWarnings;
            internal readonly Dictionary<string,string> WidthInfo=new Dictionary<string,string>(StringComparer.Ordinal);
            internal string[] Protected,Positions;
            internal Dictionary<string,string> ExpectedLabels;
            internal int OpeningCount,Count,AddedNotes,AddedThickness,AddedSlot,IsoMode;
            internal string HoleStamp,DrillReview,ChannelRecord,GrooveRecord,AxialLabel;
            internal DrillPlan Drills;
            internal bool HasWindow,ThreeViewAudit;
            internal PlateConsent Consent;
        }
        Draft pending;
        static void Require(bool condition,string reason){
            if(!condition)throw new InvalidDataException(reason);
        }
        DialogResult Ask(string message,string action,string cancel="返回",bool discard=false,bool offerNotes=false,bool offerA3=false,Draft delivery=null){
            bool choose=action==PlatePrompts.Save;
            if(delivery?.Batch!=null)message=delivery.Batch.Progress+"\r\n"+message;
            Require(!choose || delivery!=null,"请重新核对另存文件。");
            string heading=discard?(action==null?"暂时不能另存":"请核对图纸，确认后另存"):
                action=="开始出图"?"确认所选零件和配置":action=="下一份"?"继续出下一份工程图":
                offerNotes?"请确认加工面和坐标原点":action=="确认删除"?"删除后无法恢复副本中的修改":
                action==null?"请检查当前图纸":"请确认加工要求";
            using(var font=new System.Drawing.Font("Microsoft YaHei UI",10f))
            using(var bold=new System.Drawing.Font(font,System.Drawing.FontStyle.Bold))
            using(var form=new Form{Text=DraftTitle,Font=font,StartPosition=FormStartPosition.CenterParent,
                MinimizeBox=false,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
                var owner=new Owner(((IFrame)application.Frame()).GetHWndx64());
                var area=Screen.FromHandle(owner.Handle).WorkingArea;
                int line=Math.Max(21,font.Height);
                int buttonW=Math.Max(148,TextRenderer.MeasureText(PlatePrompts.Save,font).Width+24);
                int width=Math.Min(area.Width-32,Math.Max(line*33,4*(buttonW+8)+32));
                int height=TextRenderer.MeasureText(message,font,new System.Drawing.Size(width-70,0),
                    TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix).Height;
                form.ClientSize=new System.Drawing.Size(width,Math.Min(area.Height-84,Math.Max(line*13,height+line*(choose?13:8))));
                var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(8),
                    FlowDirection=FlowDirection.RightToLeft};
                Button Add(string text,DialogResult result){
                    var b=new Button{Text=text,Width=buttonW,Height=line+15,DialogResult=result};
                    footer.Controls.Add(b);return b;
                }
                form.CancelButton=Add(cancel,DialogResult.Cancel);
                var confirm=action==null?null:Add(action,DialogResult.OK);
                if(offerNotes)Add(PlatePrompts.Annotate,DialogResult.Yes);
                if(offerA3)Add("改用 GB-A3",DialogResult.Retry);
                if(discard)Add(PlatePrompts.Discard,DialogResult.Abort);
                var body=new Panel{Dock=DockStyle.Fill,Padding=new Padding(18,2,12,10),BackColor=System.Drawing.SystemColors.Window};
                var info=new TextBox{Dock=DockStyle.Fill,Text=message,Multiline=true,ReadOnly=true,
                    BackColor=body.BackColor,BorderStyle=BorderStyle.None,WordWrap=true,
                    ScrollBars=ScrollBars.Vertical,TabStop=true,HideSelection=true,AccessibleName=heading};
                body.Controls.Add(info);
                form.Controls.Add(body);
                if(choose){
                    var choices=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,
                        Padding=new Padding(14,2,12,8),BackColor=body.BackColor};
                    var hint=new Label{AutoSize=true,Font=bold,Margin=new Padding(3,4,3,6)};
                    choices.Controls.Add(hint);
                    choices.SetFlowBreak(hint,true);
                    DrawingFormats selected=delivery.Formats;
                    void RefreshChoice(){
                        confirm.Enabled=selected!=DrawingFormats.None;
                        hint.Text=confirm.Enabled?"输出格式（可多选，至少选一项）":"请至少选择一种输出格式，才能另存。";
                    }
                    void Option(string label,DrawingFormats format){
                        var box=new CheckBox{AutoSize=true,FlatStyle=FlatStyle.System,Text=label,
                            Checked=(selected&format)!=0,Margin=new Padding(3,4,11,4)};
                        box.CheckedChanged+=(sender,args)=>{
                            selected=box.Checked?selected|format:selected&~format;
                            RefreshChoice();
                        };
                        choices.Controls.Add(box);
                    }
                    Option(PlatePrompts.SwFile,DrawingFormats.SolidWorks);
                    Option(PlatePrompts.PdfFile,DrawingFormats.Pdf);
                    Option(PlatePrompts.DwgFile,DrawingFormats.Dwg);
                    Option(PlatePrompts.DxfFile,DrawingFormats.Dxf);
                    form.FormClosing+=(sender,e)=>{
                        if(form.DialogResult==DialogResult.OK && selected==DrawingFormats.None)e.Cancel=true;
                        if(selected!=DrawingFormats.None)delivery.Formats=selected;
                    };
                    RefreshChoice();
                    form.Controls.Add(choices);
                }
                form.Controls.Add(new Label{Text=heading,Font=bold,Dock=DockStyle.Top,Height=line+26,
                    Padding=new Padding(16,12,0,0),BackColor=body.BackColor});
                form.Controls.Add(footer);
                form.Shown+=(sender,args)=>{info.Select(0,0);info.ScrollToCaret();};
                return form.ShowDialog(owner);
            }
        }
        static string[] AllSignatures(PlateViews views,string path,Dictionary<string,string> expected=null)=>views.All.SelectMany(v=>
            SignatureOf(v,path,expected).Select(s=>v.Name+"|"+s)).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
        sealed class Pattern {
            internal IEdge[] Holes,Datum,Far=new IEdge[2];
            internal bool Stepped,Rear;
            internal string HoleStamp;
            internal BoreGeometry[] Scheduled;
            internal SlotDimensions Slot;
            internal IEdge[] Locations(int axis)=>Slot==null?Holes:Slot.Locations(axis);
            internal Pattern(IView v,bool beforeHiddenLines=false){
                var edges=((object[])v.GetVisibleEntities2(v.RootDrawingComponent.Component,
                    (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().ToArray();
                var lines=edges.Where(e=>((ICurve)e.GetCurve()).IsLine()).ToArray();
                Holes=edges.Where(e=>((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()==null &&
                    Math.Abs(Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[5])-1)<1e-8).ToArray();
                void CheckCompoundRims(IEdge[] visible){
                    if(Scheduled==null || !Scheduled.Any(b=>b.Size.Compound))return;
                    var body=((object[])((IPartDoc)v.ReferencedDocument).GetBodies2(0,false)).Cast<IBody2>().Single();
                    var height=BoreNotes.FaceHeights(body);
                    foreach(var bore in Scheduled.Where(b=>b.Size.Compound)){
                        // The bottom drill is concentric but is not the edge
                        // the verified design names. Do not fall back to it.
                        bool Match(IEdge e)=>BoreNotes.IsOpening(e,bore,height(bore.Size));
                        Require(BoreGeometry.BoundCompound(bore.Size) && visible.Count(Match)==1 && Holes.Count(Match)==1,
                            $"B19 X={bore.X} Y={bore.Y} 组合螺纹孔缺少唯一可见的加工面外圆。");
                    }
                }
                if(edges.Any(e=>((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()!=null)){
                    var slotRims=Holes;
                    Slot=new SlotDimensions(v,edges);
                    Stepped=Slot.Stepped;Rear=Slot.Rear;Holes=Slot.Holes;Datum=Slot.Datum;Far=Slot.Far;
                    HoleStamp=ModelHoleSchedule.Bind(v,Slot.Bores);
                    if(HoleStamp!=null){Scheduled=Slot.Bores;Stepped=true;CheckCompoundRims(slotRims);}
                    return;
                }
                bool concealed=beforeHiddenLines && Holes.Length==0 &&
                    v.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN;
                Require(lines.Length==4 && (Holes.Length>0 || concealed) && lines.Length+Holes.Length==edges.Length,
                    "仅支持矩形外轮廓和完整圆孔，请人工核对开窗、圆角、遮挡及异形边。");
                var visibleRims=Holes;
                var bores=BoreReader.Read(v);
                Rear=bores.Any(b=>b.Size.Face==BoreGeometry.Side.Rear);
                Stepped=bores.Any(b=>b.Size.Type!=BoreGeometry.Kind.Through);
                HoleStamp=ModelHoleSchedule.Bind(v,bores);
                if(HoleStamp!=null){Scheduled=bores;Stepped=true;}
                if(concealed){
                    // Bind has already checked each named mouth and its machining
                    // face. Use actual model rims only for count and datum checks.
                    // Populate re-reads visible edges on the working copy.
                    Require(BoreGeometry.HiddenRearOnly(Scheduled),"B19 未找到可核实的反面盲孔，请核对逐孔设计和视图方向。");
                    Holes=BoreNotes.RearMouths(v,Scheduled);
                }else Holes=BoreReader.Openings(Holes,bores);
                CheckCompoundRims(visibleRims);
                var centers=(concealed?Holes:visibleRims)
                    .Select(e=>(double[])((ICurve)e.GetCurve()).CircleParams).ToArray();
                double[] A(IEdge e)=>(double[])((IVertex)e.GetStartVertex()).GetPoint();
                double[] B(IEdge e)=>(double[])((IVertex)e.GetEndVertex()).GetPoint();
                Datum=new IEdge[2];
                for(int k=0;k<2;k++){
                    var pair=lines.Where(e=>Math.Abs(A(e)[k]-B(e)[k])<1e-8).OrderBy(e=>A(e)[k]).ToArray();
                    Require(pair.Length==2 && centers.All(c=>c[k]-c[6]>A(pair[0])[k] && c[k]+c[6]<A(pair[1])[k]),
                        "无法确认左边与下边基准，已停止。");
                    Datum[k]=pair[0];Far[k]=pair[1];
                }
            }
        }
        static string[] SignatureOf(IView v,string path,Dictionary<string,string> expected){
            var all=PlateCoordinates.All(v);
            var pairs=CompoundNotes.Pairs(v,all);
            var sources=CompoundNotes.Sources(pairs);
            var displays=all.Where(d=>sources.Count==0 || !sources.Contains(d.GetNameForSelection()));
            return displays.Select(d=>{
                var p=(double[])((IAnnotation)d.GetAnnotation()).GetPosition();
                // SW appends the drawing filename to sketch ordinate selection names.
                var id=d.GetNameForSelection();
                if(expected!=null){
                    var label=SheetReview.Label(v,id);
                    Require(!expected.ContainsKey(label),"预览标注标识重复，请核对　"+label);
                    expected.Add(label,$"原标注位置距纸张左边 {p[0]*1000:0.#} mm、下边 {p[1]*1000:0.#} mm");
                }
                var suffix="@"+Path.GetFileName(path);
                if(id.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))id=id.Substring(0,id.Length-suffix.Length);
                return id+"|"+Math.Round(d.GetDimension2(0).SystemValue,8)+"|"+Math.Round(p[0],6)+"|"+Math.Round(p[1],6);
            }).Concat(pairs.Select(pair=>{
                var pos=(double[])((IAnnotation)pair.Note.GetAnnotation()).GetPosition();
                var label=SheetReview.Label(v,pair.Key);
                if(expected!=null){
                    Require(!expected.ContainsKey(label),"组合孔注标识重复。");
                    expected.Add(label,"原组合孔注");
                }
                return pair.Key+"|"+pair.Signature+"|"+Math.Round(pos[0],6)+"|"+Math.Round(pos[1],6);
            })).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
        }
        internal static void CopyOpenFile(string source,string dest){
            using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                try{input.CopyTo(output);output.Flush(true);}
                catch{output.Close();File.Delete(dest);throw;}
            }
        }
        void BeginDraft(IModelDoc2 doc){
            var source=doc.GetPathName();
            Require(!doc.GetSaveFlag() && File.Exists(source) && !Path.GetFileName(source).StartsWith("SWDraft-",StringComparison.OrdinalIgnoreCase),
                "请先保存原工程图，不能从临时副本开始。");
            var views=new PlateViews((IDrawingDoc)doc,true,true,allowTop:true,allowDetails:true);
            ModelHoleSchedule.CheckSeal(doc);
            bool sectioned=views.All.Any(candidateView=>candidateView.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            var view=views.Main;
            PlateConsent.Side(views.Side!=null,view.Name);
            var model=(IModelDoc2)view.ReferencedDocument;
            Require(model.ConfigurationManager.ActiveConfiguration.Name==view.ReferencedConfiguration,
                "B03 请先解析当前零件配置。");
            var solids=(object[])((IPartDoc)model).GetBodies2(0,false);
            Require(solids!=null && solids.Length==1,"请使用单实体安装板。");
            var declared=SectionRoute(model,view.ReferencedConfiguration,doc);
            if(declared==SectionDesign.Layers){
                Require(views.Top==null && views.Details.Count==0,"G73 综合板出现未支持的视图。");
                var plate=LayeredReader.Read(application,(IBody2)solids[0],ModelHoleSchedule.HasSchedule(model,view.ReferencedConfiguration));
                Require(plate!=null,"G73 综合板交付记录与当前实体不符。");
                var settings=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingLayers(doc,source,views,plate,settings.profiles.Single(f=>f.name==settings.Default));
                return;
            }
            Require(views.Details.Count==0 || declared==ShaftKey,"J18 请人工核对当前结构的局部视图，原图已保留。");
            bool sealedShaft=DesignValue(doc,"",ShaftKey)!=null;
            bool sealedAxial=DesignValue(doc,"",AxialKey)!=null;
            if(sealedAxial)Require(!sealedShaft && views.Top==null && DesignValue(doc,"",GrooveKey)==null &&
                DesignValue(doc,"",ChannelKey)==null,"J13 剖面图纸类型不一致。");
            if(sealedShaft)Require(views.Top==null && views.Back==null && DesignValue(doc,"",GrooveKey)==null &&
                DesignValue(doc,"",ChannelKey)==null,"J07 轴槽图纸类型不一致。");
            if(declared==GrooveKey){
                Require(views.Top==null && views.Back==null && DesignValue(doc,"",ChannelKey)==null,"G46 双端槽图纸类型不符。");
                var measured=UndercutReader.Read((IBody2)solids[0]);
                Require(measured!=null,"G46 已交付槽板的实体不匹配。");
                var options=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingUndercut(doc,source,views,measured,options.profiles.Single(f=>f.name==options.Default));
                return;
            }
            if(views.Top!=null || declared==ChannelKey){
                var passage=ChannelReader.Read(model,(IBody2)solids[0]);
                Require((declared==null || declared==ChannelKey) && passage!=null && views.Back==null,"C45 请核对通道视图与模型。");
                var options=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingChannel(doc,source,views,passage,options.profiles.Single(f=>f.name==options.Default));
                return;
            }
            var axial=AxialJob.Read(model,(IBody2)solids[0]);
            Require(!sealedShaft || axial==null,"J07 已交付轴件类型发生变化。");
            if(sealedAxial){
                Require(axial!=null,"J13 原剖面实体或设计记录已缺失。");
                VerifyDesignDigest(doc,AxialKey,axial.Record,false,"J13");
            }
            if(axial!=null){
                ExistingAxial(doc,source,views,axial);
                return;
            }
            var shaft=ShaftJob.Read(model,(IBody2)solids[0]);
            if(sealedShaft){
                Require(shaft!=null,"J07 轴件设计或实体缺失。");
                VerifyDesignDigest(doc,ShaftKey,shaft.Record,false,"J07");
            }
            if(shaft!=null){
                Require(views.Back==null,"J03 请核对轴件视图方向。");
                var shaftSet=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                var selected=shaftSet.profiles.Single(f=>f.name==shaftSet.Default);
                var shaftZones=MatchZones((IDrawingDoc)doc,selected);
                Require(shaftZones!=null,"J03 请匹配原图纸幅及禁放区。");
                OpenPreviewCopy(doc,source,views,selected,null,()=>ConfirmShaft(shaft),
                    (sd,sv)=>PopulateShaft(sd,sv,shaftZones),shaft:shaft);
                return;
            }
            var channel=ChannelReader.Read(model,(IBody2)solids[0]);
            var layers=channel==null?LayeredReader.Read(application,(IBody2)solids[0],ModelHoleSchedule.HasSchedule(model,view.ReferencedConfiguration)):null;
            if(layers!=null){
                var options=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingLayers(doc,source,views,layers,options.profiles.Single(f=>f.name==options.Default));
                return;
            }
            Require(views.Back==null || channel==null,"V03 当前结构的已有背视图请人工核对。");
            if(channel!=null){
                var profiles=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingChannel(doc,source,views,channel,profiles.profiles.Single(f=>f.name==profiles.Default));
                return;
            }
            var groove=UndercutReader.Read((IBody2)solids[0]);
            if(groove!=null){
                Require(views.Back==null,"V03 请核对退刀槽视图。");
                var settings=new ProfileStore(ProfilePath()).Load(TemplateSeed());
                ExistingUndercut(doc,source,views,groove,settings.profiles.Single(f=>f.name==settings.Default));
                return;
            }
            string sideInfo="在侧视图补齐板厚。";
            var pattern=new Pattern(view,beforeHiddenLines:true);
            Require(views.Back==null || DrillLayout.NeedsRear(pattern.Scheduled),"V03 请核对背视图及反面孔设计。");
            if(sectioned){
                Require(pattern.Scheduled?.Any(b=>b.Size.NeedsSection)==true,"V03 请核对已有剖视及母视图。");
                var pinned=ExistingDrills(views,pattern.Scheduled,allowPartial:true);
                int keep=pinned.Layout.Count(x=>x!=null);
                sideInfo+=$"选择补孔注时保留 {keep} 张已有轴剖，补建 {pinned.Layout.Length-keep} 张及缺失尺寸。";
            }
            if(pattern.Rear)sideInfo+="副本主视图将显示背面孔口虚线。";
            var seed=TemplateSeed();
            var set=new ProfileStore(ProfilePath()).Load(seed);
            var profile=set.profiles.Single(p=>p.name==set.Default);
            var gap=profile.clearanceMm;
            var zones=MatchZones((IDrawingDoc)doc,profile);
            Require(!profile.fourCorners || zones!=null,"四角模板与当前纸幅或图纸格式不匹配，请核对默认模板。");
            sideInfo+=zones==null?"请手动检查标注是否压住图框或标题栏。":$"已按模板预留图框和标题栏位置。";
            if(views.Iso!=null && profile.applyIsoToExisting)
                sideInfo+=profile.isoHiddenLines?"副本轴测图将显示隐藏线。":"副本轴测图将移除隐藏线。";
            var originalPath=model.GetPathName();
            var originalConfig=view.ReferencedConfiguration;
            var answer=Ask(TitleFields.Identity(model,originalConfig,profile)+PlatePrompts.Existing(view.Name,pattern.Holes.Length,pattern.Slot?.Count??0,
                pattern.Slot?.IsWindow==true,pattern.Scheduled!=null,profile.name,gap,sideInfo),
                PlatePrompts.Preview,offerNotes:pattern.Holes.Length>0);
            if(answer!=DialogResult.OK && answer!=DialogResult.Yes)return;
            Require(ReferenceEquals(doc,application.IActiveDoc2) && !doc.GetSaveFlag(),"原图状态已变更。");
            var dir=Path.GetDirectoryName(source);
            var consent=new PlateConsent(originalPath,originalConfig,pattern.Holes.Length,answer==DialogResult.Yes);
            consent.Check(model.GetPathName(),view.ReferencedConfiguration,model.ConfigurationManager.ActiveConfiguration.Name,
                model.GetSaveFlag(),pattern.Holes.Length,false);
            var draft=new Draft{HoleStamp=pattern.HoleStamp,Profile=profile,OpeningCount=pattern.Slot?.Count??0,HasWindow=pattern.Slot?.IsWindow==true,Consent=consent,Positions=views.Positions(),Protected=AllSignatures(views,source),
                Work=Path.Combine(dir,"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW"),
                Output=Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+"-复核")};
            var part=(IModelDoc2)view.ReferencedDocument;
            var config=view.ReferencedConfiguration;
            CopyOpenFile(source,draft.Work);
            pending=draft;
            int err=0,warn=0;
            var copy=draft.Document=application.OpenDoc6(draft.Work,3,1,"",ref err,ref warn);
            Require(copy!=null && IsCurrent(draft) && err==0 && warn==0,$"打开副本时出现错误或警告。{err} / {warn}");
            var drawing=(IDrawingDoc)copy;
            var layout=new PlateViews(drawing,allowBack:views.Back!=null,allowSections:sectioned);
            Require(layout.Positions().SequenceEqual(draft.Positions),"V11 视图位置或比例变化。");
            var v=layout.Main;
            Require(ReferenceEquals(part,v.ReferencedDocument),"零件引用已变化。");
            Require(config==v.ReferencedConfiguration,"零件配置已变化。");
            var loaded=AllSignatures(layout,draft.Work);
            Require(draft.Protected.SequenceEqual(loaded),"原有标注已变化。");
            if(layout.Iso!=null){
                if(profile.applyIsoToExisting)PlateViews.SetIsoLines(layout.Iso,profile.isoHiddenLines);
                draft.IsoMode=layout.Iso.GetDisplayMode2();
                if(!profile.applyIsoToExisting)Require(draft.IsoMode==views.Iso.GetDisplayMode2(),"轴测图显示模式变化。");
            }
            Populate(draft,layout,pattern.Rear,zones);
        }
        // The ordinary plate workflow owns front-view callouts only. A note in
        // another view must not trigger a second insertion or bypass final review.
        static void CheckPlateNotes(PlateViews layout,Pattern plan,bool complete){
            ModelHoleSchedule.CheckThreadViews(layout,plan.Scheduled);
            foreach(var v in layout.All)
            foreach(var d in PlateCoordinates.All(v)){
                bool note=d.IsHoleCallout();
                PlateConsent.CheckMark(v.Name,ReferenceEquals(v,layout.Main),plan.Holes.Length,note,
                    !note && d.Type2==(int)swDimensionType_e.swDiameterDimension);
            }
            if(!complete)return;
            if(plan.Stepped){
                BoreNotes.Verify(layout.Main,true,plan.Slot,plan.Scheduled);
                if(plan.Scheduled!=null && plan.Scheduled.Any(b=>b.Size.SectionOnly)){
                    var pairs=CompoundNotes.Pairs(layout.Main);
                    var hidden=CompoundNotes.Sources(pairs);
                    int actual=pairs.Length+PlateCoordinates.All(layout.Main)
                        .Count(d=>d.IsHoleCallout() && !hidden.Contains(d.GetNameForSelection()));
                    Require(actual==BoreGeometry.PlateGroups(plan.Scheduled).Length,
                        "H47 复杂孔板仍有拆分引线，请复核反面沉孔与贯穿孔的关联，暂不能交付。");
                }
            }
            else if(plan.Holes.Length>0)new ThroughHoles(layout.Main,plan.Holes,plan.Slot).Verify(true);
        }

        void Populate(Draft draft,PlateViews layout,bool rear,SheetZones zones){
            var copy=draft.Document;
            var drawing=(IDrawingDoc)copy;
            var v=layout.Main;
            var gap=draft.Profile.clearanceMm;
            if(rear){
                PlateViews.ShowRearEdges(v);
                copy.ForceRebuild3(false);
            }
            PlateConsent.Side(layout.Side!=null,v.Name);
            var plan=new Pattern(v);
            VerifyPlateSource(draft,v,plan,false);
            if(draft.Consent.Notes)CheckPlateNotes(layout,plan,false);
            Require(plan.HoleStamp==draft.HoleStamp,"H20 逐孔设计已变更，请重新预览。");
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            var bounds=(double[])v.GetOutline();
            var x=(bounds[0]+bounds[2])/2;
            var y=(bounds[1]+bounds[3])/2;
            // GetOutline can include an existing outboard dimension. Keep the
            // new ordinate baseline near the model so its witnesses stop short.
            var math=(IMathUtility)application.GetMathUtility();
            double SheetAt(IEdge edge,int k){
                var pt=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                var transformed=(IMathPoint)((IMathPoint)math.CreatePoint(pt)).MultiplyTransform(v.ModelToViewTransform);
                return ((double[])transformed.ArrayData)[k];
            }
            var left=SheetAt(plan.Datum[0],0);
            var right=SheetAt(plan.Far[0],0);
            var bottom=SheetAt(plan.Datum[1],1);
            var top=SheetAt(plan.Far[1],1);
            bool grid=layout.Side!=null && SheetPlan.UseGrid(plan.Scheduled,(right-left)*500,(top-bottom)*500,
                new ViewEnvelope(layout.Side).Left-right*1000);
            if(grid){x=(left+right)/2;y=(bottom+top)/2;}
            for(int axis=0;axis<2;axis++){
                var px=axis==0?x:grid?right+SheetPlan.GridYOffset*.001:Math.Min(bounds[2]+.026,right+.031);
                var py=axis==0?(grid?bottom-SheetPlan.GridXOffset*.001:Math.Max(bounds[1]-.028,bottom-.033)):y;
                // The bottom extension of an existing height would run through
                // the ordinate zero. Put a new Y group on the free side.
                if(axis==1 && PlateCoordinates.Axis(v,1).Count==0 && PlateCoordinates.All(v).Any(d=>{
                    if(d.IsHoleCallout() || d.Type2==1 || d.Type2==7 || d.Type2==8)return false;
                    var ann=(IAnnotation)d.GetAnnotation();
                    var refs=ann.GetAttachedEntities3() as object[];
                    return ((double[])ann.GetPosition())[0]>right && refs!=null &&
                        refs.OfType<IEdge>().Any(e=>application.IsSame(e,plan.Far[0])==1 ||
                            application.IsSame(e,plan.Datum[0])==1);
                })){
                    px=left-.013;
                    Require(px>.02,"左侧坐标空间不足，请人工调整。");
                }
                Require(px<w-.01 && py>.01,"视图外侧空间不足。");
                var result=PlateCoordinates.Fill(application,copy,v,axis,plan.Datum[axis],plan.Locations(axis),px,py,(axis==0?w:h)*1000-10,gap,datumEdges:plan.Datum,farEdges:plan.Far,explainExisting:true,extendExisting:true);
                Require(result=="created" || result=="present",(axis==0?"X":"Y")+" 组已有标注不匹配或排版无解。");
            }
            Require(draft.OpeningCount==(plan.Slot?.Count??0) && draft.HasWindow==(plan.Slot?.IsWindow==true),"槽特征发生变化，请重新开始。");
            if(plan.Slot!=null)draft.AddedSlot=plan.Slot.ApplyWidths(application,copy,true,gap,zones);
            var tips=plan.Scheduled?.Where(b=>b.Size.NeedsSection).ToArray();
            if(tips!=null && tips.Length>0)
                draft.DrillReview="请对照模型核对以下 "+tips.Length+" 个孔的加工要求。\r\n"+
                    String.Join("\r\n",tips.OrderByDescending(b=>b.Y).ThenBy(b=>b.X).Select(b=>b.TipReview()));
            if(draft.Consent.Notes)
                draft.AddedNotes=plan.Stepped?BoreNotes.Fill(copy,v,bounds,w,h,gap,zones,plan.Slot,plan.Scheduled):
                    new ThroughHoles(v,plan.Holes,plan.Slot).Fill(copy,bounds,w,h,gap,zones,compact:draft.PartSource!=null && w<h);
            draft.AddedThickness=layout.Thickness(copy,true)?1:0;
            if(draft.DrillReview!=null && draft.Consent.Notes){
                // Both menu entries keep the same three-view drawing. Do not
                // create a second drawing, even temporarily, to inspect the bores.
                if(SheetPlan.ThreeViewPlate(plan.Scheduled) && layout.Back==null &&
                    !layout.All.Any(item=>item.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)){
                    Require(plan.Slot==null,"H31 含槽窗的混合板需要单独核对剖面。");
                    ModelHoleSchedule.CheckThreeViews(layout,plan.Scheduled,plan.HoleStamp);
                    draft.ThreeViewAudit=true;
                }else{
                    layout=AddDrillCuts(draft,layout,plan.Scheduled,w*1000,h*1000,zones);
                }
            }
            // Capture only strings, without retaining COM references or locking manual layout.
            draft.ExpectedLabels=new Dictionary<string,string>(StringComparer.Ordinal);
            var final=AllSignatures(layout,draft.Work,draft.ExpectedLabels);
            Require(!draft.Protected.Except(final).Any(),"已有标注发生变化。");
            draft.Count=final.Length;
            draft.Ready=true;
        }
        bool IsCurrent(Draft d)=>d.Document!=null && ReferenceEquals(application.IActiveDoc2,d.Document) &&
            String.Equals(d.Document.GetPathName(),d.Work,StringComparison.OrdinalIgnoreCase);
        void CloseDraft(Draft d){
            Require(IsCurrent(d),"请先切换到待处理的临时副本。");
            application.CloseDoc(d.Document.GetTitle());
            Require(application.GetOpenDocumentByName(d.Work)==null,"临时副本仍在使用。");
            pending=null;
            try{File.Delete(d.Work);}
            finally{if(d.Batch!=null)ReturnToAssembly(d.Batch);}
        }
        // The old RCW can be disconnected after a manual close or Save As.
        // Compare identities without calling into the old document.
        void ResumeDraft(Draft d){
            if(IsCurrent(d) && d.Shaft!=null){ResumeShaft(d);return;}
            if(IsCurrent(d) && (d.Layers!=null || d.Axial!=null)){
                FinishSections(d);
                return;
            }
            if(IsCurrent(d) && d.Groove!=null){
                FinishUndercut(d);
                return;
            }
            if(IsCurrent(d) && d.ChannelPreview){
                FinishChannel(d);
                return;
            }
            if(IsCurrent(d)){FinishDraft(d);return;}
            var open=application.GetOpenDocumentByName(d.Work);
            if(open!=null && ReferenceEquals(open,d.Document)){
                Ask("当前图纸不是本次预览副本。请切回以下副本继续调整或放弃。\r\n"+d.Work,null,"暂不处理");
                return;
            }
            pending=null;
            if(d.Batch!=null)ReturnToAssembly(d.Batch);
            Ask("原预览已关闭、更名或重新打开。本次复核已失效，没有交付文件。请自行核对保留的文件，再从原图重新开始。\r\n"+d.Work,null,"知道了");
        }
        void FinishDraft(Draft d){
            Require(IsCurrent(d),"请先切换到待处理的临时副本。");
            var drawing=(IDrawingDoc)d.Document;
            var zones=MatchZones(drawing,d.Profile);
            Dictionary<string,double> refs=null;
            string drillIssue=null;
            if(d.Drills!=null){
                try{refs=ReviewDrills(d,zones);}
                catch(InvalidDataException ex){drillIssue=ex.Message;}
            }
            var review=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,d.ExpectedLabels,d.Drills!=null,refs,d.Profile.decimals);
            if(drillIssue!=null)review.Add(drillIssue);
            if(d.DrillReview!=null && d.Drills==null && !d.ThreeViewAudit && d.Consent.Notes)
                review.Add("H31 孔段及余厚尚未核实。");
            if(d.Profile.fourCorners && zones==null)review.Add("四角模板与当前纸幅或图纸格式不匹配。");
            string[] approved=null;
            string viewIssue=null;
            if(!d.Consent.CoordinatesOnly && review.Findings.Count>0){
                try{
                    var present=new PlateViews(drawing,allowBack:d.Drills!=null,allowSections:d.Drills!=null);
                    PlateConsent.Side(present.Side!=null,present.Main.Name);
                }catch(InvalidDataException ex){viewIssue=ex.Message;}
            }
            if(d.Ready && (d.DrillReview==null || d.Drills!=null || d.ThreeViewAudit) && !d.Consent.CoordinatesOnly && review.Count>=d.Count && review.Findings.Count==0){
                try{approved=VerifyPlate(d,zones);}
                catch(InvalidDataException ex){review.Add(ex.Message);}
                catch(Exception){review.Add("无法读取当前标注或模型引用，请核对副本。");}
            }
            bool ok=approved!=null;
            var added=d.Count-d.Protected.Length-d.AddedNotes-d.AddedThickness-d.AddedSlot-
                (d.Drills?.Marks??0)+(d.Drills?.Retained??0);
            var message=ok?PlatePrompts.Added(review.Count,added,d.AddedNotes,d.AddedSlot,d.HasWindow,d.AddedThickness)+
                "\r\n请核对孔位、加工面和尺寸，检查有没有漏标、压线或遮挡。"+
                (zones==null?"图框和标题栏需要手动检查。":"请核对标题栏内容。")+
                "\r\n\r\n另存成功后关闭临时副本，保留原文件。\r\n保存位置\r\n"+d.Output:
                "无法交付。点“继续调整”，再用“复核当前图纸”定位问题。\r\n"+String.Join("\r\n",review.Findings.Take(3));
            if(viewIssue!=null)message=viewIssue+"\r\n"+message;
            if(d.DrillReview!=null)message=d.DrillReview+"\r\n"+
                (d.Drills==null?"":$"轴剖面 {d.Drills.Layout.Length} 张、尺寸 {d.Drills.Marks} 项，括号内余厚或锥段深度为参考值。初排待复核 {d.Drills.Warnings} 项。\r\n")+message;
            if(d.Consent.CoordinatesOnly)
                message=PlateConsent.PreviewReason+"\r\n"+String.Join("\r\n",review.Findings.Take(3));
            if(ok){
                var frame=d.Profile.fourCorners?"四角图框，请核对固定内容和两处图号。":"常规图框。";
                message=$"模板 {d.Profile.name} · {frame}\r\n"+message;
                double width=0,height=0;
                ((ISheet)drawing.GetCurrentSheet()).GetSize(ref width,ref height);
                var views=new PlateViews(drawing,allowBack:d.Drills!=null,allowSections:d.Drills!=null);
                var bodies=(object[])((IPartDoc)views.Main.ReferencedDocument).GetBodies2(0,false);
                Require(bodies!=null && bodies.Length==1,"板件实体已变化，请重新复核。");
                var vertices=((object[])((IBody2)bodies[0]).GetVertices()).Cast<IVertex>()
                    .Select(v=>(double[])v.GetPoint()).ToArray();
                double Span(int k)=>(vertices.Max(v=>v[k])-vertices.Min(v=>v[k]))*1000;
                var scale=views.Main.ScaleDecimal;
                message+="\r\n\r\n"+PrintFit.Summary(width*1000,height*1000,review.MinTextMm,
                    Span(0)*scale,Span(1)*scale,views.Side==null?0:Span(2)*views.Side.ScaleDecimal);
            }
            var answer=Ask(message,ok?PlatePrompts.Save:null,"继续调整",true,delivery:d);
            if(answer==DialogResult.Abort){
                if(Ask("只删除本次临时副本。原文件保留，副本中的修改会丢失。","确认删除")==DialogResult.OK)CloseDraft(d);
                return;
            }
            if(!ok || answer!=DialogResult.OK)return;
            Require(IsCurrent(d) && !Directory.Exists(d.Output) && !File.Exists(d.Output),"目标已存在或副本已切换，未覆盖。");
            PlateConsent.Unchanged(approved,VerifyPlate(d,zones));
            SaveFiles(d,()=>{
                var current=MatchZones(drawing,d.Profile);
                Require((current==null)==(zones==null),"V12 图纸格式发生变化，未发布。");
                PlateConsent.Unchanged(approved,VerifyPlate(d,current));
                var final=SheetReview.Read(drawing,current,d.Profile.clearanceMm,d.ExpectedLabels,
                    d.Drills!=null,refs,d.Profile.decimals);
                Require(final.Count==review.Count && final.Findings.Count==0,"V19 保存后尺寸显示变化，未发布。");
            });
        }

        static void VerifyPlateSource(Draft d,IView view,Pattern plan,bool delivery){
            var model=(IModelDoc2)view.ReferencedDocument;
            d.Consent.Check(model.GetPathName(),view.ReferencedConfiguration,model.ConfigurationManager.ActiveConfiguration.Name,
                model.GetSaveFlag(),plan.Holes.Length,delivery);
        }

        string[] VerifyPlate(Draft d,SheetZones zones){
            Require(IsCurrent(d) && d.Ready,"请切回已完成的预览副本。");
            var drawing=(IDrawingDoc)d.Document;
            var layout=new PlateViews(drawing,allowBack:d.Drills!=null,allowSections:d.Drills!=null);
            PlateConsent.Side(layout.Side!=null,layout.Main.Name);
            Require(layout.Positions().SequenceEqual(d.Positions),"V12 原有视图发生变化，请核对。");
            Require(layout.Iso==null || layout.Iso.GetDisplayMode2()==d.IsoMode,"请复核轴测图显示模式。");
            layout.Thickness(d.Document,false);
            var view=layout.Main;
            var plan=new Pattern(view);
            VerifyPlateSource(d,view,plan,true);
            if(d.PartSource!=null || d.Profile.fourCorners || d.Profile.fields.Count>0)
                TitleFields.Bind(d.Document,(IModelDoc2)view.ReferencedDocument,view.ReferencedConfiguration,d.Profile,false);
            Require(plan.HoleStamp==d.HoleStamp,"H20 逐孔设计已变更，请重新预览。");
            if(plan.Rear)PlateViews.CheckRearEdges(view);
            Require(!d.Protected.Except(AllSignatures(layout,d.Work)).Any(),"已有尺寸被改动，请核对。");
            for(int k=0;k<2;k++)Require(PlateCoordinates.MatchesAxis(application,view,k,plan.Datum[k],plan.Locations(k),plan.Datum,plan.Far),"坐标与模型不一致。");
            Require(d.OpeningCount==(plan.Slot?.Count??0) && d.HasWindow==(plan.Slot?.IsWindow==true),"槽特征发生变化，请重新开始。");
            if(plan.Slot!=null)plan.Slot.Width(application,d.Document,false,d.Profile.clearanceMm);
            CheckPlateNotes(layout,plan,true);
            if(d.ThreeViewAudit){
                Require(d.Drills==null && plan.Slot==null && d.DrillReview!=null,"H31 孔段检查方式已变化。");
                ModelHoleSchedule.CheckThreeViews(layout,plan.Scheduled,plan.HoleStamp);
            }else Require((plan.Scheduled?.Any(b=>b.Size.NeedsSection)==true)==(d.Drills!=null),"H31 轴剖面缺失或已失效。");
            if(d.Drills!=null)CheckDrillCuts(d,layout,plan.Scheduled,zones,false);
            return AllSignatures(layout,d.Work);
        }
        void SaveFiles(Draft d,Action verify){
            Require(IsCurrent(d),"请先切换到本次预览副本。");
            ValidateSelected(d);
            DraftPair.Step("暂存和发布文件",()=>DraftPair.Publish(d.Output,d.Formats,name=>{
                DraftPair.Step("保存临时工程图",()=>{
                    d.Document.ClearSelection2(true);
                    ModelHoleSchedule.SealCopy(d.Document,d.HoleStamp,true);
                    int err=0,warn=0;
                    Require(d.Document.Save3(1,ref err,ref warn) && err==0 && warn==0,"副本保存失败或存在警告。");
                    Require(IsCurrent(d) && !d.Document.GetSaveFlag(),"保存后副本状态已变化。");
                });
                if((d.Formats&DrawingFormats.SolidWorks)!=0)
                    DraftPair.Step("复制工程图",()=>CopyOpenFile(d.Work,name+".SLDDRW"));
                void Export(DrawingFormats flag,string ext){
                    if((d.Formats&flag)==0)return;
                    Require(IsCurrent(d) && !d.Document.GetSaveFlag(),"副本状态已变化，未另存。");
                    d.Document.ClearSelection2(true);
                    int error=0,warning=0;
                    DraftPair.Step("导出"+ext.ToUpperInvariant(),()=>{
                        bool exported=d.Document.Extension.SaveAs(name+"."+ext,0,1,null,ref error,ref warning);
                        Require(exported && error==0 && warning==0,
                            $"{ext.ToUpperInvariant()} 导出未通过（错误 {error}，警告 {warning}）。本次未交付，请检查导出设置。");
                    });
                }
                Export(DrawingFormats.Pdf,"pdf");
                Export(DrawingFormats.Dwg,"dwg");
                Export(DrawingFormats.Dxf,"dxf");
            },()=>{
                ValidateSelected(d);
                DraftPair.Step("复核导出结果",verify);
                ModelHoleSchedule.SealCopy(d.Document,d.HoleStamp,false);
                Require(IsCurrent(d) && !d.Document.GetSaveFlag(),"交付副本已变化，请重新复核。");
            }));
            CloseDraft(d);
            ContinueSelected(d.Batch);
        }
        static partial void TestState(string state);
#if !ENGINEER_BUILD
        static partial void TestState(string state){
            if(!Guid.TryParseExact(Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var id))return;
            // A brief sharing violation must not lose the final test notification.
            // Keep file errors inside the probe, never throw into the CAD callback.
            for(int attempt=0;attempt<6;attempt++){
                try{Mark("draft-state",state);return;}
                catch(IOException){if(attempt<5)System.Threading.Thread.Sleep(20);}
                catch(UnauthorizedAccessException){return;}
            }
        }
#endif
        public void DraftCommand(){
            if(CanDraft()!=1)return;
            reviewing=true;
            TestState("busy");
            try{
                if(pending==null && application.IActiveDoc2 is IPartDoc)BeginPart(application.IActiveDoc2);
                else if(pending==null && application.IActiveDoc2 is IAssemblyDoc)StartSelectedParts(application.IActiveDoc2);
                else if(pending==null)BeginDraft(application.IActiveDoc2);
                else ResumeDraft(pending);
            }catch(Exception ex){
                var msg=ex is InvalidDataException?ex.Message:"操作未完成，请检查文件、权限及引用。";
                if(pending!=null && !pending.Ready){
                    try{
                        if(IsCurrent(pending))CloseDraft(pending);
                        else if(application.GetOpenDocumentByName(pending.Work)==null){File.Delete(pending.Work);pending=null;}
                    }catch{msg+=" 请手动检查临时副本。";}
                }
                TestState("issue "+ex.HResult+" "+ex.GetType().Name+" "+ex.TargetSite?.Name+" "+msg);
                Ask(msg,null);
            }finally{reviewing=false;TestState("done");}
        }
    }
}
