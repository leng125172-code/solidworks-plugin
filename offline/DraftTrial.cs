using System;
using System.IO;
using System.Linq;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void DraftTrial(IModelDoc2 original,IView view,string source,string folder){
            const string title="安装板助手 · 坐标补标与交付";
            var root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline");
            var marker=File.ReadAllText(Path.Combine(root,"draft-command.txt")).Split(' ');
            var pid=app.GetProcessID();
            var frame=new IntPtr(((IFrame)app.Frame()).GetHWndx64());
            GetWindowThreadProcessId(frame,out int owner);
            int command=int.Parse(marker[1]);
            Check(marker[0]==pid.ToString() && owner==pid && command>0 && command<=65535,"draftOwner");
            void Click(string caption){
                IntPtr dialog=IntPtr.Zero,button=IntPtr.Zero;
                for(int i=0;i<150;i++){
                    Thread.Sleep(100);
                    dialog=FindReview(pid,title);
                    if(dialog!=IntPtr.Zero && (button=FindButton(dialog,caption))!=IntPtr.Zero)break;
                }
                try {
                    Check(button!=IntPtr.Zero && PostMessage(button,0xf5,IntPtr.Zero,IntPtr.Zero),"draftButton"+caption);
                    for(int i=0;i<100 && FindReview(pid,title)==dialog;i++)Thread.Sleep(100);
                    Check(FindReview(pid,title)!=dialog,"draftDismiss");
                }finally{
                    if(dialog!=IntPtr.Zero && FindReview(pid,title)==dialog)PostMessage(dialog,0x10,IntPtr.Zero,IntPtr.Zero);
                }
                Thread.Sleep(500);
            }
            void Run(string caption){
                Check(FindReview(pid,title)==IntPtr.Zero && PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),"draftPost");
                Click(caption);
            }
            void WaitDone(){
                string state="";
                for(int i=0;i<400;i++){
                    try{state=File.ReadAllText(Path.Combine(root,"draft-state.txt"));}catch(IOException){}
                    if(state==pid+" done")return;
                    if(state.StartsWith(pid+" issue ")){facts["reason"]=state;Thread.Sleep(400);break;}
                    Thread.Sleep(100);
                }
                var h=FindReview(pid,title);
                if(h!=IntPtr.Zero){
                    EnumChildWindows(h,(child,s)=>{
                        var b=new System.Text.StringBuilder(200);
                        if(SendMessageTimeout(child,13,new IntPtr(200),b,2,500,out var r)!=IntPtr.Zero && b.Length>3)
                            facts["draftIssue"]=b.ToString().Split('\r')[0];
                        return true;
                    },IntPtr.Zero);
                    PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
                    Thread.Sleep(400);
                    Check(false,"unexpectedDraftMessage");
                }
                Check(false,"commandTimeout");
            }
            byte[] ReadDrawing(){
                using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var buffer=new MemoryStream()){input.CopyTo(buffer);return buffer.ToArray();}
            }
            facts["fixtureId"]=Path.GetFileName(folder);
            var before=ReadDrawing();
            var signature=Signature(view);
            string output=Path.Combine(folder,"demo-复核");
            string[] Temps()=>Directory.GetFiles(folder,"SWDraft-*.SLDDRW");
            void Original(){
                Check(original.GetPathName()==source && !original.GetSaveFlag() && Signature(view)==signature &&
                    ReadDrawing().SequenceEqual(before) && Temps().Length==0,"originalIntact");
            }
            Run("返回");WaitDone();Original();
            Check(!Directory.Exists(output),"noEarlyExport");
            facts["beforeDatum"]="unchanged";
            for(int step=0;step<2;step++){
                Run("确认基准并预览");
                WaitDone();
                var copy=app.IActiveDoc2;
                Check(Temps().Length==1 && copy.GetPathName()==Temps()[0] && !Directory.Exists(output),"isolatedPreview");
                var v=Views((IDrawingDoc)copy).Single();
                var final=Signature(v);
                var originalNames=final.Replace("@"+Path.GetFileName(copy.GetPathName())+" ","@demo.SLDDRW ");
                Check(PlateCoordinates.All(v).Count==15 && signature.Split('|').All(s=>originalNames.Split('|').Contains(s)),"draftProtection");
                facts["draftDimensions"]="15";
                Run("继续调整");WaitDone();
                Check(!Directory.Exists(output) && Signature(v)==final,"noEarlyPair");
                if(step==0){
                    Run("放弃并删除副本");Click("确认放弃");WaitDone();
                    Original();Check(!Directory.Exists(output),"cancelNoFiles");
                    facts["draftDiscard"]="clean";
                    continue;
                }
                Directory.CreateDirectory(output);
                var sentinel=Path.Combine(output,"demo-复核.pdf");
                File.WriteAllText(sentinel,"keep");
                Run("已复核，另存两份");Click("返回");WaitDone();
                Check(File.ReadAllText(sentinel)=="keep" && Directory.GetFiles(output).Length==1,"noOverwrite");
                facts["existingOutput"]="protected";
                File.Delete(sentinel);Directory.Delete(output);
                Run("已复核，另存两份");WaitDone();
                Original();
                var delivered=Path.Combine(output,"demo-复核.SLDDRW");
                Check(Directory.GetFiles(output).Length==2 && File.Exists(delivered) &&
                    new FileInfo(Path.Combine(output,"demo-复核.pdf")).Length>0,"draftOutput");
                int err=0,warn=0;
                var reopened=app.OpenDoc6(delivered,3,1,"",ref err,ref warn);
                Check(reopened!=null && err==0 && warn==0 && reopened.GetPathName()==delivered,"reopenDraft");
                try {
                    var read=Views((IDrawingDoc)reopened).Single();
                    Check(Signature(read).Replace("@demo-复核.SLDDRW ","@demo.SLDDRW ")==originalNames && SheetReview.Read((IDrawingDoc)reopened).Findings.Count==0,"draftRoundTrip");
                    facts["draftReopen"]=PlateCoordinates.All(read).Count.ToString();
                }finally{app.CloseDoc(reopened.GetTitle());}
                Original();
                facts["draftPair"]="saved";
                facts["draftSource"]="unchanged";
            }
        }
    }
}
