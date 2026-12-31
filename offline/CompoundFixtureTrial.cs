using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // TC-TAP-04. Called only on the new BM02 stock, after both ISO
        // through taps and before naming the finished entry edges.
        void BuildCompoundEntries(IModelDoc2 part){
            bool Owned()=>part is IPartDoc && app.GetDocumentCount()==1 &&
                ReferenceEquals(app.IActiveDoc2,part) && String.IsNullOrEmpty(part.GetPathName()) &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate";
            IBody2 Body()=>((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false))
                .Cast<IBody2>().Single();
            Check(Owned(),"bm02CompoundOwner");
            var sm=part.SketchManager;

            // The outer rim belongs to the new cut. Only the surviving
            // pilot wall can corroborate the original through-thread intent.
            void Audit(int finished){
                string key="bm02Compound"+finished;
                Check(Owned() && sm.ActiveSketch==null,key+"Owner");
                var body=Body();
                Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                    LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,15d}),key+"Stock");
                var axes=BoreReader.ReadProfiles(body).OrderBy(a=>a.X).ToArray();
                Check(axes.Length==2 && axes[0].X==35 && axes[1].X==90 && axes.All(a=>a.Y==30 &&
                    a.Profile.Thickness==15 && a.Profile.Through && !a.Profile.Rear),key+"Sites");
                var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
                for(int i=0;i<axes.Length;i++){
                    string site=key+(i==0?"T01":"T02");
                    var profile=axes[i].Profile;
                    var walls=profile.Walls.Select(w=>(w.Start,w.End,w.A,w.B));
                    if(i>=finished){
                        Check(profile.Type==HoleProfile.Shape.Straight &&
                            walls.SequenceEqual(new[]{(0d,15d,5d,5d)}),site+"Straight");
                    }else if(i==0){
                        Check(profile.Type==HoleProfile.Shape.Countersink && Math.Abs(profile.EntryAngle-90)<1e-6 &&
                            walls.SequenceEqual(new[]{(0d,1d,7d,5d),(1d,15d,5d,5d)}),site+"Chamfer");
                    }else{
                        Check(profile.Type==HoleProfile.Shape.Counterbore &&
                            walls.SequenceEqual(new[]{(0d,5d,10d,10d),(5d,15d,5d,5d)}),site+"Counterbore");
                    }
                    Check(true,site+"Pilot");
                    var pilot=faces.Single(f=>{
                        var surface=(ISurface)f.GetSurface();
                        if(!surface.IsCylinder())return false;
                        var c=surface.CylinderParams as double[];
                        return c!=null && c.Length>=7 && BoreGeometry.Mm(c[0])==axes[i].X &&
                            BoreGeometry.Mm(c[1])==30 && Math.Abs(Math.Abs(c[5])-1)<1e-8 &&
                            BoreGeometry.Mm(2*c[6])==5;
                    });
                    var feature=pilot.GetFeature() as IFeature;
                    var data=feature?.GetDefinition() as IWizardHoleFeatureData2;
                    Check(data!=null && data.Type==(int)swWzdHoleTypes_e.swTapThruCosmeticThread &&
                        data.ThreadEndCondition==(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL &&
                        data.FastenerSize=="M6" && data.ThreadClass=="6H" &&
                        BoreGeometry.Mm(data.ThreadDiameter)==6 && BoreGeometry.Mm(data.ThruTapDrillDiameter)==5 &&
                        (data.ThreadDepth==0 || BoreGeometry.Mm(data.ThreadDepth)==15),site+"Wizard");
                }
            }

            void Cut(double x,double diameter,double depth,double draft){
                string key="bm02CompoundCut"+x;
                Check(Owned() && sm.ActiveSketch==null,key+"Owner");
                part.ClearSelection2(true);
                var face=((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                    var surface=(ISurface)f.GetSurface();
                    return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                        Math.Abs(((double[])surface.PlaneParams)[5]-.015)<1e-8;
                });
                Check(((IEntity)face).Select4(false,null) &&
                    ((ISelectionMgr)part.SelectionManager).GetSelectedObjectCount2(-1)==1,key+"Face");
                sm.InsertSketch(true);
                Check(Owned() && sm.ActiveSketch!=null,key+"Sketch");
                var math=(IMathUtility)app.GetMathUtility();
                var point=(IMathPoint)math.CreatePoint(new[]{x*.001,.030,.015});
                var p=(double[])((IMathPoint)point.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                bool old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,diameter*.0005)!=null,key+"Circle");
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                Check(Owned() && sm.ActiveSketch==null,key+"Ready");
                Check(part.FeatureManager.FeatureCut3(true,false,false,0,0,depth*.001,0,draft>0,false,false,false,
                    draft,0,false,false,false,false,false,true,true,false,false,false,0,0,false)!=null,key+"Create");
                part.ClearSelection2(true);
                part.ForceRebuild3(false);
            }
            Audit(0);
            Cut(35,7,1,Math.PI/4);
            Audit(1);
            Cut(90,10,5,0);
            Audit(2);
        }
    }
}
