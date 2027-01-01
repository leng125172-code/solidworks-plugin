using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool FinishMode(string mode)=>FinishId(mode)!=null;
        static string FinishId(string mode){
            switch(mode){
                case "engeqbevelpart":case "engeqbeveldrawing":return "eqbevel";
                case "engdifbevelpart":case "engdifbeveldrawing":return "difbevel";
                case "engouterroundpart":case "engouterrounddrawing":return "outerround";
                case "enginnerroundpart":case "enginnerrounddrawing":return "innerround";
                case "engangleypart":case "engangleydrawing":return "angley";
                case "enganglezpart":case "enganglezdrawing":return "anglez";
                default:return RaisedId(mode);
            }
        }

        // The same P02 extrusion is used for both X10 reference choices.
        static string FinishRecord(string id){
            const string prefix="V1|Plate|R3|";
            switch(id){
                case "eqbevel":return prefix+"LEGS|+Z|66,40,16,3,3,0,0";
                case "difbevel":return prefix+"LEGS|+Z|66,40,16,6,3,0,0";
                case "angley":return prefix+"ANGLE_Y|+Z|66,40,16,6,26.565051177,0,0";
                case "anglez":return prefix+"ANGLE_Z|+Z|66,40,16,3,63.434948823,0,0";
                case "outerround":return prefix+"OUTER|+Z|66,40,16,6,6,0,0";
                case "innerround":return prefix+"INNER|+Z|66,40,16,5,5,20,12";
                default:throw new InvalidDataException("finishMode");
            }
        }

        void MakeFinish(IModelDoc2 part,string path,string mode){
            string id=FinishId(mode),record=FinishRecord(id);
            string folder=Path.GetDirectoryName(path),fixture=Path.GetFileName(folder);
            string root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures");
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path) && !Directory.Exists(path);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(Owned() && Guid.TryParseExact(fixture,"N",out _) && path==Path.Combine(root,fixture,"demo.SLDPRT") &&
                (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0 && (Bodies()?.Length??0)==0 &&
                part.SketchManager.ActiveSketch==null,"finishBlank");
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            int planes=0;
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null){
                if(plane.GetTypeName2()=="RefPlane" && ++planes==3)break;
                plane=(IFeature)plane.GetNextFeature();
            }
            Check(plane!=null && Owned() && plane.Select2(false,0),"finishRightPlane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null,"finishSketch");
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            // YZ millimetres, translated to the benchmark's Y=-20..20 datum.
            Pt Local(double y,double z){
                var vertex=(IMathPoint)math.CreatePoint(new[]{0d,(y-20)*.001,z*.001});
                var xyz=(double[])((IMathPoint)vertex.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(xyz[2])<1e-8,"finishPlane");
                return new Pt(xyz[0],xyz[1]);
            }
            bool inner=id=="innerround",outer=id=="outerround";
            var points=inner?
                new[]{Local(0,0),Local(40,0),Local(40,28),Local(20,28),Local(20,21),Local(15,16),Local(0,16)}:
                new[]{Local(0,0),Local(40,0),Local(40,16),Local(id=="eqbevel"?3:6,16),Local(0,outer?10:13)};
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                for(int i=0;i<points.Length;i++){
                    var a=points[i];var b=points[(i+1)%points.Length];
                    if((inner && i==4) || (outer && i==3)){
                        double d=(inner?5:6)/Math.Sqrt(2);
                        var m=inner?Local(15+d,21-d):Local(6-d,10+d);
                        Check(sm.Create3PointArc(a.X,a.Y,0,b.X,b.Y,0,m.X,m.Y,0)!=null,"finishArc");
                    }else Check(sm.CreateLine(a.X,a.Y,0,b.X,b.Y,0)!=null,"finishLine");
                }
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(Owned() && part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.066,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"finishExtrude");
            Check(Owned() && Bodies()?.Length==1 && part.ConfigurationManager.ActiveConfiguration.Name=="Plate" &&
                part.Extension.get_CustomPropertyManager("Plate").Add3("SWP_EdgeFinish",
                (int)swCustomInfoType_e.swCustomInfoText,record,0)==0,"finishRecord");
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            Check(Owned() && sm.ActiveSketch==null && Bodies()?.Length==1,"finishOwner");
            Save(part,path);
            Check(!part.GetSaveFlag() && part.GetPathName()==path && ReferenceEquals(app.IActiveDoc2,part),"finishSavedSource");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(path);
            VerifyFinishBody(part,mode);
            Check(ReferenceEquals(app.IActiveDoc2,part),"finishPreflight");
            facts[id+"Geometry"]="verified";
            facts[id+"Design"]=record.Split('|')[3];
        }

        // Read only, including when a drawing is active. First audit the saved
        // stock and both end profiles against independent benchmark measurements.
        void VerifyFinishBody(IModelDoc2 part,string mode){
            string id=FinishId(mode),record=FinishRecord(id);
            string path=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures",facts["fixtureId"],"demo.SLDPRT");
            bool Clean()=>part is IPartDoc && !part.GetSaveFlag() && part.GetPathName()==path &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && LayeredHash(path)==facts["partHash"];
            Check(Clean(),"finishSourceIdentity");
            var bodies=((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(bodies?.Length==1 && bodies[0] is IBody2,"finishBody");
            var body=(IBody2)bodies[0];
            bool inner=id=="innerround",outer=id=="outerround",equal=id=="eqbevel";
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            Check(!body.IsTemporaryBody() && Near((hi[0]-lo[0])*1000,66) && Near(lo[1]*1000,-20) &&
                Near(hi[1]*1000,20) && Near(lo[2]*1000,0) && Near(hi[2]*1000,inner?28:16),"finishExtents");
            double volume=inner?58434.093030394215:outer?41730.10603623233:equal?41943:41646;
            var mass=body.GetMassProperties(1) as double[];
            Check(mass!=null && mass.Length>=4 && Math.Abs(mass[3]*1e9-volume)<.0001,"finishVolume");
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            var caps=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane() && Near(Math.Abs(((double[])f.Normal)[0]),1)).ToArray();
            Check(faces.Length==(inner?9:7) && caps.Length==2 && caps.All(f=>f.GetLoopCount()==1 &&
                Near(f.GetArea()*1e6,volume/66)),"finishEnds");
            var vertices=((object[])body.GetVertices()).Cast<IVertex>().Select(v=>(double[])v.GetPoint()).ToArray();
            foreach(double x in new[]{lo[0],hi[0]}){
                bool Has(double y,double z)=>vertices.Count(p=>Near((p[0]-x)*1000,0) &&
                    Near(p[1]*1000,y) && Near(p[2]*1000,z))==1;
                Check(inner?Has(0,28) && Has(0,21) && Has(-5,16):Has(equal?-17:-14,16) && Has(-20,outer?10:13),
                    "finishWitness");
            }
            var props=part.Extension.get_CustomPropertyManager("Plate");
            int status=props.Get6("SWP_EdgeFinish",false,out var raw,out var text,out var resolved,out var linked);
            Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                !linked && raw==record && text==record,"finishProperty");
            // Cross-check all cap edges, arc midpoints, side rails and design reference.
            var profile=EdgeFinishReader.Read(body,reason=>facts["finishProfileIssue"]=reason);
            Check(profile!=null && profile.Kind==(inner?"INNER":outer?"OUTER":"CHAMFER") &&
                Near(profile.Thickness,16) && Near(profile.Run,inner?5:equal?3:6) &&
                Near(profile.Rise,inner?5:outer?6:3) && Near(profile.Shoulder,inner?20:0) &&
                Near(profile.Lift,inner?12:0),"finishProfile");
            profile.Bind("Plate",text);
            Check(profile.Mode==record.Split('|')[3] && Clean(),"finishBound");
        }
    }
}
