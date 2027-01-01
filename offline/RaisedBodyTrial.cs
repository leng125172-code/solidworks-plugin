using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool RaisedMode(string mode)=>RaisedId(mode)!=null;
        static string RaisedId(string mode){
            switch(mode){
                case "engraisedsteppart":case "engraisedstepdrawing":return "raisedstep";
                case "engraisedbosspart":case "engraisedbossdrawing":return "raisedboss";
                case "engraisedribpart":case "engraisedribdrawing":return "raisedrib";
                default:return null;
            }
        }

        static string RaisedRecord(string id){
            switch(id){
                case "raisedstep":return "V1|Plate|R3|STEP|+Z|66,40,16,0,20,20,12";
                case "raisedboss":return "V1|Plate|R3|BOSS|+Z|66,40,16,33,20,24,12";
                case "raisedrib":return "V1|Plate|R3|RIB|+Z|66,40,16,0,18,4,14";
                default:throw new InvalidDataException("raisedMode");
            }
        }

        void MakeRaised(IModelDoc2 part,string path,string mode){
            string id=RaisedId(mode),record=RaisedRecord(id);
            string folder=Path.GetDirectoryName(path),fixture=Path.GetFileName(folder);
            string root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures");
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path) && !Directory.Exists(path);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(Owned() && Guid.TryParseExact(fixture,"N",out _) && path==Path.Combine(root,fixture,"demo.SLDPRT") &&
                (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0 && (Bodies()?.Length??0)==0 &&
                part.SketchManager.ActiveSketch==null,"raisedBlank");
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            int planes=0;
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null){
                if(plane.GetTypeName2()=="RefPlane" && ++planes==3)break;
                plane=(IFeature)plane.GetNextFeature();
            }
            Check(plane!=null && Owned() && plane.Select2(false,0),"raisedRightPlane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null,"raisedSketch");
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            // YZ millimetres, translated to the benchmark's Y=-20..20 datum.
            Pt Local(double y,double z){
                var vertex=(IMathPoint)math.CreatePoint(new[]{0d,(y-20)*.001,z*.001});
                var xyz=(double[])((IMathPoint)vertex.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(xyz[2])<1e-8,"raisedPlane");
                return new Pt(xyz[0],xyz[1]);
            }
            // P07 has one flush shoulder. P11 has a central rib and two lands.
            // P08 starts as plain stock, then the top face receives a merged circular pad.
            var points=id=="raisedboss"?
                new[]{Local(0,0),Local(40,0),Local(40,16),Local(0,16)}:id=="raisedstep"?
                new[]{Local(0,0),Local(40,0),Local(40,28),Local(20,28),Local(20,16),Local(0,16)}:
                new[]{Local(0,0),Local(40,0),Local(40,16),Local(22,16),Local(22,30),Local(18,30),Local(18,16),Local(0,16)};
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                for(int i=0;i<points.Length;i++){
                    var a=points[i];var b=points[(i+1)%points.Length];
                    Check(sm.CreateLine(a.X,a.Y,0,b.X,b.Y,0)!=null,"raisedLine");
                }
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(Owned() && part.FeatureManager.FeatureExtrusion2(true,false,false,
                (int)swEndConditions_e.swEndCondMidPlane,0,.066,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"raisedExtrude");
            if(id=="raisedboss"){
                part.ClearSelection2(true);
                Check(Owned() && Bodies()?.Length==1,"raisedBossStock");
                var stock=(IBody2)Bodies().Single();
                var top=((object[])stock.GetFaces()).Cast<IFace2>().Where(f=>
                    ((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]>.999999).ToArray();
                Check(top.Length==1 && ((IEntity)top[0]).Select4(false,null),"raisedBossFace");
                sm.InsertSketch(true);
                Check(Owned() && sm.ActiveSketch!=null,"raisedBossSketch");
                // Model origin is at the bottom centre, datum is the lower-left corner.
                var center=(IMathPoint)math.CreatePoint(new[]{0d,0d,.016});
                var local=(double[])((IMathPoint)center.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    Check(Math.Abs(local[2])<1e-8 && sm.CreateCircleByRadius(local[0],local[1],0,.012)!=null,
                        "raisedBossCircle");
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                Check(Owned() && part.FeatureManager.FeatureExtrusion2(true,false,false,
                    (int)swEndConditions_e.swEndCondBlind,0,.012,0,false,false,false,false,
                    0,0,false,false,false,false,true,true,true,0,0,false)!=null,"raisedBossExtrude");
            }
            Check(Owned() && Bodies()?.Length==1 && part.ConfigurationManager.ActiveConfiguration.Name=="Plate" &&
                part.Extension.get_CustomPropertyManager("Plate").Add3("SWP_Raised",
                (int)swCustomInfoType_e.swCustomInfoText,record,0)==0,"raisedRecord");
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            Check(Owned() && sm.ActiveSketch==null && Bodies()?.Length==1,"raisedOwner");
            Save(part,path);
            Check(!part.GetSaveFlag() && part.GetPathName()==path && ReferenceEquals(app.IActiveDoc2,part),"raisedSavedSource");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(path);
            VerifyRaisedBody(part,mode);
            Check(ReferenceEquals(app.IActiveDoc2,part),"raisedPreflight");
            facts[id+"Geometry"]="verified";
            facts[id+"Design"]=record.Split('|')[3];
        }

        // Read only, including when a drawing is active. First audit the saved
        // stock and both end profiles against independent benchmark measurements.
        void VerifyRaisedBody(IModelDoc2 part,string mode){
            string id=RaisedId(mode),record=RaisedRecord(id);
            string path=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures",facts["fixtureId"],"demo.SLDPRT");
            bool Clean()=>part is IPartDoc && !part.GetSaveFlag() && part.GetPathName()==path &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && LayeredHash(path)==facts["partHash"];
            Check(Clean(),"raisedSourceIdentity");
            var bodies=((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(bodies?.Length==1 && bodies[0] is IBody2,"raisedBody");
            var body=(IBody2)bodies[0];
            bool step=id=="raisedstep",boss=id=="raisedboss";
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            Check(!body.IsTemporaryBody() && Near(lo[0]*1000,-33) && Near(hi[0]*1000,33) &&
                Near(lo[1]*1000,-20) && Near(hi[1]*1000,20) && Near(lo[2]*1000,0) &&
                Near(hi[2]*1000,step || boss?28:30),"raisedExtents");
            var mass=body.GetMassProperties(1) as double[];
            double volume=boss?42240+1728*Math.PI:step?58080:45936;
            Check(mass!=null && mass.Length>=4 && Math.Abs(mass[3]*1e9-volume)<.0001,"raisedVolume");
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            if(boss){
                var walls=faces.Where(f=>((ISurface)f.GetSurface()).IsCylinder()).ToArray();
                Check(faces.Length==8 && walls.Length==1 && faces.Count(f=>((ISurface)f.GetSurface()).IsPlane())==7,
                    "raisedBossFaces");
                var wall=walls.Single();
                var axis=(double[])((ISurface)wall.GetSurface()).CylinderParams;
                var rings=((object[])wall.GetEdges()).Cast<IEdge>().ToArray();
                bool Ring(IEdge e,double z){
                    var curve=(ICurve)e.GetCurve();
                    if(!curve.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                    var c=(double[])curve.CircleParams;
                    return c.Length>=7 && Near(c[0]*1000,0) && Near(c[1]*1000,0) && Near(c[2]*1000,z) &&
                        Near(Math.Abs(c[5]),1) && Near(c[6]*1000,12);
                }
                Check(axis.Length>=7 && Near(axis[0]*1000,0) && Near(axis[1]*1000,0) && Near(Math.Abs(axis[5]),1) &&
                    Near(axis[6]*1000,12) && wall.GetLoopCount()==2 && Near(wall.GetArea()*1e6,288*Math.PI) &&
                    rings.Length==2 && rings.Count(e=>Ring(e,16))==1 && rings.Count(e=>Ring(e,28))==1,"raisedBossWall");
                var upper=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane() && Near(((double[])f.Normal)[2],1)).ToArray();
                Check(upper.Length==2 && upper.Count(f=>f.GetLoopCount()==1 && Near(f.GetArea()*1e6,144*Math.PI))==1 &&
                    upper.Count(f=>f.GetLoopCount()==2 && Near(f.GetArea()*1e6,2640-144*Math.PI))==1,"raisedBossLands");
            }else Check(faces.Length==(step?8:10) && faces.All(f=>f.GetLoopCount()==1 &&
                ((ISurface)f.GetSurface()).IsPlane()),"raisedPlanes");
            var caps=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane() && Near(Math.Abs(((double[])f.Normal)[0]),1)).ToArray();
            Check(caps.Length==2 && caps.All(f=>Near(f.GetArea()*1e6,boss?640:step?880:696)),"raisedEnds");
            var vertices=((object[])body.GetVertices()).Cast<IVertex>().Select(v=>(double[])v.GetPoint()).ToArray();
            Check(vertices.Length==(boss?8:step?12:16),"raisedCorners");
            // Absolute model coordinates, independent of the sketch transform and reader.
            foreach(double x in new[]{-33d,33d}){
                bool Has(double y,double z)=>vertices.Count(p=>Near(p[0]*1000,x) &&
                    Near(p[1]*1000,y) && Near(p[2]*1000,z))==1;
                Check(Has(-20,0) && Has(20,0) && Has(-20,16) && (boss?Has(20,16):step?
                    Has(0,16) && Has(0,28) && Has(20,28):
                    Has(-2,16) && Has(-2,30) && Has(2,30) && Has(2,16) && Has(20,16)),"raisedWitness");
            }
            var props=part.Extension.get_CustomPropertyManager("Plate");
            int status=props.Get6("SWP_Raised",false,out var raw,out var text,out var resolved,out var linked);
            Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                !linked && raw==record && text==record,"raisedProperty");
            var profile=RaisedReader.Read(body);
            Check(profile!=null && profile.Kind==record.Split('|')[3] && Near(profile.Length,66) &&
                Near(profile.Width,40) && Near(profile.Thickness,16) && Near(profile.CutX,33) &&
                Near(profile.X,boss?33:0) && Near(profile.Y,step || boss?20:18) &&
                Near(profile.Start,boss?8:step?20:18) && Near(profile.End,boss?32:step?40:22) &&
                Near(profile.Span,boss?24:step?20:4) && Near(profile.Rise,step || boss?12:14),"raisedProfile");
            profile.Bind("Plate",text);
            Check(Clean(),"raisedBound");
        }
    }
}
