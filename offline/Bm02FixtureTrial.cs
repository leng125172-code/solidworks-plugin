using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // TC-ERR-01 and the positive control share stock, centres and pilot diameters.
        void MakeBm02(IModelDoc2 part,string partPath,bool tapped=false){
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
            IFace2 Front()=>((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                var surface=(ISurface)f.GetSurface();
                return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                    Math.Abs(((double[])surface.PlaneParams)[5]-.015)<1e-8;
            });
            void Plain(){
                // One extruded cut. No wizard, named edges, schedule or cosmetic thread.
                Check(((IEntity)Front()).Select4(false,null),"bm02Front");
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
            }
            void Tap(string size,double x,double pilot){
                string key="bm02"+size;
                // As in H13, attach the exact model point to the selected face.
                // Reacquire the face after each wizard changes the solid.
                part.ClearSelection2(true);
                var selection=(ISelectionMgr)part.SelectionManager;
                Check(BlankPath() && sm.ActiveSketch==null && ((IEntity)Front()).Select4(false,null) &&
                    selection.GetSelectedObjectCount2(-1)==1,key+"Face");
                Check(selection.SetSelectionPoint2(1,-1,x,.030,.015),key+"SetPoint");
                var point=selection.GetSelectionPoint2(1,-1) as double[];
                Check(point!=null && point.Length>=3 && Math.Abs(point[0]-x)<1e-9 &&
                    Math.Abs(point[1]-.030)<1e-9 && Math.Abs(point[2]-.015)<1e-9,key+"Point");
                const int end=(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL;
                var feature=part.FeatureManager.HoleWizard5((int)swWzdGeneralHoleTypes_e.swWzdTap,
                    (int)swWzdHoleStandards_e.swStandardISO,(int)swWzdHoleStandardFastenerTypes_e.swStandardISOTappedHole,
                    size,(short)1,pilot,.015,-1,.015,-1,-1,-1,-1,-1,
                    (int)swWzdHoleCosmeticThreadTypes_e.swCosmeticThreadWithoutCallout,
                    end,-1,-1,-1,-1,"6H",false,true,true,false,false,false);
                Check(feature!=null,key+"Create");
                var data=feature.GetDefinition() as IWizardHoleFeatureData2;
                Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                    data.ThreadEndCondition==end && Math.Abs(data.ThruTapDrillDiameter-pilot)<1e-8 &&
                    (data.ThreadDepth==0 || Math.Abs(data.ThreadDepth-.015)<1e-8),key+"Through");
                part.ClearSelection2(true);
                part.ForceRebuild3(false);
            }
            BoreGeometry[] Read()=>BoreReader.ReadProfiles(Body()).Select(a=>BoreGeometry.ForCallout(a))
                .OrderBy(b=>b.X).ToArray();
            if(tapped){
                Tap("M6",.035,.005);
                Tap("M8",.090,.0068);
                // The nominal and pitch are explicit design inputs, never inferred from a pilot.
                var holes=Read();
                var edges=((object[])Body().GetEdges()).Cast<IEdge>().ToArray();
                var props=part.Extension.get_CustomPropertyManager("Plate");
                void Add(string key,string value){
                    Check(props.Add3(key,(int)swCustomInfoType_e.swCustomInfoText,value,0)==0,"bm02"+key);
                }
                Add("SWP_Holes","7|Plate|R1|2");
                Add("SWP_Hole_1","T01|35|30|15|front|through|5|15|thread|6|1|15|6H|D01|0|0|0|-|-|-|-");
                Add("SWP_Hole_2","T02|90|30|15|front|through|6.8|15|thread|8|1.25|15|6H|D02|0|0|0|-|-|-|-");
                Check(holes.Length==2,"bm02TapCount");
                for(int i=0;i<2;i++){
                    string id=i==0?"T01":"T02";
                    var rim=edges.Single(e=>BoreNotes.IsOpening(e,holes[i],15));
                    Check(((IPartDoc)part).SetEntityName(rim,id),"bm02Rim"+id);
                }
            }else Plain();
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            Check(BlankPath() && sm.ActiveSketch==null,"bm02BeforeSave");
            Save(part,partPath);

            var body=Body();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,15d}),"bm02Bounds");
            var bores=Read();
            var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var linked);
            Check(bores.Length==2 && bores[0].X==35 && bores[0].Size.Pilot==5 &&
                bores[1].X==90 && bores[1].Size.Pilot==6.8 &&
                bores.All(b=>b.Y==30 && b.Size.Type==BoreGeometry.Kind.Through &&
                    b.Size.Face==BoreGeometry.Side.Both),"bm02Geometry");
            if(tapped){
                // Bind independently checks the wizard owning each measured wall.
                Check(stamp!=null && linked?.Length==2 && linked[0].Site.Id=="T01" && linked[1].Site.Id=="T02" &&
                    bores.All(b=>BoreGeometry.BoundTap(b.Size) && b.Size.ThreadDepth==15) &&
                    bores[0].Size.Nominal==6 && bores[0].Size.Pitch==1 && bores[0].Size.Basis=="D01" &&
                    bores[1].Size.Nominal==8 && bores[1].Size.Pitch==1.25 && bores[1].Size.Basis=="D02","bm02Tapped");
            }else Check(stamp==null && linked==null && bores.All(b=>b.Size.Purpose==HoleDesign.Use.Plain &&
                String.IsNullOrEmpty(b.Size.Basis)),"bm02Plain");
            Check(ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() && part.GetPathName()==partPath &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate","bm02Saved");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(partPath);
            facts["bm02Bound"]=tapped?"tap-through-2":"plain-through-2";
        }
    }
}
