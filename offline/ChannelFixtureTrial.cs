using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Build the two independent atlas specimens in the new test part only.
        // Sketch coordinates use metres; channel readback is in model mm.
        void BuildChannel(IModelDoc2 part,bool cross,Action saveFixture=null){
            Check(part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()),"channelNewPart");
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check((Bodies()?.Length??0)==0,"channelBlank");
            IBody2 Body(){
                var bodies=Bodies();
                Check(bodies!=null && bodies.Length==1 && bodies[0] is IBody2,"channelSingleBody");
                return (IBody2)bodies[0];
            }
            var front=(IFeature)part.FirstFeature();
            while(front!=null && front.GetTypeName2()!="RefPlane")front=(IFeature)front.GetNextFeature();
            Check(front!=null && front.Select2(false,0),"channelFrontPlane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,-.020,0,.066,.020,0)!=null,"channelBlankSketch");
            sm.InsertSketch(true);
            var boss=part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.016,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false);
            Check(boss!=null,"channelExtrusion");

            void Drill(int axis,double[] origin,double radius){
                part.ClearSelection2(true);
                var faces=((object[])Body().GetFaces()).Cast<IFace2>().Where(face=>
                    ((ISurface)face.GetSurface()).IsPlane() && ((double[])face.Normal)[axis]>.999999).ToArray();
                Check(faces.Length==1 && ((IEntity)faces[0]).Select4(false,null),"channelEndFace"+axis);
                sm.InsertSketch(true);
                Check(sm.ActiveSketch!=null,"channelSketch"+axis);
                var math=(IMathUtility)app.GetMathUtility();
                var center=(IMathPoint)math.CreatePoint(origin);
                var local=(double[])((IMathPoint)center.MultiplyTransform(sm.ActiveSketch.ModelToSketchTransform)).ArrayData;
                var old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    Check(Math.Abs(local[2])<1e-8 && sm.CreateCircleByRadius(local[0],local[1],0,radius)!=null,
                        "channelCircle"+axis);
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                var cut=part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,0,
                    .070,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false);
                Check(cut!=null,"channelThroughCut"+axis);
                part.ForceRebuild3(false);
            }
            Drill(0,new[]{.066,0,.008},.002);
            if(cross)Drill(1,new[]{.033,.020,.008},.003);
            part.ClearSelection2(true);
            // Installed trials need a clean archival source even if recognition
            // rejects the specimen. Reacquire the body after the first save.
            saveFixture?.Invoke();
            var body=Body();
            Check(true,"channelBodyRead");
            var p=ChannelReader.Read(part,body);
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            bool At(ChannelProfile.XYZ point,double x,double y,double z)=>
                Near(point.X,x) && Near(point.Y,y) && Near(point.Z,z);
            Check(p!=null && At(p.Min,0,-20,0) && At(p.Max,66,20,16) &&
                p.Channels.Length==(cross?2:1) && p.Intersection.HasValue==cross,"channelBounds");
            var xBore=p.Channels[0];
            Check(xBore.Axis==0 && Near(xBore.Diameter,4) && Near(xBore.Length,66) &&
                At(xBore.Low.Center,0,0,8) && At(xBore.High.Center,66,0,8),"channelX");
            if(cross){
                var yBore=p.Channels[1];
                Check(yBore.Axis==1 && Near(yBore.Diameter,6) && Near(yBore.Length,40) &&
                    At(yBore.Low.Center,33,-20,8) && At(yBore.High.Center,33,20,8) &&
                    At(p.Intersection.Value,33,0,8),"channelY");
            }
            Check(p.U==0 && p.V==(cross?1:2) && p.SectionNormal==(cross?2:1) &&
                Near(p.SectionOffset,cross?8:20) && p.Regions.Length==(cross?4:2),"channelSection");
            // Bounds of remaining material in the atlas section, from the sheet datum.
            var expected=cross?new[]{new[]{0,0,30,18},new[]{0,22,30,40},new[]{36,0,66,18},new[]{36,22,66,40}}:
                new[]{new[]{0,0,66,6},new[]{0,10,66,16}};
            Check(expected.All(e=>p.Regions.Count(r=>Near(r.U0,e[0]) && Near(r.V0,e[1]) &&
                Near(r.U1,e[2]) && Near(r.V1,e[3]))==1),"channelSectionRegions");
            facts["channelModel"]=cross?"P06":"P05";
        }
    }
}
