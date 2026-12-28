using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Straight X shaft with one closed, centred, +Z stadium cut.
    // All comparisons below use mm, mm² and mm³, except unit vectors.
    internal static class KeywayReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static bool Area(IFace2 f,double expected)=>expected>0 && Point.Finite(expected) &&
            Math.Abs(f.GetArea()*1e6-expected)<=Math.Max(.00001,expected*1e-6);
        static bool Axis(double[] v,int start,int k)=>v!=null && v.Length>=start+3 &&
            Enumerable.Range(0,3).All(i=>Near(Math.Abs(v[start+i]),i==k?1:0));
        static double[] Vertex(object vertex)=>vertex is IVertex v?v.GetPoint() as double[]:null;
        static bool Valid(double[] p)=>p!=null && p.Length>=3 && p.All(Point.Finite);
        static IEdge[] Edges(IFace2 face)=>(face.GetEdges() as object[])?.Cast<IEdge>().ToArray()??Array.Empty<IEdge>();

        internal static KeywayProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] raw) || raw.Length!=8)return null;
            var caps=new List<(double X,double Sign)>();
            var sides=new List<IFace2>();
            var rounds=new List<(double X,double Y,double R,IFace2 Wall)>();
            double[] shaft=null;
            IFace2 floor=null;
            foreach(IFace2 f in raw){
                var surface=(ISurface)f.GetSurface();
                if(surface.IsCylinder()){
                    var c=surface.CylinderParams as double[];
                    if(!Valid(c) || c.Length<7 || c[6]<=0)return null;
                    if(Axis(c,3,0) && shaft==null)shaft=c;
                    else if(Axis(c,3,2) && f.GetLoopCount()==1)rounds.Add((c[0]*1000,c[1]*1000,c[6]*1000,f));
                    else return null;
                }else if(surface.IsPlane() && f.GetLoopCount()==1){
                    var n=f.Normal as double[];
                    if(Axis(n,0,2) && n[2]>0 && floor==null)floor=f;
                    else if(Axis(n,0,1))sides.Add(f);
                    else if(!Axis(n,0,0))return null;
                }else return null;
            }
            if(shaft==null || floor==null || rounds.Count!=2 || sides.Count!=2)return null;
            double cy=shaft[1]*1000,cz=shaft[2]*1000,r=shaft[6]*1000;
            foreach(IFace2 face in raw){
                if(!Axis(face.Normal as double[],0,0))continue;
                var rim=Edges(face);
                if(rim.Length==0 || !Area(face,Math.PI*r*r))return null;
                double? at=null;
                foreach(var edge in rim){
                    var curve=(ICurve)edge.GetCurve();
                    if(!curve.IsCircle())return null;
                    var c=curve.CircleParams as double[];
                    if(!Valid(c) || c.Length<7 || !Axis(c,3,0) || !Near(c[6]*1000,r) ||
                        !Near(c[1]*1000,cy) || !Near(c[2]*1000,cz))return null;
                    if(!at.HasValue)at=c[0]*1000;
                    if(!Near(c[0]*1000,at.Value))return null;
                }
                caps.Add((at.Value,((double[])face.Normal)[0]));
            }
            caps.Sort((a,b)=>a.X.CompareTo(b.X));
            rounds.Sort((a,b)=>a.X.CompareTo(b.X));
            double left=rounds[0].X,right=rounds[1].X,half=rounds[0].R,pitch=right-left;
            if(caps.Count!=2 || caps[0].Sign>=0 || caps[1].Sign<=0 || pitch<=1e-6 ||
                left-half<=caps[0].X+1e-6 || right+half>=caps[1].X-1e-6 ||
                half>=r || rounds.Any(a=>!Near(a.R,half) || !Near(a.Y,cy)) ||
                !Area(floor,2*half*pitch+Math.PI*half*half))return null;

            // Imported models often split one end arc at the cylinder seam.
            var rimEdges=Edges(floor);
            var arcs=new[]{new List<Edge>(),new List<Edge>()};
            var lines=new List<Edge>();
            double? bottom=null;
            Point XY(double[] v)=>new Point(v[0]*1000,v[1]*1000);
            foreach(var edge in rimEdges){
                var a=Vertex(edge.GetStartVertex());var b=Vertex(edge.GetEndVertex());
                if(!Valid(a) || !Valid(b))return null;
                if(!bottom.HasValue)bottom=a[2]*1000;
                if(!Near(a[2]*1000,bottom.Value) || !Near(b[2]*1000,bottom.Value))return null;
                var curve=(ICurve)edge.GetCurve();
                if(curve.IsLine()){lines.Add(new Edge(XY(a),XY(b)));continue;}
                if(!curve.IsCircle())return null;
                var c=curve.CircleParams as double[];
                if(!Valid(c) || c.Length<7 || !Axis(c,3,2) || !Near(c[1]*1000,cy) ||
                    !Near(c[2]*1000,bottom.Value) || !Near(c[6]*1000,half))return null;
                var trim=edge.GetCurveParams3();
                var mid=curve.Evaluate2((trim.UMinValue+trim.UMaxValue)/2,0) as double[];
                if(!Valid(mid) || !Near(mid[2]*1000,bottom.Value))return null;
                arcs[Near(c[0]*1000,left)?0:1].Add(new Edge(XY(a),XY(b),XY(c),0,XY(mid)));
            }
            if(lines.Count!=2 || !bottom.HasValue)return null;
            double z=bottom.Value,lip=cz+Math.Sqrt(r*r-half*half);
            if(z<=cz || lip-z<=1e-6)return null;
            for(int i=0;i<2;i++){
                double x=rounds[i].X,sign=i==0?-1:1,y=cy+sign*half;
                var arc=new Edge(new Point(x,cy-half),new Point(x,cy+half),new Point(x,cy),Math.PI,new Point(x+sign*half,cy));
                try{if(!SlotFragments.Join(arcs[i].ToArray()).Same(arc))return null;}
                catch(InvalidDataException){return null;}
                var line=new Edge(new Point(left,y),new Point(right,y));
                if(lines.Count(e=>e.Same(line))!=1)return null;
                var walls=sides.Where(s=>Near(((double[])s.Normal)[1],-sign)).ToArray();
                if(walls.Length!=1 || !Area(walls[0],pitch*(lip-z)))return null;
                var boundary=Edges(walls[0]);
                if(boundary.Length!=4)return null;
                var actual=new List<Edge>();
                foreach(var edge in boundary){
                    var a=Vertex(edge.GetStartVertex());var b=Vertex(edge.GetEndVertex());
                    if(!Valid(a) || !Valid(b) || !Near(a[1]*1000,y) || !Near(b[1]*1000,y) ||
                        !((ICurve)edge.GetCurve()).IsLine())return null;
                    actual.Add(new Edge(new Point(a[0]*1000,a[2]*1000),new Point(b[0]*1000,b[2]*1000)));
                }
                var pts=new[]{new Point(left,z),new Point(right,z),new Point(right,lip),new Point(left,lip)};
                for(int j=0;j<4;j++)
                    if(actual.Count(e=>e.Same(new Edge(pts[j],pts[(j+1)%4])))!=1)return null;
            }
            // The semicylindrical ends terminate on the curved shaft, not the lip plane.
            double area=0;
            const int steps=256;
            for(int j=0;j<steps;j++){
                double y=half*Math.Cos(Math.PI*(j+.5)/steps);
                area+=(Math.Sqrt(r*r-y*y)-(z-cz))*Math.PI*half/steps;
            }
            if(rounds.Any(a=>!Area(a.Wall,area)))return null;
            var mass=body.GetMassProperties(1) as double[];
            if(mass==null || mass.Length<4 || !Point.Finite(mass[3]) || mass[3]<=0)return null;
            return new KeywayProfile(caps[1].X-caps[0].X,r*2,left-caps[0].X,right-caps[0].X,
                2*half,cz+r-z,mass[3]*1e9);
        }
    }
}
