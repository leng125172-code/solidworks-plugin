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
            facts["gapOutput"]="3-discarded-1-blocked-no-delivery";
            facts["gapEntry"]="SLDDRW-menu";
        }

        string GapSnapshot(IView source,string folder,string signature,string[] positions,string key){
            var copy=app.IActiveDoc2;
            var files=Directory.GetFiles(folder,"SWDraft-*.SLDDRW");
            Check(copy is IDrawingDoc && files.Length==1 && copy.GetPathName()==files[0] &&
                !Directory.Exists(Path.Combine(folder,"demo-复核")) &&
                !Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),key+"Isolated");
            var views=new PlateViews((IDrawingDoc)copy);
            var v=views.Main;
            Check(views.All.Count==3 && positions.SequenceEqual(views.Positions()) &&
                ReferenceEquals(v.ReferencedDocument,source.ReferencedDocument) &&
                v.ReferencedConfiguration==source.ReferencedConfiguration,key+"Views");
            var current=Signature(v);
            var normalized=current.Replace("@"+Path.GetFileName(files[0])+" ","@demo.SLDDRW ").Split('|');
            var saved=signature.Split('|');
            Check(saved.Length==(key=="gapPair"?14:15) && saved.All(s=>normalized.Count(t=>t==s)==1),
                key+"OriginalNamesValuesPositions");
            var edges=Visible(v);
            var datum=new[]{Side(edges,0),Side(edges,1)};
            var far=new[]{Side(edges,0,true),Side(edges,1,true)};
            var holes=Holes(edges);
            Check(holes.Length==7,key+"Holes");
            for(int axis=0;axis<2;axis++){
                var rows=PlateCoordinates.Axis(v,axis);
                var expected=new[]{0,20,25,30,35,40,45,axis==0?80:50};
                Check(rows.Count==8 && rows.Select((d,i)=>Math.Abs(
                    d.GetDimension2(0).SystemValue*1000-expected[i])<1e-6).All(ok=>ok) &&
                    PlateCoordinates.MatchesAxis(app,v,axis,datum[axis],holes,datum,far),key+"Axis"+axis);
                facts[key+(axis==0?"ValuesX":"ValuesY")]=string.Join(",",rows.Select(
                    d=>(int)Math.Round(d.GetDimension2(0).SystemValue*1000)));
            }
            facts[key+"Preserved"]=saved.Length.ToString();
            return current;
        }

        void GapRepair(string key,IView view,string folder,string signature,string[] positions,
            Action<string> run,Action<string> click,Action wait,Action original){
            run("标尺寸和孔注");wait();
            string first=GapSnapshot(view,folder,signature,positions,key);
            run("继续调整");wait();
            Check(first==GapSnapshot(view,folder,signature,positions,key),key+"Stable");
            run("删除临时副本");click("确认删除");wait();original();
            Check(!Directory.EnumerateDirectories(folder).Any() &&
                !Directory.EnumerateFiles(folder,"*.pdf").Any(),key+"Discard");
            facts[key]=key=="gapPair"?"repaired-X-25-40":key=="gapY"?"repaired-Y-35":"repaired-X-30";
            facts[key+"Review"]="references-checked-stable-discarded";
        }

        void GapNotice(string key,IView view,string folder,Action<string> run,Action<string> click,Action wait,Action original){
            Check(key=="gapDuplicate","gapDuplicateOnly");
            int pid=app.GetProcessID();
            var expected="C02 视图 "+view.Name+" 的 X 组与模型不匹配";
            var before=Directory.GetFiles(folder).OrderBy(path=>path).ToArray();
            run("标尺寸和孔注");
            IntPtr dialog=IntPtr.Zero;
            for(int i=0;i<1800;i++){
                Thread.Sleep(100);
                dialog=FindReview(pid,"安装板助手 · 出图、补标与另存");
                if(dialog!=IntPtr.Zero && FindButton(dialog,"返回")!=IntPtr.Zero)break;
            }
            Check(dialog!=IntPtr.Zero,"gapNotice");
            bool matched=false;
            EnumChildWindows(dialog,(h,state)=>{
                var text=new StringBuilder(512);
                if(IsWindowVisible(h) && SendMessageTimeout(h,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                    text.Length>5){
                    if(text.ToString().StartsWith(expected,StringComparison.Ordinal))matched=true;
                }
                return true;
            },IntPtr.Zero);
            bool blocked=FindButton(dialog,SWOffline.Layout.PlatePrompts.Save)==IntPtr.Zero;
            click("返回");wait();original();
            Check(matched,key+"Message");
            Check(blocked,key+"Blocked");
            Check(before.SequenceEqual(Directory.GetFiles(folder).OrderBy(path=>path)),key+"Files");
            facts[key]="C02-X";
        }
    }
}
