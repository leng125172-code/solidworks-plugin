using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void MakeH07(IModelDoc2 part,string partPath)=>MakeSingleBore(part,partPath,7);

        // Isolate one bore on H13 stock at its original model coordinates.
        // No drawing or annotations are seeded.
        void MakeSingleBore(IModelDoc2 part,string partPath,int index){
            if(index!=7 && index!=8 && index!=12)throw new ArgumentOutOfRangeException(nameof(index));
            var number=index.ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
            string id="H"+number,key="h"+number;
            double x=index==7?75:105,y=index==12?15:45;
            var folder=Path.GetDirectoryName(partPath);
            var fixture=Path.GetFileName(folder);
            bool BlankPath()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(partPath);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            IBody2 Body()=>Bodies().Cast<IBody2>().Single();
            Check(BlankPath() && Guid.TryParseExact(fixture,"N",out _) &&
                (Bodies()?.Length??0)==0 && part.SketchManager.ActiveSketch==null,key+"Blank");
            var source=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","H13.properties");
            var fields=File.ReadAllLines(source).Select(line=>line.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
            Check(fields["SWP_Holes"]=="7|Plate|R1|12" &&
                HoleSchedule.Read(k=>fields[k],"Plate",12)[index-1].Site.Id==id,key+"Source");
            var config=part.ConfigurationManager.ActiveConfiguration;
            config.Name="Plate";
            Check(config.Name=="Plate",key+"Config");
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null && plane.GetTypeName2()!="RefPlane")plane=(IFeature)plane.GetNextFeature();
            Check(plane!=null && plane.Select2(false,0),key+"Plane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.120,.090,0)!=null,key+"Rect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.020,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,key+"Stock");

            var math=(IMathUtility)app.GetMathUtility();
            void Cut(double diameter,double depth,bool through=false,double start=0,double draft=0){
                Check(BlankPath() && sm.ActiveSketch==null,key+"Owner");
                part.ClearSelection2(true);
                // The shoulder and drill tip start on existing ledges. All
                // other depths are measured directly from the front face.
                double z=(20-start)*.001;
                var face=((object[])Body().GetFaces()).Cast<IFace2>().Single(f=>{
                    var surface=(ISurface)f.GetSurface();
                    return surface.IsPlane() && ((double[])f.Normal)[2]>.999 &&
                        Math.Abs(((double[])surface.PlaneParams)[5]-z)<1e-8;
                });
                Check(((IEntity)face).Select4(false,null),key+"Face"+diameter);
                sm.InsertSketch(true);
                Check(sm.ActiveSketch!=null,key+"Sketch"+diameter);
                var point=(IMathPoint)math.CreatePoint(new[]{x*.001,y*.001,z});
                var p=(double[])((IMathPoint)point.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                var old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,diameter*.0005)!=null,
                        key+"Circle"+diameter);
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                int end=through?(int)swEndConditions_e.swEndCondThroughAll:0;
                Check(part.FeatureManager.FeatureCut3(true,false,false,end,0,depth*.001,0,draft>0,false,false,false,
                    draft,0,false,false,false,false,false,true,true,false,false,false,0,0,false)!=null,key+"Cut"+diameter);
                part.ForceRebuild3(false);
            }
            if(index==7){
                Cut(6,20,true);
                Cut(10,10);
                Cut(15,4);
            }else if(index==8){
                // A 1:10 diameter taper removes 1 mm of radius over 20 mm.
                Cut(10,21,draft:Math.Atan(.05));
            }else{
                Cut(8,14);
                double halfTip=59*Math.PI/180;
                Cut(8,4/Math.Tan(halfTip),start:14,draft:halfTip);
                Cut(14,4);
                Cut(14,3,start:4,draft:Math.PI/4);
            }
            part.ClearSelection2(true);
            var body=Body();
            var axis=BoreReader.ReadProfiles(body).Single();
            var profile=axis.Profile;
            Check(axis.X==x && axis.Y==y && profile.Thickness==20 && !profile.Rear &&
                profile.Through==(index!=12),key+"Site");
            var walls=profile.Walls.Select(w=>(w.Start,w.End,w.A,w.B));
            if(index==7){
                Check(profile.Type==HoleProfile.Shape.Stepped && walls.SequenceEqual(
                    new[]{(0d,4d,15d,15d),(4d,10d,10d,10d),(10d,20d,6d,6d)}),key+"Walls");
            }else if(index==8){
                Check(profile.Type==HoleProfile.Shape.Taper && profile.Taper==.1 &&
                    walls.SequenceEqual(new[]{(0d,20d,10d,8d)}),key+"Walls");
            }else{
                Check(profile.Type==HoleProfile.Shape.ConicalShoulder && walls.SequenceEqual(
                    new[]{(0d,4d,14d,14d),(4d,7d,14d,8d),(7d,14d,8d,8d)}) &&
                    Math.Abs(profile.ShoulderAngle-90)<.001 && Math.Abs(profile.TipAngle-118)<.001 &&
                    Math.Abs(profile.Remaining-3.596558)<.000001,key+"Walls");
            }
            facts["axis"+x+"_"+y]=profile.Type+" "+String.Join("/",profile.Walls.Select(w=>w.A+">"+w.B+"@"+w.End));
            var bore=BoreGeometry.ForCallout(axis,true);
            var rim=((object[])body.GetEdges()).Cast<IEdge>().Single(e=>BoreNotes.IsOpening(e,bore,20));
            Check(((IPartDoc)part).SetEntityName(rim,id),key+"Name");
            var props=part.Extension.get_CustomPropertyManager("Plate");
            int text=(int)swCustomInfoType_e.swCustomInfoText;
            Check(props.Add3("SWP_Holes",text,"7|Plate|R1|1",0)==0 &&
                props.Add3("SWP_Hole_1",text,fields["SWP_Hole_"+index],0)==0,key+"Design");
            Check(BlankPath(),key+"BeforeSave");
            Save(part,partPath);
            var saved=BoreReader.ReadProfiles(Body()).Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
            var stamp=ModelHoleSchedule.Bind(part,"Plate",saved,null,out var linked);
            Check(stamp!=null && linked.Length==1 && linked[0].Site.Id==id &&
                linked[0].Purpose==HoleDesign.Use.Plain && linked[0].Basis=="D"+number &&
                ReferenceEquals(app.IActiveDoc2,part) && !part.GetSaveFlag() && part.GetPathName()==partPath,key+"Schedule");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(partPath);
            facts[key+"Bound"]=linked[0].Site.Id;
        }
    }
}
