using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // TC-ERR-01. Both circles belong to one extruded cut. No wizard,
        // named edges, hole schedule or cosmetic thread may supply intent.
        void MakeBm02(IModelDoc2 part,string partPath){
            var fixture=Path.GetFileName(Path.GetDirectoryName(partPath));
            bool BlankPath()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(partPath);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            IBody2 Body()=>Bodies().Cast<IBody2>().Single();
            Check(BlankPath() && Guid.TryParseExact(fixture,"N",out _) &&
                (Bodies()?.Length??0)==0 && part.SketchManager.ActiveSketch==null,"bm02Blank");
            var config=part.ConfigurationManager.ActiveConfiguration;
            config.Name="Plate";
            Check(config.Name=="Plate","bm02Config");
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null && plane.GetTypeName2()!="RefPlane")plane=(IFeature)plane.GetNextFeature();
            Check(plane!=null && plane.Select2(false,0),"bm02Plane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.250,.150,0)!=null,"bm02Rect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.015,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"bm02Stock");

            Check(BlankPath() && sm.ActiveSketch==null,"bm02Owner");
            part.ClearSelection2(true);
            var front=((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                var surface=(ISurface)f.GetSurface();
                return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                    Math.Abs(((double[])surface.PlaneParams)[5]-.015)<1e-8;
            });
            Check(((IEntity)front).Select4(false,null),"bm02Front");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null,"bm02Sketch");
            var math=(IMathUtility)app.GetMathUtility();
            var old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                foreach(var site in new[]{(x:35d,d:5d),(x:90d,d:6.8d)}){
                    var point=(IMathPoint)math.CreatePoint(new[]{site.x*.001,.030,.015});
                    var p=(double[])((IMathPoint)point.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                    Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,site.d*.0005)!=null,
                        "bm02Circle"+site.x);
                }
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,
                0,.015,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,
                0,0,false)!=null,"bm02Cut");
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            Check(BlankPath() && sm.ActiveSketch==null,"bm02BeforeSave");
            Save(part,partPath);

            var body=Body();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,15d}),"bm02Bounds");
            var bores=BoreReader.ReadProfiles(body).Select(a=>BoreGeometry.ForCallout(a)).OrderBy(b=>b.X).ToArray();
            var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var linked);
            Check(stamp==null && linked==null && bores.Length==2 &&
                bores[0].X==35 && bores[0].Size.Pilot==5 && bores[1].X==90 && bores[1].Size.Pilot==6.8 &&
                bores.All(b=>b.Y==30 && b.Size.Type==BoreGeometry.Kind.Through &&
                    b.Size.Face==BoreGeometry.Side.Both && b.Size.Purpose==HoleDesign.Use.Plain &&
                    String.IsNullOrEmpty(b.Size.Basis)),"bm02Plain");
            Check(ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() && part.GetPathName()==partPath &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate","bm02Saved");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(partPath);
            facts["bm02Bound"]="plain-through-2";
        }
    }
}
