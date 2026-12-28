using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Rebuild the atlas plate as native features on the trial's new part.
        // All dimensions below are model mm, including sketches on the rear.
        void BuildLayered(IModelDoc2 part){
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName());
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(Owned() && (Bodies()?.Length??0)==0 && part.SketchManager.ActiveSketch==null,"layeredBlank");
            IBody2 Body(){
                var bodies=Bodies();
                Check(bodies!=null && bodies.Length==1 && bodies[0] is IBody2,"layeredOneBody");
                return (IBody2)bodies[0];
            }
            var front=(IFeature)part.FirstFeature();
            while(front!=null && front.GetTypeName2()!="RefPlane")front=(IFeature)front.GetNextFeature();
            Check(front!=null && front.Select2(false,0),"layeredFrontPlane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.150,.160,0)!=null,"layeredStockSketch");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.016,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"layeredStock");
            var math=(IMathUtility)app.GetMathUtility();
            void Cut(string id,int axis,int sign,double depth,
                Action<Action<Pt,Pt>,Action<Pt,Pt,Pt>> draw){
                Check(Owned() && sm.ActiveSketch==null,"layeredOwner"+id);
                part.ClearSelection2(true);
                double plane=sign>0?.016:0;
                // Identify the original outside plane, never a previously cut
                // floor with the same normal. Cut the dividing dovetail last.
                var faces=((object[])Body().GetFaces()).Cast<IFace2>().Where(f=>{
                    if(!((ISurface)f.GetSurface()).IsPlane() || ((double[])f.Normal)[axis]*sign<.999999)return false;
                    var edge=(IEdge)((object[])f.GetEdges())[0];
                    var v=(IVertex)edge.GetStartVertex();
                    return v!=null && Math.Abs(((double[])v.GetPoint())[axis]-plane)<1e-8;
                }).ToArray();
                Check(faces.Length==1 && ((IEntity)faces[0]).Select4(false,null),"layeredFace"+id);
                sm.InsertSketch(true);
                Check(sm.ActiveSketch!=null,"layeredSketch"+id);
                var transform=sm.ActiveSketch.ModelToSketchTransform;
                Pt Local(Pt p){
                    var model=axis==2?new[]{p.X*.001,p.Y*.001,plane}:new[]{plane,p.X*.001,p.Y*.001};
                    var point=(IMathPoint)math.CreatePoint(model);
                    var xy=(double[])((IMathPoint)point.MultiplyTransform(transform)).ArrayData;
                    Check(Math.Abs(xy[2])<1e-8,"layeredPlane"+id);
                    return new Pt(xy[0],xy[1]);
                }
                void Line(Pt a,Pt b){
                    var u=Local(a);var v=Local(b);
                    Check(sm.CreateLine(u.X,u.Y,0,v.X,v.Y,0)!=null,"layeredLine"+id);
                }
                void Arc(Pt a,Pt b,Pt mid){
                    var u=Local(a);var v=Local(b);var m=Local(mid);
                    Check(sm.Create3PointArc(u.X,u.Y,0,v.X,v.Y,0,m.X,m.Y,0)!=null,"layeredArc"+id);
                }
                var old=sm.AddToDB;
                try{sm.AddToDB=true;draw(Line,Arc);}
                finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                int end=depth==0?(int)swEndConditions_e.swEndCondThroughAll:0;
                var feature=part.FeatureManager.FeatureCut3(true,false,false,end,0,depth==0?.160:depth*.001,0,
                    false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false);
                Check(feature!=null,"layeredCut"+id);
                part.ForceRebuild3(false);
            }
            void Slot(Action<Pt,Pt> line,Action<Pt,Pt,Pt> arc,double x,double y,double length,double width,double angle=0){
                var u=new Pt(Math.Cos(angle*Math.PI/180),Math.Sin(angle*Math.PI/180));
                var n=new Pt(-u.Y,u.X)*(width/2);
                var left=new Pt(x,y)-u*((length-width)/2);
                var right=new Pt(x,y)+u*((length-width)/2);
                line(left+n,right+n);
                arc(right+n,right-n,right+u*(width/2));
                line(right-n,left-n);
                arc(left-n,left+n,left-u*(width/2));
            }

            Cut("Through",2,1,0,(line,arc)=>{
                Slot(line,arc,25,140,34,10);      // B01
                // B03: close the cutter outside the stock. No arc at the right exit.
                line(new Pt(122,145),new Pt(152,145));
                line(new Pt(152,145),new Pt(152,135));
                line(new Pt(152,135),new Pt(122,135));
                arc(new Pt(122,135),new Pt(122,145),new Pt(117,140));
                Slot(line,arc,25,100,30,8,90);   // B04
                // B08: 36 x 22, four tangent R4 corners.
                double r=4/Math.Sqrt(2);
                foreach(int i in new[]{-1,1}){
                    line(new Pt(61,60+i*11),new Pt(89,60+i*11));
                    line(new Pt(75+i*18,53),new Pt(75+i*18,67));
                    foreach(int j in new[]{-1,1}){
                        var c=new Pt(75+i*14,60+j*7);
                        arc(c+new Pt(i*4,0),c+new Pt(0,j*4),c+new Pt(i*r,j*r));
                    }
                }
                Slot(line,arc,125,60,32,8);      // B09 lower passage
            });
            Cut("B02",2,1,6,(line,arc)=>Slot(line,arc,75,140,34,10));
            Cut("B05",2,1,7,(line,arc)=>Slot(line,arc,75,100,34,10,30));
            Cut("B06",2,-1,5,(line,arc)=>Slot(line,arc,125,100,34,10));
            Cut("B07Front",2,1,5,(line,arc)=>Slot(line,arc,25,60,34,10));
            Cut("B07Rear",2,-1,6,(line,arc)=>Slot(line,arc,25,60,34,10));
            Cut("B09",2,1,4,(line,arc)=>Slot(line,arc,125,60,38,16));
            Cut("B10",0,-1,0,(line,arc)=>{
                // Extend both flanks 1 mm past Z=16 to avoid a coincident top edge.
                double run=1/Math.Sqrt(3);
                var pts=new[]{new Pt(14+run,17),new Pt(26-run,17),new Pt(26+8*run,8),new Pt(14-8*run,8)};
                for(int i=0;i<4;i++)line(pts[i],pts[(i+1)%4]);
            });
            part.ClearSelection2(true);
            Check(Owned(),"layeredReadback");
            var plate=LayeredReader.Read(app,Body());
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            Check(plate!=null && Near(plate.Width,150) && Near(plate.Height,160) && Near(plate.Thickness,16) &&
                plate.Sites.Length==10 && plate.NeedsBack,"layeredBounds");
            void Site(int number,Kind kind,double x,double y,int count,double web){
                var s=plate.Sites[number-1];
                Check(s.Type==kind && s.Layers.Length==count && s.Layers.All(l=>Near(l.Center.X,x) && Near(l.Center.Y,y))
                    && Near(kind==Kind.Dovetail?s.Layers[0].Low:s.Web,web),"layeredSite"+number);
            }
            void Band(int number,int index,double lo,double hi,double length,double width,double radius,int arcs,double angle=0){
                var l=plate.Sites[number-1].Layers[index];
                Check(Near(l.Low,lo) && Near(l.High,hi) && Near(l.Length,length) && Near(l.Width,width) &&
                    Near(l.Radius,radius) && l.Arcs==arcs && l.Open==(number==3) &&
                    (Near(l.Degrees,angle) || Near(Math.Abs(l.Degrees-angle),180)),"layeredBand"+number+"_"+index);
            }
            Site(1,Kind.Through,25,140,1,0);Band(1,0,0,16,34,10,5,2);
            Site(2,Kind.FrontBlind,75,140,1,10);Band(2,0,10,16,34,10,5,2);
            Site(3,Kind.Through,122,140,1,0);Band(3,0,0,16,33,10,5,1);
            Site(4,Kind.Through,25,100,1,0);Band(4,0,0,16,30,8,4,2,90);
            Site(5,Kind.FrontBlind,75,100,1,9);Band(5,0,9,16,34,10,5,2,30);
            Site(6,Kind.RearBlind,125,100,1,11);Band(6,0,0,5,34,10,5,2);
            Site(7,Kind.Opposed,25,60,2,5);Band(7,0,0,6,34,10,5,2);Band(7,1,11,16,34,10,5,2);
            Site(8,Kind.Through,75,60,1,0);Band(8,0,0,16,36,22,4,4);
            Site(9,Kind.Stepped,125,60,2,0);Band(9,0,0,12,32,8,4,2);Band(9,1,12,16,38,16,8,2);
            Site(10,Kind.Dovetail,75,20,3,8);
            for(int i=0;i<3;i++){
                double z=8+4*i;
                Band(10,i,z,z,150,12+2*(16-z)/Math.Sqrt(3),0,0);
            }
            Check(Near(plate.Sites[9].FlankAngle,60),"layeredDovetailAngle");
            facts["layeredModel"]="B01-B10";
        }
    }
}
