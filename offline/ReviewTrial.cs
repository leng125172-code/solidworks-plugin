using Environment=System.Environment;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window,out int process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int msg,IntPtr w,IntPtr l);
        delegate bool ChildProc(IntPtr h,IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(ChildProc callback,IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,ChildProc callback,IntPtr state);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,System.Text.StringBuilder text,int flags,int timeout,out IntPtr value);
        static IntPtr FindReview(int pid,string title){
            IntPtr h=IntPtr.Zero;
            while((h=FindWindowEx(IntPtr.Zero,h,null,title))!=IntPtr.Zero){
                GetWindowThreadProcessId(h,out int owner);
                if(owner==pid && IsWindowVisible(h))return h;
            }
            return IntPtr.Zero;
        }
        static IntPtr FindButton(IntPtr dialog,string caption){
            IntPtr found=IntPtr.Zero;
            EnumChildWindows(dialog,(h,s)=>{
                var title=new System.Text.StringBuilder(32);
                if(IsWindowVisible(h) && IsWindowEnabled(h) &&
                   SendMessageTimeout(h,13,new IntPtr(32),title,2,500,out var result)!=IntPtr.Zero &&
                   title.ToString()==caption){found=h;return false;}
                return true;
            },IntPtr.Zero);
            return found;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int GetClassName(IntPtr window,System.Text.StringBuilder name,int length);
        IntPtr FindTrialList(IntPtr dialog){
            IntPtr list=IntPtr.Zero;
            int count=0;
            EnumChildWindows(dialog,(h,s)=>{
                var name=new System.Text.StringBuilder(128);
                if(IsWindowVisible(h) && IsWindowEnabled(h) && GetClassName(h,name,128)>0 &&
                    name.ToString().StartsWith("WindowsForms10.LISTBOX.",StringComparison.OrdinalIgnoreCase)){
                    list=h;count++;
                }
                return true;
            },IntPtr.Zero);
            Check(count==1,"singleTrialList");
            return list;
        }
        void SelectLastProfile(IntPtr dialog){
            Check(PostMessage(FindTrialList(dialog),0x100,new IntPtr(0x23),IntPtr.Zero),"profileSelectLast");
            Thread.Sleep(300);
        }
        void DispatchReview(string caption,bool profiles=false,bool selectLast=false,int finding=-1,bool missing=false,string countCode=null,string expectedIssue=null){
            string title=profiles?"安装板助手 · 模板配置":"安装板助手 · 当前图纸复核";
            int pid=app.GetProcessID();
            string path=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline",profiles?"profiles-command.txt":"review-command.txt");
            var marker=product!=null?new[]{pid.ToString(),product[profiles?0:1].ToString()}:File.ReadAllText(path).Split(new[]{' '},3);
            if(profiles && product==null)Check(marker.Length==3 && marker[2]==Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE") &&
                Guid.TryParseExact(Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var testRun),"isolatedSettings");
            var frame=new IntPtr(((IFrame)app.Frame()).GetHWndx64());
            GetWindowThreadProcessId(frame,out int owner);
            int command=int.Parse(marker[1]);
            Check(marker[0]==pid.ToString() && owner==pid && command>0 && command<=65535 && FindReview(pid,title)==IntPtr.Zero,"commandOwner");
            Check(PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),"postCommand");
            IntPtr dialog=IntPtr.Zero;
            try {
                for(int i=0;i<(expectedIssue==null?200:1200) && dialog==IntPtr.Zero;i++){Thread.Sleep(100);dialog=FindReview(pid,title);}
                Check(dialog!=IntPtr.Zero,"reviewVisible");
                Thread.Sleep(250);
                if(expectedIssue!=null){
                    // LB_FINDSTRINGEXACT on the installed review list. A generic
                    // warning, including missing template fields, does not count.
                    var issues=FindTrialList(dialog);
                    Check(!profiles && caption=="关闭" &&
                        SendMessageTimeout(issues,0x1A2,new IntPtr(-1),new System.Text.StringBuilder(expectedIssue),
                            2,1000,out var index)!=IntPtr.Zero && index.ToInt32()>=0,"changedReviewIssue");
                }
                if(countCode!=null){
                    bool found=false;
                    EnumChildWindows(dialog,(child,state)=>{
                        var text=new System.Text.StringBuilder(512);
                        if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                            text.ToString().Contains(countCode+" ") && System.Text.RegularExpressions.Regex.IsMatch(text.ToString(),@"(?<![0-9])7 个孔"))found=true;
                        return true;
                    },IntPtr.Zero);
                    Check(found,"countReview"+countCode);
                }
                if(missing){
                    bool identified=false;
                    EnumChildWindows(dialog,(child,state)=>{
                        var text=new System.Text.StringBuilder(512);
                        if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                            text.ToString().Contains("D01 原标注已无法定位"))identified=true;
                        return true;
                    },IntPtr.Zero);
                    Check(identified && FindButton(dialog,"定位标注")==IntPtr.Zero,"missingReview");
                }
                if(profiles && product!=null && !selectLast){
                    Check(caption=="取消" && FindButton(dialog,"保存配置")!=IntPtr.Zero,"installedSettings");
                }else if(profiles){
                    if(selectLast)SelectLastProfile(dialog);
                    foreach(string action in selectLast?new[]{"设为默认"}:new[]{"复制","设为默认"}){
                        var h=FindButton(dialog,action);
                        Check(h!=IntPtr.Zero && PostMessage(h,0xf5,IntPtr.Zero,IntPtr.Zero),"profileAction");
                        Thread.Sleep(250);
                    }
                }
                if(finding>=0){
                    Check(!profiles && caption=="定位标注" && finding<64,"findingIndex");
                    var list=FindTrialList(dialog);
                    // Each new review starts on the first finding.
                    for(int i=0;i<finding;i++)
                        Check(PostMessage(list,0x100,new IntPtr(0x28),IntPtr.Zero),"nextFinding");
                    Thread.Sleep(250);
                }
                var button=FindButton(dialog,caption);
                Check(button!=IntPtr.Zero && PostMessage(button,0xf5,IntPtr.Zero,IntPtr.Zero),"clickReview");
                for(int i=0;i<100 && FindReview(pid,title)!=IntPtr.Zero;i++)Thread.Sleep(100);
                Check(FindReview(pid,title)==IntPtr.Zero,"reviewClosed");
            }finally{
                if(dialog!=IntPtr.Zero && FindReview(pid,title)==dialog)PostMessage(dialog,0x10,IntPtr.Zero,IntPtr.Zero);
            }
        }
        int WaitInstalledReview(){
            int pid=app.GetProcessID();
            for(int i=1;i<=400;i++){
                Check(FindReview(pid,"安装板助手 · 当前图纸复核")==IntPtr.Zero,"reviewReopened");
                try{
                    if((int)CadSession.ReadCommandInfo(app,"CanConfigure")==1){
                        Check((string)CadSession.ReadCommandInfo(app,"CommandIds")==facts["commandIds"],
                            "reviewCommandsChanged");
                        return i;
                    }
                }catch(Exception ex) when(ReviewBusy(ex)){}
                Thread.Sleep(100);
            }
            throw new TimeoutException("reviewStillRunning");
        }
        static bool ReviewBusy(Exception ex){
            if(ex is System.Reflection.TargetInvocationException)ex=ex.InnerException;
            return ex is COMException && (ex.HResult==unchecked((int)0x80010001) ||
                ex.HResult==unchecked((int)0x8001010A));
        }
        void ReviewTrial(IModelDoc2 doc,IView view,string folder,double x,double y){
            var edges=Visible(view);
            doc.ClearSelection2(true);
            Check(view.SelectEntity(Side(edges,0),false),"pickDatum");
            foreach(var hole in Holes(edges))Check(view.SelectEntity(hole,true),"pickRow");
            Check(doc.Extension.AddOrdinateDimension(3,x,y-.045,0)==0,"insertRow");
            doc.SetPickMode();
            doc.ClearSelection2(true);
            doc.ForceRebuild3(false);
            foreach(var d in Group(view).Skip(1))d.Jogged=false;
            doc.ForceRebuild3(false);
            Save(doc,Path.Combine(folder,"review.SLDDRW"));
            byte[] Snapshot(){
                using(var input=new FileStream(Path.Combine(folder,"review.SLDDRW"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var buffer=new MemoryStream()){input.CopyTo(buffer);return buffer.ToArray();}
            }
            string[] Drawings()=>Directory.GetFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).OrderBy(f=>f).ToArray();
            var initial=product==null?null:Drawings();
            var bytes=product==null?null:Snapshot();
            var before=Signature(view);
            var drawing=(IDrawingDoc)doc;
            var report=SheetReview.Read(drawing);
            if(product!=null){
                var seed=Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432"),"SWPlateAssistant","templates.json");
                var set=new ProfileStore(Probe.ProfilePath()).Load(seed);
                var profile=set.profiles.Single(p=>p.name==set.Default);
                report=SheetReview.Read(drawing,Probe.MatchZones(drawing,profile),profile.clearanceMm);
            }
            facts["collisions"]=report.TextPairs.ToString();
            Check(report.TextPairs==5 && (product!=null || report.Targets[0].Length==2),"pair");
            Check(!doc.GetSaveFlag(),"cleanFixture");
            DispatchReview("关闭");
            Check(!doc.GetSaveFlag() && before==Signature(view),"dismiss");
            facts["dismiss"]="unchanged";
            if(product!=null){
                facts["fixtureId"]=Path.GetFileName(folder);
                var seen=new System.Collections.Generic.HashSet<string>();
                for(int i=0;i<report.Findings.Count;i++){
                    if(!report.Findings[i].StartsWith("文字过近"))continue;
                    var expected=report.Targets[i].Select(a=>((IDisplayDimension)a.GetSpecificAnnotation())
                        .GetNameForSelection()).OrderBy(n=>n).ToArray();
                    Check(expected.Length==2 && expected[0]!=expected[1],"reviewTargets");
                    doc.ClearSelection2(true);
                    DispatchReview("定位标注",finding:i);
                    var selected=(ISelectionMgr)doc.SelectionManager;
                    Check(selected.GetSelectedObjectCount2(-1)==2,"reviewCount");
                    var dims=Enumerable.Range(1,2).Select(k=>(IDisplayDimension)selected.GetSelectedObject6(k,-1)).ToArray();
                    var found=dims.Select(d=>d.GetNameForSelection()).OrderBy(n=>n).ToArray();
                    var mm=dims.Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3)).OrderBy(v=>v);
                    Check(found.SequenceEqual(expected) && seen.Add(string.Join("-",mm)),"reviewPair");
                    Check(!doc.GetSaveFlag() && before==Signature(view),"reviewReadonly");
                }
                Check(seen.Count==5 && Snapshot().SequenceEqual(bytes),"reviewBytes");
                Check(!Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any() &&
                    initial.SequenceEqual(Drawings()),"reviewNoDelivery");
                facts["openDrawingFiles"]=initial.Length.ToString();
                facts["lockPresent"]=initial.Contains(Path.Combine(folder,"~$review.SLDDRW"))?"yes":"no";
                facts["pairsMm"]=string.Join(",",seen.OrderBy(n=>n));
                Check(facts["pairsMm"]=="20-25,25-30,30-35,35-40,40-45","reviewValues");
                facts["distinctPairs"]=seen.Count.ToString();
                facts["drawingBytes"]="unchanged";
                facts["noExport"]="true";
                facts["selected"]="2";
                facts["pair"]="matched";
                facts["readonly"]="yes";
                return;
            }
            var names=report.Targets[0].Select(a=>((IDisplayDimension)a.GetSpecificAnnotation()).GetNameForSelection()).OrderBy(n=>n).ToArray();
            DispatchReview("定位标注");
            var selection=(ISelectionMgr)doc.SelectionManager;
            int count=selection.GetSelectedObjectCount2(-1);
            facts["selected"]=count.ToString();
            Check(count==2,"selectedCount");
            var actual=Enumerable.Range(1,2).Select(i=>((IDisplayDimension)selection.GetSelectedObject6(i,-1)).GetNameForSelection()).OrderBy(n=>n);
            Check(actual.SequenceEqual(names),"selectedPair");
            facts["pair"]="matched";
            Check(!doc.GetSaveFlag() && before==Signature(view),"readonly");
            facts["readonly"]="yes";
            DispatchReview("保存配置",true);
            var storage=Probe.ProfilePath();
            Check(File.Exists(storage),"settingsCreated");
            var config=new ProfileStore(storage).Load(null);
            Check(config.profiles.Count==3 && config.Default=="新模板 1","settingsDuplicate");
            facts["profiles"]=config.profiles.Count.ToString();
            var saved=File.ReadAllBytes(storage);
            DispatchReview("取消",true);
            Check(File.ReadAllBytes(storage).SequenceEqual(saved) && !doc.GetSaveFlag(),"cancelSettings");
            facts["settingsCancel"]="unchanged";
        }
    }
}
