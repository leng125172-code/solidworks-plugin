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
                case "engraisedribpart":case "engraisedribdrawing":return "raisedrib";
                default:return null;
            }
        }

        static string RaisedRecord(string id){
            switch(id){
                case "raisedstep":return "V1|Plate|R3|STEP|+Z|66,40,16,0,20,20,12";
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
            var points=id=="raisedstep"?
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
            bool step=id=="raisedstep";
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            Check(!body.IsTemporaryBody() && Near(lo[0]*1000,-33) && Near(hi[0]*1000,33) &&
                Near(lo[1]*1000,-20) && Near(hi[1]*1000,20) && Near(lo[2]*1000,0) &&
                Near(hi[2]*1000,step?28:30),"raisedExtents");
            var mass=body.GetMassProperties(1) as double[];
            Check(mass!=null && mass.Length>=4 && Math.Abs(mass[3]*1e9-(step?58080:45936))<.0001,"raisedVolume");
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            Check(faces.Length==(step?8:10) && faces.All(f=>f.GetLoopCount()==1 &&
                ((ISurface)f.GetSurface()).IsPlane()),"raisedPlanes");
            var caps=faces.Where(f=>Near(Math.Abs(((double[])f.Normal)[0]),1)).ToArray();
            Check(caps.Length==2 && caps.All(f=>Near(f.GetArea()*1e6,step?880:696)),"raisedEnds");
            var vertices=((object[])body.GetVertices()).Cast<IVertex>().Select(v=>(double[])v.GetPoint()).ToArray();
            Check(vertices.Length==(step?12:16),"raisedCorners");
            // Absolute model coordinates, independent of the sketch transform and reader.
            foreach(double x in new[]{-33d,33d}){
                bool Has(double y,double z)=>vertices.Count(p=>Near(p[0]*1000,x) &&
                    Near(p[1]*1000,y) && Near(p[2]*1000,z))==1;
                Check(Has(-20,0) && Has(20,0) && Has(-20,16) && (step?
                    Has(0,16) && Has(0,28) && Has(20,28):
                    Has(-2,16) && Has(-2,30) && Has(2,30) && Has(2,16) && Has(20,16)),"raisedWitness");
            }
            var props=part.Extension.get_CustomPropertyManager("Plate");
            int status=props.Get6("SWP_Raised",false,out var raw,out var text,out var resolved,out var linked);
            Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                !linked && raw==record && text==record,"raisedProperty");
            var profile=RaisedReader.Read(body);
            Check(profile!=null && profile.Kind==(step?"STEP":"RIB") && Near(profile.Length,66) &&
                Near(profile.Width,40) && Near(profile.Thickness,16) && Near(profile.CutX,33) &&
                Near(profile.Start,step?20:18) && Near(profile.End,step?40:22) &&
                Near(profile.Span,step?20:4) && Near(profile.Rise,step?12:14),"raisedProfile");
            profile.Bind("Plate",text);
            Check(Clean(),"raisedBound");
        }
    }
}
