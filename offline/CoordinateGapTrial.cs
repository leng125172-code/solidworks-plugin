using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void CoordinateGapTrial(ref IModelDoc2 doc,IView view,string folder,double x,double y){
            var edges=Visible(view);
            var datum=new[]{Side(edges,0),Side(edges,1)};
            var far=new[]{Side(edges,0,true),Side(edges,1,true)};
            for(int k=0;k<2;k++){
                var result=PlateCoordinates.Fill(app,doc,view,k,datum[k],Holes(edges),
                    k==0?x:x+.111,k==0?y-.078:y,k==0?410:287,datumEdges:datum,farEdges:far);
                Check(result=="created" && PlateCoordinates.Axis(view,k).Count==8,"gapSeed");
            }
            var seed=Path.Combine(folder,"complete.SLDDRW");
            Save(doc,seed);
            app.CloseDoc(doc.GetTitle());doc=null;
            var bytes=File.ReadAllBytes(seed);
            foreach(var key in new[]{"gapX","gapY","gapPair","gapDuplicate"}){
                int k=key=="gapY"?1:0;
                var dir=Directory.CreateDirectory(Path.Combine(folder,key)).FullName;
                var file=Path.Combine(dir,"demo.SLDDRW");
                File.Copy(seed,file);
                int err=0,warn=0;
                doc=app.OpenDoc6(file,3,1,"",ref err,ref warn);
                Check(doc!=null && doc.GetPathName()==file && err==0 && warn==0,"gapOpen");
                var v=new PlateViews((IDrawingDoc)doc).Main;
                var missing=key=="gapDuplicate"?new int[0]:key=="gapPair"?new[]{25,40}:new[]{k==0?30:35};
                if(key=="gapDuplicate"){
                    doc.ClearSelection2(true);
                    Check(v.SelectEntity(Side(Visible(v),1,true),false) &&
                        doc.AddHorizontalDimension2(x,y+.073,0)!=null,"gapDuplicateWidth");
                    doc.ClearSelection2(true);
                }
                foreach(var mm in missing){
                    var removed=PlateCoordinates.Axis(v,k).Single(d=>Math.Abs(d.GetDimension2(0).SystemValue*1000-mm)<1e-6);
                    doc.ClearSelection2(true);
                    Check(((IAnnotation)removed.GetAnnotation()).Select3(false,null) &&
                        ((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)==1 &&
                        doc.Extension.DeleteSelection2(0),"gapDelete");
                }
                doc.ForceRebuild3(false);
                Check(doc.Save3(1,ref err,ref warn) && err==0 && warn==0 && !doc.GetSaveFlag(),"gapSave");
                var remaining=PlateCoordinates.Axis(v,k);
                Check(remaining.Count==8-missing.Length &&
                    remaining.All(d=>missing.All(mm=>Math.Abs(d.GetDimension2(0).SystemValue*1000-mm)>.001)) &&
                    PlateCoordinates.Axis(v,1-k).Count==8 &&
                    PlateCoordinates.All(v).Count==(key=="gapDuplicate"?17:16-missing.Length),"gapCount");
                DraftTrial(doc,v,file,dir,true,true,control:key);
                app.CloseDoc(doc.GetTitle());doc=null;
            }
            Check(File.ReadAllBytes(seed).SequenceEqual(bytes) &&
                Directory.GetFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).Length==5 &&
                Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Length==0,"gapFiles");
            facts["fixtureId"]=Path.GetFileName(folder);
            facts["gapOutput"]="no-delivery";
        }

        void GapNotice(string key,IView view,string folder,Action<string> run,Action<string> click,Action wait,Action original){
            int pid=app.GetProcessID();
            var axis=key=="gapY"?"Y":"X";
            var value=key=="gapPair"?"25、40":axis=="X"?"30":"35";
            var expected=key=="gapDuplicate"?"C02 视图 "+view.Name+" 的 X 组与模型不匹配":
                "C01 视图 "+view.Name+" 的 "+axis+" 组缺少 "+(key=="gapPair"?2:1)+" 项坐标，距基准 "+value+" mm。";
            var before=Directory.GetFiles(folder).OrderBy(path=>path).ToArray();
            run("确认基准并补孔注");
            IntPtr dialog=IntPtr.Zero;
            for(int i=0;i<1800;i++){
                Thread.Sleep(100);
                dialog=FindReview(pid,"安装板助手 · 坐标补标与交付");
                if(dialog!=IntPtr.Zero && FindButton(dialog,"返回")!=IntPtr.Zero)break;
            }
            Check(dialog!=IntPtr.Zero,"gapNotice");
            facts[key+"FilesBefore"]=before.Length.ToString();
            bool matched=false;
            EnumChildWindows(dialog,(h,state)=>{
                var text=new StringBuilder(512);
                if(IsWindowVisible(h) && SendMessageTimeout(h,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                    text.Length>5){
                    facts[key+"Code"]=text.ToString().StartsWith("C01 ")?"C01":text.ToString().StartsWith("C02 ")?"C02":"other";
                    if(text.ToString().StartsWith(expected,StringComparison.Ordinal))matched=true;
                }
                return true;
            },IntPtr.Zero);
            bool blocked=FindButton(dialog,"已复核，另存两份")==IntPtr.Zero;
            click("返回");wait();original();
            Check(matched,key+"Message");
            Check(blocked,key+"Blocked");
            Check(before.SequenceEqual(Directory.GetFiles(folder).OrderBy(path=>path)),key+"Files");
            facts[key]=key=="gapDuplicate"?"C02-X":key=="gapPair"?"C01-25-40mm":"C01-"+value+"mm";
        }
    }
}
