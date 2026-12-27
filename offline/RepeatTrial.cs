using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void RepeatTrial(IModelDoc2 part,string folder){
            var first=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            var files=new[]{first,Path.ChangeExtension(first,".pdf"),Path.Combine(folder,"demo.SLDDRW")};
            var before=files.Select(File.ReadAllBytes).ToArray();
            var dir=Path.Combine(folder,"repeat");
            Directory.CreateDirectory(dir);
            var source=Path.Combine(dir,"demo.SLDDRW");
            File.Copy(first,source);
            int err=0,warn=0;
            var doc=app.OpenDoc6(source,3,1,"",ref err,ref warn);
            Check(doc!=null && doc.GetPathName()==source,"repeatPath");
            try{
                var layout=new PlateViews((IDrawingDoc)doc);
                var v=layout.Main;
                Check(err==0 && warn==0 && !doc.GetSaveFlag() && ReferenceEquals(part,v.ReferencedDocument) &&
                    ReferenceEquals(doc,app.IActiveDoc2) && PlateCoordinates.All(v).Count==18,"repeatOpen");
                var width=PlateCoordinates.All(v).Single(d=>Math.Abs(d.GetDimension2(0).SystemValue-.08)<1e-8);
                var ann=(IAnnotation)width.GetAnnotation();
                var p=(double[])ann.GetPosition();
                Check(ann.SetPosition2(p[0],p[1]-.006,p[2]),"repeatMove");
                doc.ForceRebuild3(false);
                void SaveSource(){
                    Check(ReferenceEquals(doc,app.IActiveDoc2) && doc.GetPathName()==source &&
                        doc.Save3(1,ref err,ref warn) && err==0 && warn==0 && !doc.GetSaveFlag(),"repeatSave");
                    var moved=(double[])ann.GetPosition();
                    Check(Math.Abs(moved[1]-p[1]+.006)<.000001 && Math.Abs(moved[0]-p[0])<.000001,"repeatDelta");
                }
                SaveSource();
                facts["manualShiftMm"]="-6";
                DraftTrial(doc,v,source,dir,true,true,control:"repeatFull");
                var group=PlateCoordinates.All(v).Single(d=>d.IsHoleCallout() && Math.Abs(d.GetDimension2(0).SystemValue-.003)<1e-8);
                doc.ClearSelection2(true);
                Check(((IAnnotation)group.GetAnnotation()).Select3(false,null) &&
                    ((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)==1 &&
                    doc.Extension.DeleteSelection2(0),"repeatRemoveGroup");
                doc.ForceRebuild3(false);
                SaveSource();
                Check(PlateCoordinates.All(v).Count==17 && PlateCoordinates.All(v).Count(d=>d.IsHoleCallout())==1 &&
                    PlateCoordinates.All(layout.Side).Count==1,"repeatPartial");
                facts["repairInput"]="18-without-6x3";
                foreach(var k in new[]{"draftDimensions","draftPair","draftReopen","draftSource","notesRerun","sheetCount",
                    "positions","existingOutput","sideThicknessMm","isoReopened"})facts.Remove(k);
                DraftTrial(doc,v,source,dir,true,true,control:"repeatRepair");
                facts["fixtureId"]=Path.GetFileName(folder);
                Check(files.Select((path,i)=>File.ReadAllBytes(path).SequenceEqual(before[i])).All(b=>b) &&
                    !part.GetSaveFlag(),"repeatProtected");
                facts["firstDelivery"]="unchanged";
            }finally{
                if(ReferenceEquals(app.IActiveDoc2,doc) && doc.GetPathName()==source)app.CloseDoc(doc.GetTitle());
            }
        }
    }
}
