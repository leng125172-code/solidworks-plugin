using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Independent readback of the single-slot fixture. The installed
        // in-process command still proves the stock difference. Do not call
        // IModeler.CreateBodyFromBox3 over the controller's COM boundary.
        static LayeredPlate ReadArcFixture(IBody2 body){
            void Require(bool ok){
                if(!ok)throw new InvalidDataException("S26 arc fixture boundary");
            }
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            var min=LayeredReader.Bounds(body,-1);
            var max=LayeredReader.Bounds(body,1);
            var size=max.Zip(min,(a,b)=>(a-b)*1000).ToArray();
            var mass=body.GetMassProperties(1) as double[];
            Require(mass!=null && mass.Length>=4 && mass[3]>0 && !body.IsTemporaryBody());
            double volume=mass[3]*1e9;
            var openings=new ArcSlotRoute();
            var areas=new double[2];
            var planes=new HashSet<int>();
            var walls=new List<ArcSlotProfile.Wall>();
            double[] Pos(object v){
                var p=(v as IVertex)?.GetPoint() as double[];
                Require(p!=null && p.Length==3 && p.All(Point.Finite));
                return p;
            }
            double Height(double[] p)=>(p[2]-min[2])*1000;
            foreach(IFace2 face in (object[])body.GetFaces()){
                var surface=(ISurface)face.GetSurface();
                var edges=((object[])face.GetEdges()).Cast<IEdge>().ToArray();
                double area=face.GetArea()*1e6;
                if(surface.IsPlane()){
                    var n=(double[])face.Normal;
                    int axis=Array.FindIndex(n,x=>Near(Math.Abs(x),1));
                    Require(axis>=0 && axis<3 && planes.Add(2*axis+(n[axis]>0?1:0)));
                    var bound=n[axis]>0?max[axis]:min[axis];
                    Require(edges.All(e=>Near((Pos(e.GetStartVertex())[axis]-bound)*1000,0) &&
                        Near((Pos(e.GetEndVertex())[axis]-bound)*1000,0)));
                    if(axis<2){
                        Require(face.GetLoopCount()==1 && edges.Length==4 && Near(area,size[1-axis]*size[2]) &&
                            edges.All(e=>((ICurve)e.GetCurve()).IsLine()));
                        continue;
                    }
                    var loops=((object[])face.GetLoops()).Cast<ILoop2>().ToArray();
                    Require(loops.Length==2 && loops.Count(l=>l.IsOuter())==1);
                    var mouth=((object[])loops.Single(l=>!l.IsOuter()).GetEdges()).Cast<IEdge>()
                        .Select(e=>(ICurve)e.GetCurve()).ToArray();
                    Require(mouth.Length>=4 && mouth.All(c=>c.IsCircle()) && edges.Length==mouth.Length+4);
                    bool back=n[2]<0;
                    ArcSlotReader.Observe(openings,back,mouth,min);
                    areas[back?0:1]=size[0]*size[1]-area;
                    continue;
                }
                Require(surface.IsCylinder() && face.GetLoopCount()==1);
                var cylinder=(double[])surface.CylinderParams;
                Require(WindowContour.AxialCylinder(cylinder));
                var lower=new List<Edge>();var upper=new List<Edge>();
                int vertical=0;
                foreach(var e in edges){
                    var curve=(ICurve)e.GetCurve();
                    var p=Pos(e.GetStartVertex());var q=Pos(e.GetEndVertex());
                    if(curve.IsLine()){
                        Require(Near((p[0]-q[0])*1000,0) && Near((p[1]-q[1])*1000,0) &&
                            Near(Math.Min(Height(p),Height(q)),0) && Near(Math.Max(Height(p),Height(q)),size[2]));
                        vertical++;
                        continue;
                    }
                    Require(curve.IsCircle() && (Near(Height(p),0) || Near(Height(p),size[2])));
                    var circle=(double[])curve.CircleParams;
                    Require(new[]{0,1,6}.All(i=>Near((circle[i]-cylinder[i])*1000,0)));
                    (Near(Height(p),0)?lower:upper).Add(ArcSlotReader.Segment(e,p,q,circle,min));
                }
                Require(vertical==2);
                walls.Add(new ArcSlotProfile.Wall(lower.ToArray(),upper.ToArray(),area));
            }
            Require(planes.Count==6 && openings.HasMouth);
            var arc=new ArcSlotProfile(size[2],0,size[2],areas[0],areas[1],
                size[0]*size[1]*size[2]-volume,walls.ToArray());
            return LayeredPlate.FromArc(size[0],size[1],size[2],volume,openings.Match(new[]{arc}).Single());
        }
    }
}
