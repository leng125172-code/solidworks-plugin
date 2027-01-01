using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool R3Mode(string mode)=>mode=="engr3frontpart" || mode=="engr3frontdrawing" ||
            mode=="engr3rearpart" || mode=="engr3reardrawing";
        static bool R3Rear(string mode)=>mode=="engr3rearpart" || mode=="engr3reardrawing";
        static string R3Id(string mode)=>R3Rear(mode)?"r3rear":"r3front";

        // TC-SLOT-03. Each run starts with its own part and cuts only one side.
        void MakeR3(IModelDoc2 part,string path,bool rear){
            var fixture=Path.GetFileName(Path.GetDirectoryName(path));
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            Check(Owned() && Guid.TryParseExact(fixture,"N",out _) && Path.GetFileName(path)=="demo.SLDPRT" &&
                (Bodies()?.Length??0)==0 && part.SketchManager.ActiveSketch==null,"r3Blank");
            var sm=part.SketchManager;
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            var front=(IFeature)part.FirstFeature();
            while(front!=null && front.GetTypeName2()!="RefPlane")front=(IFeature)front.GetNextFeature();
            Check(front!=null && front.Select2(false,0),"r3Plane");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.090,.070,0)!=null,"r3Rect");
            sm.InsertSketch(true);
            Check(Owned() && part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.016,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null && Owned() && Bodies()?.Length==1,"r3Stock");
            part.ClearSelection2(true);
            var stock=(IBody2)Bodies().Single();
            int sign=rear?-1:1;
            var face=((object[])stock.GetFaces()).Cast<IFace2>().Single(f=>
                ((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]*sign>.999999);
            Check(((IEntity)face).Select4(false,null),"r3Face");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null,"r3Sketch");
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            // Datum is the stock minimum on both sides. Only sketch coordinates
            // change when the selected supporting face points towards -Z.
            Pt Local(Pt p){
                var vertex=(IMathPoint)math.CreatePoint(new[]{p.X*.001,p.Y*.001,rear?0:.016});
                var xyz=(double[])((IMathPoint)vertex.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(xyz[2])<1e-8,"r3SketchPlane");
                return new Pt(xyz[0],xyz[1]);
            }
            void Line(Pt start,Pt end){
                var a=Local(start);var b=Local(end);
                Check(sm.CreateLine(a.X,a.Y,0,b.X,b.Y,0)!=null,"r3Line");
            }
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                foreach(int i in new[]{-1,1}){
                    Line(new Pt(20,37+i*11),new Pt(50,37+i*11));
                    Line(new Pt(35+i*18,29),new Pt(35+i*18,45));
                    foreach(int j in new[]{-1,1}){
                        var c=new Pt(35+i*15,37+j*8);
                        var a=Local(c+new Pt(i*3,0));var b=Local(c+new Pt(0,j*3));
                        var m=Local(c+new Pt(i,j)*(3/Math.Sqrt(2)));
                        Check(sm.Create3PointArc(a.X,a.Y,0,b.X,b.Y,0,m.X,m.Y,0)!=null,"r3Arc");
                    }
                }
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(Owned() && part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondBlind,
                0,.006,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false)!=null,"r3Cut");
            part.ForceRebuild3(false);
            part.ClearSelection2(true);
            Check(Owned() && sm.ActiveSketch==null && Bodies()?.Length==1 &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate","r3Owner");
            Save(part,path);
            Check(!part.GetSaveFlag() && part.GetPathName()==path && ReferenceEquals(app.IActiveDoc2,part),"r3SavedSource");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(path);
            var plate=ReadR3Fixture((IBody2)Bodies().Single(),rear);
            Check(plate.Sites.Length==1 && plate.NeedsBack==rear && !part.GetSaveFlag() &&
                ReferenceEquals(app.IActiveDoc2,part) && LayeredHash(path)==facts["partHash"],"r3Preflight");
            var id=rear?"r3rear":"r3front";
            facts[id+"Geometry"]="verified";
            facts[id+"Side"]=plate.NeedsBack?"Rear":"Front";
        }

        // External COM readback on the saved body. Derive the entrance from the
        // inner loop and the cut depth from the only intermediate plane. The
        // requested side is an assertion, never a source of layer coordinates.
        static LayeredPlate ReadR3Fixture(IBody2 body,bool rear){
            void Require(bool ok,string reason){
                if(!ok)throw new InvalidDataException("R3 fixture "+reason);
            }
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            double Length(Pt v)=>Math.Sqrt(v.Dot(v));
            Require(body!=null && !body.IsTemporaryBody(),"body");
            var min=LayeredReader.Bounds(body,-1);
            var max=LayeredReader.Bounds(body,1);
            var size=max.Zip(min,(b,a)=>(b-a)*1000).ToArray();
            double width=size[0],height=size[1],thickness=size[2];
            Require(Near(width,90) && Near(height,70) && Near(thickness,16),"bounds");
            var mass=body.GetMassProperties(1) as double[];
            Require(mass!=null && mass.Length>=4 && mass[3]>0 && Pt.Finite(mass[3]),"volume");
            double volume=mass[3]*1e9;
            double[] Pos(object vertex){
                var p=(vertex as IVertex)?.GetPoint() as double[];
                Require(p!=null && p.Length==3 && p.All(Pt.Finite),"vertex");
                return p;
            }
            Pt XY(double[] p)=>new Pt((p[0]-min[0])*1000,(p[1]-min[1])*1000);
            double Z(double[] p)=>(p[2]-min[2])*1000;
            Edge ReadEdge(IEdge e,double z){
                var a=Pos(e.GetStartVertex());var b=Pos(e.GetEndVertex());
                Require(Near(Z(a),z) && Near(Z(b),z) && Length(XY(b)-XY(a))>1e-6,"rim elevation");
                var curve=(ICurve)e.GetCurve();
                if(curve.IsLine())return new Edge(XY(a),XY(b));
                Require(curve.IsCircle(),"rim type");
                var trim=ArcSlotReader.Segment(e,a,b,(double[])curve.CircleParams,min);
                return SlotFragments.JoinTrimmed(new[]{trim});
            }
            var corners=new[]{new Pt(0,0),new Pt(width,0),new Pt(width,height),new Pt(0,height)};
            var stock=Enumerable.Range(0,4).Select(i=>new Edge(corners[i],corners[(i+1)%4])).ToArray();
            void Perimeter(Edge[] rim){
                Require(rim.Length==4 && stock.All(line=>rim.Count(line.Same)==1),"stock perimeter");
            }
            Edge[] Loop(ILoop2 loop,double z)=>((object[])loop.GetEdges()).Cast<IEdge>()
                .Select(e=>ReadEdge(e,z)).ToArray();
            Edge[] entrance=null,floor=null;
            double mouthZ=double.NaN,floorZ=double.NaN,mouthArea=0,floorArea=0,floorNormal=0;
            var ends=new HashSet<int>();
            var walls=new List<IFace2>();
            foreach(IFace2 face in (object[])body.GetFaces()){
                var surface=(ISurface)face.GetSurface();
                var normal=surface.IsPlane()?(double[])face.Normal:null;
                if(normal==null || !Near(Math.Abs(normal[2]),1)){
                    walls.Add(face);
                    continue;
                }
                Require(Near(normal[0],0) && Near(normal[1],0),"tilted end");
                var loops=((object[])face.GetLoops()).Cast<ILoop2>().ToArray();
                Require(loops.Count(l=>l.IsOuter())==1,"outer loop");
                var outer=loops.Single(l=>l.IsOuter());
                double z=Z(Pos(((IEdge)((object[])outer.GetEdges())[0]).GetStartVertex()));
                double area=face.GetArea()*1e6;
                if(Near(z,0) || Near(z,thickness)){
                    int side=Near(z,0)?-1:1;
                    Require(ends.Add(side) && Near(normal[2],side),"stock end");
                    z=side<0?0:thickness;
                    Perimeter(Loop(outer,z));
                    if(loops.Length==1){
                        Require(Near(area,width*height),"uncut face");
                    }else{
                        Require(loops.Length==2 && entrance==null,"single entrance");
                        entrance=WindowCorners.JoinWalls(Loop(loops.Single(l=>!l.IsOuter()),z));
                        mouthZ=z;mouthArea=width*height-area;
                    }
                }else{
                    Require(z>0 && z<thickness && loops.Length==1 && floor==null,"single floor");
                    floor=WindowCorners.JoinWalls(Loop(outer,z));
                    floorZ=z;floorArea=area;floorNormal=normal[2];
                }
            }
            Require(ends.Count==2 && WindowContour.MatchingRims(entrance,floor) &&
                Near(floorNormal,Math.Sign(mouthZ-floorZ)),"mouth and floor");
            double low=Math.Min(mouthZ,floorZ),high=Math.Max(mouthZ,floorZ);
            var outside=new List<Edge>();var inside=new List<Edge>();
            foreach(var wall in walls){
                var surface=(ISurface)wall.GetSurface();
                bool plane=surface.IsPlane();
                var cylinder=surface.IsCylinder()?(double[])surface.CylinderParams:null;
                Require(wall.GetLoopCount()==1 && (plane?Near(((double[])wall.Normal)[2],0):
                    cylinder!=null && cylinder.Length>=7 && WindowContour.AxialCylinder(cylinder)),"wall surface");
                var edges=((object[])wall.GetEdges()).Cast<IEdge>().ToArray();
                double Start(IEdge e)=>Z(Pos(e.GetStartVertex()));
                double End(IEdge e)=>Z(Pos(e.GetEndVertex()));
                var vertical=edges.Where(e=>!Near(Start(e),End(e))).ToArray();
                Require(vertical.Length==2,"wall generators");
                double lo=Math.Min(Start(vertical[0]),End(vertical[0]));
                double hi=Math.Max(Start(vertical[0]),End(vertical[0]));
                bool full=Near(lo,0) && Near(hi,thickness);
                Require(full?plane:Near(lo,low) && Near(hi,high),"wall extent");
                foreach(var e in vertical){
                    Require(((ICurve)e.GetCurve()).IsLine() && Near(Math.Min(Start(e),End(e)),lo) &&
                        Near(Math.Max(Start(e),End(e)),hi) && Length(XY(Pos(e.GetStartVertex()))-
                        XY(Pos(e.GetEndVertex())))<1e-6,"vertical line");
                }
                var endsOfWall=edges.Where(e=>Near(Start(e),End(e))).ToArray();
                Require(endsOfWall.All(e=>Near(Start(e),lo) || Near(Start(e),hi)),"wall levels");
                Edge Rim(double z){
                    var rim=endsOfWall.Where(e=>Near(Start(e),z)).Select(e=>ReadEdge(e,z)).ToArray();
                    if(plane){
                        Require(rim.Length==1 && rim[0].Sweep==0,"straight wall");
                        return rim[0];
                    }
                    Require(rim.All(e=>e.Sweep>0 && Length(e.Center-XY(cylinder))<1e-6 &&
                        Near(Length(e.A-e.Center),cylinder[6]*1000)),"cylinder trim");
                    return SlotFragments.JoinTrimmed(rim);
                }
                var edge=Rim(lo);
                Require(edge.Same(Rim(hi)) && new Edge(edge.A,edge.B).Same(new Edge(
                    XY(Pos(vertical[0].GetStartVertex())),XY(Pos(vertical[1].GetStartVertex())))),"wall boundaries");
                double length=plane?Length(edge.B-edge.A):edge.Sweep*Length(edge.A-edge.Center);
                Require(Math.Abs(wall.GetArea()*1e6-length*(hi-lo))<1e-5,"wall area");
                (full?outside:inside).Add(edge);
            }
            Perimeter(outside.ToArray());
            var boundary=WindowCorners.JoinWalls(inside.ToArray());
            Require(WindowContour.MatchingRims(boundary,entrance) && WindowContour.MatchingRims(boundary,floor),"wall contours");
            var layer=new SlotProfile.Layer(low,high,boundary,width,height);
            Require(Near(layer.Area,mouthArea) && Near(layer.Area,floorArea),"pocket area");
            var cut=new LayeredPlate.Void(floorArea*(high-low),new[]{layer});
            var plate=new LayeredPlate(width,height,thickness,volume,new[]{cut});
            var site=plate.Sites.Single();
            Require(site.Type==(rear?SlotProfile.Kind.RearBlind:SlotProfile.Kind.FrontBlind) &&
                Near(site.Depth,6) && Near(site.Web,10) && Near(layer.Window.Left,17) && Near(layer.Window.Bottom,26) &&
                Near(layer.Length,36) && Near(layer.Width,22) && layer.Window.Radii.All(r=>Near(r,3)),"fixture dimensions");
            return plate;
        }
    }
}
