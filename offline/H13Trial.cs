using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void H13(ref IModelDoc2 owned,string path){
            h13Trace=Path.Combine(Path.GetDirectoryName(path),"h13-stages.log");
            var part=owned;
            var config=part.ConfigurationManager.ActiveConfiguration;
            config.Name="Plate";
            Check(config.Name=="Plate","h13Config");
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null && plane.GetTypeName2()!="RefPlane")plane=(IFeature)plane.GetNextFeature();
            Check(plane!=null && plane.Select2(false,0),"h13Plane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.CreateCornerRectangle(0,0,0,.120,.090,0)!=null,"h13Rect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.020,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"h13Stock");
            void Tap(int id,double depth,double thread){
                string key="h13Hole"+id;
                part.ClearSelection2(true);
                double x=(15+(id-1)%4*30)*.001,y=(75-(id-1)/4*30)*.001;
                // Select the stock face directly. Screen picking rounds the
                // requested axis to a pixel and editing the wizard sketch
                // afterwards requires entering an interactive edit state.
                var front=((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                    var surface=(ISurface)f.GetSurface();
                    return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                        Math.Abs(((double[])surface.PlaneParams)[5]-.020)<1e-8;
                });
                var selection=(ISelectionMgr)part.SelectionManager;
                Check(((IEntity)front).Select4(false,null) &&
                    selection.GetSelectedObjectCount2(-1)==1,key+"Face");
                Check(selection.SetSelectionPoint2(1,-1,x,y,.020),key+"SetPoint");
                var point=selection.GetSelectionPoint2(1,-1) as double[];
                Check(point!=null && point.Length>=3 && Math.Abs(point[0]-x)<1e-9 &&
                    Math.Abs(point[1]-y)<1e-9 && Math.Abs(point[2]-.020)<1e-9,key+"Point");
                bool through=depth==20;
                var feature=part.FeatureManager.HoleWizard5((int)swWzdGeneralHoleTypes_e.swWzdTap,
                    (int)swWzdHoleStandards_e.swStandardISO,(int)swWzdHoleStandardFastenerTypes_e.swStandardISOTappedHole,
                    "M10",(short)(through?1:0),.0085,depth*.001,-1,thread*.001,-1,-1,-1,-1,
                    through?-1:118*Math.PI/180,(int)swWzdHoleCosmeticThreadTypes_e.swCosmeticThreadWithoutCallout,
                    (int)(through?swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL:
                        swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND),-1,-1,-1,-1,
                    "6H",false,true,true,false,false,false);
                Check(feature!=null,key+"Create");
                var data=feature.GetDefinition() as IWizardHoleFeatureData2;
                Check(data!=null,key+"Read");
                double pilot=through?data.ThruTapDrillDiameter:data.TapDrillDiameter;
                facts[key]=data.Type+" "+pilot+" "+data.FastenerSize+" "+data.ThreadClass+" "+data.ThreadDepth+" end="+data.ThreadEndCondition;
                bool full=data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                    data.ThreadEndCondition==(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL;
                Check(Math.Abs(pilot-.0085)<1e-8 && through==full &&
                    (full && data.ThreadDepth==0 || Math.Abs(data.ThreadDepth-thread*.001)<1e-8),key+"Tap");
                part.ClearSelection2(true);
                part.ForceRebuild3(false);
                var cylinders=((object[])feature.GetFaces()).Cast<IFace2>()
                    .Select(f=>(ISurface)f.GetSurface()).Where(f=>f.IsCylinder())
                    .Select(f=>(double[])f.CylinderParams).ToArray();
                Check(cylinders.Length>0 && cylinders.All(c=>c.Length>=7 &&
                    Math.Abs(c[0]-x)<1e-9 && Math.Abs(c[1]-y)<1e-9 &&
                    Math.Abs(Math.Abs(c[5])-1)<1e-8),key+"Axis");
            }
            Tap(10,20,20);Tap(11,16,12);
            CutBores(part,twelve:true);
            part.ForceRebuild3(false);
            IBody2 Body()=>((object[])((IPartDoc)part).GetBodies2(0,false)).Cast<IBody2>().Single();
            BoreGeometry[] Read(){
                var axes=BoreReader.ReadProfiles(Body());
                foreach(var a in axes)facts["axis"+a.X+"_"+a.Y]=a.Profile.Type+" "+String.Join("/",
                    a.Profile.Walls.Select(w=>w.A+">"+w.B+"@"+w.End));
                return axes.Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
            }
            Check(true,"h13Profiles");
            var holes=Read();
            Check(holes.Length==12,"h13Count");
            var fields=File.ReadAllLines(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","H13.properties")).Select(l=>l.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
            var records=HoleSchedule.Read(k=>fields[k],"Plate",12);
            var edges=((object[])Body().GetEdges()).Cast<IEdge>().ToArray();
            var heights=BoreNotes.FaceHeights(Body());
            var rims=edges.Select(edge=>new{edge,match=BoreNotes.OpeningMatcher(edge)}).ToArray();
            foreach(var r in records){
                Check(true,"h13Rim"+r.Site.Id);
                var hit=holes.Single(b=>b.X==r.Site.X && b.Y==r.Site.Y);
                var rim=rims.Single(e=>e.match(hit,heights(hit.Size))).edge;
                Check(((IPartDoc)part).SetEntityName(rim,r.Site.Id),"h13Name"+r.Site.Id);
            }
            foreach(var f in fields)Check(part.Extension.get_CustomPropertyManager("Plate").Add3(f.Key,
                (int)swCustomInfoType_e.swCustomInfoText,f.Value,0)==0,"h13Properties");
            Save(part,path);
            facts["fixtureId"]=Path.GetFileName(Path.GetDirectoryName(path));facts["partHash"]=LayeredHash(path);
            app.CloseDoc(part.GetTitle());owned=null;
            int err=0,warn=0;
            owned=part=app.OpenDoc6(path,1,1,"",ref err,ref warn);
            Check(part!=null && err==0 && warn==0,"h13Reopen");
            var reopened=Read();
            Check(true,"h13Bind");
            var stamp=ModelHoleSchedule.Bind(part,"Plate",reopened,null,out var linked);
            Check(stamp!=null && linked.Length==12 && linked.Count(r=>r.Purpose==HoleDesign.Use.Thread)==2,"h13Schedule");
            facts["h13Bound"]=linked.Length.ToString();
        }
    }
}
