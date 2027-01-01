using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Only the open sources and their optional SOLIDWORKS locks may remain.
        static bool Bm02SourceOnly(string folder,string source,bool drawing){
            var names=drawing?new[]{"demo.SLDPRT","demo.SLDDRW"}:new[]{"demo.SLDPRT"};
            var allowed=names.Concat(names.Select(name=>"~$"+name));
            return String.Equals(source,Path.Combine(folder,names.Last()),StringComparison.OrdinalIgnoreCase) &&
                names.All(name=>File.Exists(Path.Combine(folder,name))) &&
                (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0 &&
                Directory.EnumerateFileSystemEntries(folder).All(path=>
                    allowed.Contains(Path.GetFileName(path),StringComparer.OrdinalIgnoreCase) &&
                    (File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0);
        }

        string[] Bm02ConflictAnchors(IModelDoc2 doc,IModelDoc2 part,out string kept){
            var drawing=(IDrawingDoc)doc;
            var layout=new PlateViews(drawing);
            Check(drawing.GetSheetCount()==1 && layout.All.All(v=>ReferenceEquals(v.ReferencedDocument,part) &&
                v.ReferencedConfiguration=="Plate") &&
                layout.All.Select(v=>PlateCoordinates.All(v).Count).SequenceEqual(new[]{3,0,0}),"bm02ConflictViews");
            var edges=Visible(layout.Main);
            var datum=new[]{PlateBorder(edges,0,0),PlateBorder(edges,1,0)};
            var far=new[]{PlateBorder(edges,0,250),PlateBorder(edges,1,150)};
            var openings=BoreReader.Openings(Holes(edges),BoreReader.Read(layout.Main));
            var width=PlateCoordinates.All(layout.Main).Single(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)==250);
            var refs=((IAnnotation)width.GetAnnotation()).GetAttachedEntities3() as object[];
            Check(refs?.Length==1 && refs[0] is IEdge && app.IsSame(refs[0],far[1])==1 &&
                openings.Length==1 && PlateCoordinates.MatchesAxis(app,layout.Main,0,datum[0],openings,datum,far),
                "bm02ConflictAssociations");
            return PlateAnchors(doc,"bm02",out kept,true);
        }

        // TC-ERR-02. Validate the actual installed product's visible reason.
        // Never accept a generic H20, a different site or an unrelated message.
        // Retain only the verified code and coordinates, never arbitrary UI text.
        static bool Bm02IssuePrompt(IntPtr dialog,Func<string,bool> expected){
            int reasons=0,headings=0,buttons=0;
            bool unknown=false;
            EnumChildWindows(dialog,(child,state)=>{
                if(!IsWindowVisible(child))return true;
                var name=new StringBuilder(128);
                var text=new StringBuilder(512);
                if(GetClassName(child,name,name.Capacity)==0 ||
                    SendMessageTimeout(child,13,new IntPtr(text.Capacity),text,2,500,out _)==IntPtr.Zero){
                    unknown=true;
                    return false;
                }
                var cls=name.ToString();
                var label=text.ToString();
                if(cls=="Button" || cls.StartsWith("WindowsForms10.BUTTON.",StringComparison.OrdinalIgnoreCase)){
                    buttons++;
                    if(!IsWindowEnabled(child) || label!="返回")unknown=true;
                }else if(expected(label))reasons++;
                else if(label=="请检查当前图纸")headings++;
                else if(label.Length!=0)unknown=true;
                return !unknown;
            },IntPtr.Zero);
            return !unknown && reasons==1 && headings==1 && buttons==1;
        }

        void VerifyBm02Conflict(int pid,string title,IntPtr frame,Action<string,IntPtr> clickKnown){
            IntPtr warning=IntPtr.Zero;
            for(int i=0;i<1200;i++){
                Thread.Sleep(100);
                warning=FindReview(pid,title);
                if(warning!=IntPtr.Zero)break;
                // Do not wait for a warning after the command has already
                // returned to idle without showing a conflict.
                if(i>=10 && IsWindowEnabled(frame)){
                    try{
                        if((int)CadSession.ReadCommandInfo(app,"CanConfigure")==1)break;
                    }catch(COMException ex) when(ex.HResult==unchecked((int)0x80010001) ||
                        ex.HResult==unchecked((int)0x8001010A)){}
                }
            }
            Check(warning!=IntPtr.Zero,"bm02ConflictMissingWarning");
            // Allow the WinForms controls to paint before checking the full prompt.
            Thread.Sleep(500);
            Check(FindReview(pid,title)==warning && IsWindowEnabled(warning) &&
                FindButton(warning,"返回")!=IntPtr.Zero && Bm02IssuePrompt(warning,
                    label=>label=="H20 孔位、厚度或孔型已变化，请重新核对设计。（孔中心 X=35，Y=30 mm）"),
                "bm02ConflictWrongPrompt");
            facts["bm02ConflictCode"]="H20";
            facts["bm02ConflictSite"]="35/30";
            clickKnown("返回",warning);
            for(int i=0;i<300;i++){
                Check(FindReview(pid,title)==IntPtr.Zero,"bm02ConflictUnexpectedPrompt");
                if(IsWindowEnabled(frame)){
                    try{
                        if((int)CadSession.ReadCommandInfo(app,"CanConfigure")==1)return;
                    }catch(COMException ex) when(ex.HResult==unchecked((int)0x80010001) ||
                        ex.HResult==unchecked((int)0x8001010A)){}
                }
                Thread.Sleep(100);
            }
            Check(false,"bm02ConflictCommandTimeout");
        }
    }
}
