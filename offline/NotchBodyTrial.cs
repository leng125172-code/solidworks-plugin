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
        // TC-SLOT-03. The sketch extends 2 mm beyond each stock edge.
        // The solid, not the closing segment of the sketch, defines the lip.
        void MakeNotch(IModelDoc2 part,string path){
            var fixture=Path.GetFileName(Path.GetDirectoryName(path));
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            var sm=part.SketchManager;
            Check(Owned() && Guid.TryParseExact(fixture,"N",out _) && Path.GetFileName(path)=="demo.SLDPRT" &&
                (Bodies()?.Length??0)==0 && sm.ActiveSketch==null,"notchBlank");
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            var front=(IFeature)part.FirstFeature();
            while(front!=null && front.GetTypeName2()!="RefPlane")front=(IFeature)front.GetNextFeature();
            Check(front!=null && front.Select2(false,0),"notchPlane");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.150,.160,0)!=null,"notchRect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.016,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null && Owned(),"notchStock");
            part.ClearSelection2(true);
            var stock=(IBody2)Bodies().Single();
            var top=((object[])stock.GetFaces()).Cast<IFace2>().Single(f=>
                ((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]>.999999);
            Check(((IEntity)top).Select4(false,null),"notchFace");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null,"notchSketch");
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            Pt Local(Pt p){
                var vertex=(IMathPoint)math.CreatePoint(new[]{p.X*.001,p.Y*.001,.016});
                var xyz=(double[])((IMathPoint)vertex.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(xyz[2])<1e-8,"notchSketchPlane");
                return new Pt(xyz[0],xyz[1]);
            }
            void Line(Pt a,Pt b){
                Check(sm.CreateLine(a.X,a.Y,0,b.X,b.Y,0)!=null,"notchLine");
            }
            void Cut(Pt center,Pt outward){
                var n=new Pt(-outward.Y,outward.X)*5;
                var a=Local(center+n);var b=Local(center-n);var tip=Local(center-outward*5);
                var far=center+outward*30;
                var c=Local(far-n);var d=Local(far+n);
                Check(sm.Create3PointArc(a.X,a.Y,0,b.X,b.Y,0,tip.X,tip.Y,0)!=null,"notchArc");
                Line(b,c);Line(c,d);Line(d,a);
            }
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                Cut(new Pt(122,130),new Pt(1,0));
                Cut(new Pt(28,125),new Pt(-1,0));
                Cut(new Pt(48,132),new Pt(0,1));
                Cut(new Pt(67,28),new Pt(0,-1));
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(Owned() && part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,
                0,.016,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false)!=null,"notchCut");
            part.ForceRebuild3(false);
            Check(Owned() && Bodies()?.Length==1 && part.ConfigurationManager.ActiveConfiguration.Name=="Plate","notchOwner");
            Save(part,path);
            Check(!part.GetSaveFlag() && part.GetPathName()==path && ReferenceEquals(app.IActiveDoc2,part),"notchSavedSource");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(path);
            Check(ReadNotchFixture((IBody2)Bodies().Single()).Sites.Length==4 &&
                !part.GetSaveFlag() && ReferenceEquals(app.IActiveDoc2,part) &&
                LayeredHash(path)==facts["partHash"],"notchPreflight");
            facts["notchGeometry"]="verified";
        }

        // Independent external COM readback. Match both actual plate rims to
        // every wall. The installed command separately measures the removed solids.
        static LayeredPlate ReadNotchFixture(IBody2 body){
            void Require(bool ok,string reason){
                if(!ok)throw new InvalidDataException("S27 notch fixture "+reason);
            }
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            double Length(Pt v)=>Math.Sqrt(v.Dot(v));
            Require(body!=null && !body.IsTemporaryBody(),"body");
            var min=LayeredReader.Bounds(body,-1);
            var max=LayeredReader.Bounds(body,1);
            var size=max.Zip(min,(b,a)=>(b-a)*1000).ToArray();
            Require(Near(size[0],150) && Near(size[1],160) && Near(size[2],16),"bounds");
            var mass=body.GetMassProperties(1) as double[];
            const double removed=10*28+12.5*Math.PI;
            const double area=150*160-4*removed;
            Require(mass!=null && mass.Length>=4 && Math.Abs(mass[3]*1e9-area*16)<.001,"volume");
            Pt XY(double[] v)=>new Pt((v[0]-min[0])*1000,(v[1]-min[1])*1000);
            double[] Pos(object vertex){
                var pos=(vertex as IVertex)?.GetPoint() as double[];
                Require(pos!=null && pos.Length==3 && pos.All(Pt.Finite),"vertex");
                return pos;
            }
            int Level(double[] p){
                double z=(p[2]-min[2])*1000;
                Require(Near(z,0) || Near(z,16),"level");
                return Near(z,0)?0:1;
            }
            var rims=new List<Edge>[2];
            var walls=new List<Edge>();
            foreach(IFace2 face in (object[])body.GetFaces()){
                var surface=(ISurface)face.GetSurface();
                bool plane=surface.IsPlane();
                var normal=plane?(double[])face.Normal:null;
                bool end=plane && Near(Math.Abs(normal[2]),1);
                var cylinder=plane?null:(surface.IsCylinder()?(double[])surface.CylinderParams:null);
                Require(plane || (cylinder!=null && cylinder.Length>=7 && WindowContour.AxialCylinder(cylinder) &&
                    Near(cylinder[6]*1000,5)),"surface");
                Require(face.GetLoopCount()==1,"loop");
                var levels=new[]{new List<Edge>(),new List<Edge>()};
                var vertical=new List<Pt>();
                foreach(IEdge e in (object[])face.GetEdges()){
                    var a=Pos(e.GetStartVertex());var b=Pos(e.GetEndVertex());
                    var curve=(ICurve)e.GetCurve();
                    int level=Level(a);
                    if(level!=Level(b)){
                        Require(!end && curve.IsLine() && Length(XY(b)-XY(a))<1e-6,"wall generator");
                        vertical.Add(XY(a));
                    }else if(curve.IsLine()){
                        Require(plane && Length(XY(b)-XY(a))>1e-6,"straight edge");
                        levels[level].Add(new Edge(XY(a),XY(b)));
                    }else{
                        Require((end || !plane) && curve.IsCircle(),"rim type");
                        var data=(double[])curve.CircleParams;
                        Require(data!=null && data.Length>=7 && Near(data[6]*1000,5) &&
                            (end || Length(XY(data)-XY(cylinder))<1e-6),"radius");
                        var trim=ArcSlotReader.Segment(e,a,b,data,min);
                        levels[level].Add(SlotFragments.JoinTrimmed(new[]{trim}));
                    }
                }
                double measured=face.GetArea()*1e6;
                if(end){
                    int side=normal[2]<0?0:1;
                    Require(rims[side]==null && levels[1-side].Count==0 && Math.Abs(measured-area)<1e-5,"end face");
                    rims[side]=levels[side];
                    continue;
                }
                Require(vertical.Count==2 && (!plane || Near(normal[2],0)),"wall");
                Edge Rim(List<Edge> pieces){
                    if(!plane)return SlotFragments.JoinTrimmed(pieces.ToArray());
                    Require(pieces.Count==1,"flat wall");
                    return pieces[0];
                }
                var wall=Rim(levels[0]);
                Require(wall.Same(Rim(levels[1])) && new Edge(wall.A,wall.B).Same(new Edge(vertical[0],vertical[1])),
                    "wall boundaries");
                double length=plane?Length(wall.B-wall.A):wall.Sweep*5;
                Require(Math.Abs(measured-length*16)<1e-5,"wall area");
                walls.Add(wall);
            }
            Require(rims.All(r=>r!=null),"missing end face");
            // Compare complete rim groups, allowing split seams at different
            // positions on the two faces. Consume every arc and stock segment.
            var cuts=new List<LayeredPlate.Void>();
            foreach(var rim in new[]{walls,rims[0],rims[1]}){
                Edge Take(Pt a,Pt b){
                    var line=new Edge(a,b);
                    Require(rim.Count(line.Same)==1,"rail or interrupted stock edge");
                    var actual=rim.Single(line.Same);
                    rim.Remove(actual);
                    return actual;
                }
                void Opening(Pt center,Pt mouth,Pt tip,Pt cornerA,Pt cornerB){
                    var fragments=rim.Where(e=>e.Sweep>0 && Length(e.Center-center)<1e-6).ToArray();
                    var arc=SlotFragments.Join(fragments);
                    foreach(var e in fragments)rim.Remove(e);
                    var n=mouth.X==center.X?new Pt(5,0):new Pt(0,5);
                    Require(new Edge(center-n,center+n,center,Math.PI,tip).Same(arc),"arc direction");
                    var first=Take(center-n,mouth-n);
                    var last=Take(center+n,mouth+n);
                    Take(cornerA,mouth-n);
                    Take(cornerB,mouth+n);
                    if(ReferenceEquals(rim,walls)){
                        // Close only the measured void, never sketch a lip on the drawing.
                        Pt Lip(Edge rail)=>Length(rail.A-center)>Length(rail.B-center)?rail.A:rail.B;
                        var boundary=new[]{arc,first,last,new Edge(Lip(first),Lip(last))};
                        var layer=new SlotProfile.Layer(0,size[2],boundary,size[0],size[1]);
                        Require(Near(layer.Width,10) && Near(layer.Length,33) && Near(layer.Area,removed),"notch size");
                        cuts.Add(new LayeredPlate.Void(layer.Area*size[2],new[]{layer}));
                    }
                }
                Opening(new Pt(122,130),new Pt(150,130),new Pt(117,130),new Pt(150,0),new Pt(150,160));
                Opening(new Pt(28,125),new Pt(0,125),new Pt(33,125),new Pt(0,0),new Pt(0,160));
                Opening(new Pt(48,132),new Pt(48,160),new Pt(48,127),new Pt(0,160),new Pt(150,160));
                Opening(new Pt(67,28),new Pt(67,0),new Pt(67,33),new Pt(0,0),new Pt(150,0));
                Require(rim.Count==0,"unmatched geometry");
            }
            return new LayeredPlate(size[0],size[1],size[2],mass[3]*1e9,cuts.ToArray());
        }
    }
}
