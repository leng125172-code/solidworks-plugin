using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Test an existing installed delivery, never author an alternative drawing.
        // Open the copied part first so all views must resolve to the owned copy.
        void H13Change(string folder){
            string root=Directory.GetParent(folder).FullName;
            string[] pin=File.ReadAllLines(Path.Combine(root,"H13.change"));
            string id=Path.GetFileName(folder);
            Check(pin.Length==5 && Guid.TryParseExact(pin[0],"N",out var source) &&
                source.ToString("N")==pin[0] && pin[0]!=id && pin.Skip(1).All(h=>h.Length==64) &&
                !Directory.EnumerateFileSystemEntries(folder).Any(),"changePin");
            string origin=Path.Combine(root,pin[0]);
            const string leaf="demo-复核";
            string delivery=Path.Combine(origin,leaf);
            string partPath=Path.Combine(folder,"demo.SLDPRT");
            string drawingPath=Path.Combine(folder,leaf+".SLDDRW");
            var originals=new[]{Path.Combine(origin,"demo.SLDPRT"),Path.Combine(delivery,leaf+".SLDDRW"),
                Path.Combine(delivery,leaf+".pdf"),Path.Combine(System.Environment.GetFolderPath(
                    System.Environment.SpecialFolder.ProgramFiles),"SWPlateAssistant","SWPlateAssistant.dll")};
            bool Local(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
            bool Intact()=>new[]{root,origin,delivery,folder}.All(Local) &&
                originals.All(Local) && originals.Select(LayeredHash).SequenceEqual(pin.Skip(1));
            Check(Intact() && app.GetDocumentCount()==0 && product!=null,"changeOriginals");
            File.Copy(originals[0],partPath,false);
            File.Copy(originals[1],drawingPath,false);
            Check(Local(partPath) && Local(drawingPath) && LayeredHash(partPath)==pin[1] &&
                LayeredHash(drawingPath)==pin[2],"changeCopies");
            facts["fixtureId"]=id;
            facts["h13Origin"]=pin[0];
            facts["entryPoint"]="SLDDRW";
            facts["partHash"]=pin[1];
            facts["h13DrawingSha256"]=pin[2];
            facts["h13PdfSha256"]=pin[3];
            IModelDoc2 part=null,doc=null;
            bool reviewPending=false;
            bool Active(IModelDoc2 m,string path,int count)=>m!=null && app.GetDocumentCount()==count &&
                ReferenceEquals(app.IActiveDoc2,m) && m.GetPathName()==path;
            void OpenPart(string hash){
                int err=0,warn=0;
                Check(app.GetDocumentCount()==0 && LayeredHash(partPath)==hash,"changePartClosed");
                part=app.OpenDoc6(partPath,1,1,"Plate",ref err,ref warn);
                Check(Active(part,partPath,1) && err==0 && warn==0 && !part.GetSaveFlag() &&
                    part.ConfigurationManager.ActiveConfiguration.Name=="Plate","changePartOpen");
            }
            void OpenSheet(){
                int err=0,warn=0;
                Check(Active(part,partPath,1) && !part.GetSaveFlag() &&
                    LayeredHash(drawingPath)==pin[2],"changeOpenOwner");
                doc=app.OpenDoc6(drawingPath,3,1,"",ref err,ref warn);
                facts["changeOpenCodes"]=err+"/"+warn;
                Check(Active(doc,drawingPath,2) && err==0 && warn==0,"changeDrawingOpen");
                var views=new PlateViews((IDrawingDoc)doc);
                Check(views.All.Count==3 && views.All.All(v=>v.ReferencedConfiguration=="Plate" &&
                    ReferenceEquals(v.ReferencedDocument,part)),"changeReferences");
            }
            void CloseCopies(){
                // Only discard in-memory changes in these two disposable copies.
                if(Active(doc,drawingPath,2)){app.CloseDoc(doc.GetTitle());doc=null;}
                if(Active(part,partPath,1)){app.CloseDoc(part.GetTitle());part=null;}
            }
            try{
                OpenPart(pin[1]);
                OpenSheet();
                InspectH13(doc,part,false);
                ModelHoleSchedule.CheckSeal(doc);
                string[] prior=ChangeRims(doc,part,5);
                Check(facts["h13Before"]=="5/5","changeInitialCallouts");
                CloseCopies();
                OpenPart(pin[1]);
                ChangeFrontDepth(part);
                int err=0,warn=0;
                Check(Active(part,partPath,1) && Intact() && part.Save3(1,ref err,ref warn) &&
                    err==0 && warn==0 && !part.GetSaveFlag(),"changeSave");
                CloseCopies();
                var changed=LayeredHash(partPath);
                Check(changed!=pin[1],"changeSavedPart");
                facts["h13ChangedSha256"]=changed;
                OpenPart(changed);
                OpenSheet();
                doc.ForceRebuild3(false);
                var after=ChangeRims(doc,part,6);
                Check(prior.SequenceEqual(after),"changeOtherHoles");
                // The input design still specifies 5 mm. Require the installed
                // read-only command to flag this specific mismatch by location.
                const string issue="H20 孔位、厚度或孔型已变化，请重新核对设计。（孔中心 X=105，Y=75 mm）";
                reviewPending=true;
                DispatchReview("关闭",expectedIssue:issue);
                // ShowDialog can return before the add-in's finally resets reviewing.
                // Do not close either document while the command still owns it.
                int polls=WaitInstalledReview();
                facts["h13ReviewPolls"]=polls.ToString();
                facts["h13ReviewReturned"]="idle";
                Check(Active(doc,drawingPath,2) && !part.GetSaveFlag(),"changeReviewOwner");
                reviewPending=false;
                facts["h13Stale"]="review-H20";
                Check(facts["h13Callouts"]=="6/5","changeDepthNotUpdated");
                CloseCopies();
                Check(app.GetDocumentCount()==0 && LayeredHash(partPath)==changed,"changeClosed");
            }finally{
                if(!reviewPending)CloseCopies();
                else facts["h13Retained"]="unconfirmed-review-state";
                bool intact=Intact() && LayeredHash(drawingPath)==pin[2];
                facts["h13Source"]=intact?"unchanged":"changed";
                if(!intact)Check(false,"changeOriginalChanged");
            }
        }

        void ChangeFrontDepth(IModelDoc2 part){
            var body=((object[])((IPartDoc)part).GetBodies2(0,false)).Cast<IBody2>().Single();
            var face=((object[])body.GetFaces()).Cast<IFace2>().Single(f=>{
                var s=(ISurface)f.GetSurface();
                if(!s.IsCylinder())return false;
                var c=(double[])s.CylinderParams;
                return BoreGeometry.Mm(c[0])==105 && BoreGeometry.Mm(c[1])==75 &&
                    BoreGeometry.Mm(c[6]*2)==13 && Math.Abs(Math.Abs(c[5])-1)<1e-8;
            });
            var owner=(IFeature)face.GetFeature();
            string type=owner.GetTypeName2();
            if(type=="ICE")type=owner.GetTypeName();
            Check(type=="Cut" || type=="CutExtrude","changeCut");
            var depth=(IDimension)part.Parameter("D1@"+owner.Name);
            Check(depth!=null && BoreGeometry.Mm(depth.SystemValue)==5,"changeDrivingDepth");
            depth.SystemValue=.006;
            part.ForceRebuild3(false);
            Check(BoreGeometry.Mm(depth.SystemValue)==6,"changeRebuiltDepth");
        }

        string[] ChangeRims(IModelDoc2 doc,IModelDoc2 part,int front){
            var views=new PlateViews((IDrawingDoc)doc);
            Check(views.All.Count==3 && views.All.All(v=>ReferenceEquals(v.ReferencedDocument,part) &&
                v.ReferencedConfiguration=="Plate") && views.All.Select(v=>PlateCoordinates.All(v).Count())
                .SequenceEqual(new[]{23,1,0}),"changeViewCounts");
            var bores=BoreReader.Read(views.Main);
            bool IsMouth(BoreGeometry b,bool rear,int depth)=>b.X==(rear?15:105) && b.Y==(rear?45:75) &&
                b.Size.Type==BoreGeometry.Kind.Counterbore && b.Size.Pilot==7 && b.Size.Outer==13 &&
                b.Size.Depth==depth && b.Size.Face==(rear?BoreGeometry.Side.Rear:BoreGeometry.Side.Front);
            Check(bores.Length==12 && bores.Count(b=>IsMouth(b,false,front))==1 &&
                bores.Count(b=>IsMouth(b,true,5))==1,"changeModelDepths");
            if(front==6)facts["h13After"]="6/5";
            var notes=PlateCoordinates.All(views.Main).Where(d=>d.IsHoleCallout()).Select(d=>{
                var edge=(IEdge)((object[])((IAnnotation)d.GetAnnotation()).GetAttachedEntities3()).Single();
                var c=(double[])((ICurve)edge.GetCurve()).CircleParams;
                return (x:BoreGeometry.Mm(c[0]),y:BoreGeometry.Mm(c[1]),z:BoreGeometry.Mm(c[2]),
                    diameter:BoreGeometry.Mm(c[6]*2),text:BoreNotes.Label(d));
            }).ToArray();
            Check(notes.Length==12 && notes.Select(n=>(n.x,n.y)).Distinct().Count()==12,"changeCalloutCount");
            string Read(bool rear){
                var n=notes.Single(t=>t.x==(rear?15:105) && t.y==(rear?45:75));
                Check(n.diameter==13 && n.z==(rear?0:20),"changeRim");
                const string pilot="<MOD-DIAM>7贯穿";
                string head=pilot+(rear?"反面":"")+"<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>";
                return n.text==head+"5"?"5":n.text==head+"6"?"6":"invalid";
            }
            facts[front==5?"h13Before":"h13Callouts"]=Read(false)+"/"+Read(true);
            return notes.Where(n=>n.x!=105 || n.y!=75).OrderBy(n=>n.x).ThenBy(n=>n.y)
                .Select(n=>FormattableString.Invariant($"{n.x}/{n.y}/{n.z}/{n.diameter}/{n.text}")).ToArray();
        }
    }
}
