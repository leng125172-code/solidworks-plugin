using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Read one annular face recess on a Z-axis washer. Design intent is
    // checked separately. Keep the world origin out of the wall dimensions.
    internal static class SealReader {
        const double Tol=1e-6;
        static bool Near(double a,double b)=>Math.Abs(a-b)<=Tol;
        static bool Measure(double actual,double expected)=>expected>0 && Point.Finite(expected) &&
            Math.Abs(actual-expected)<=Math.Max(.00001,expected*1e-7);
        static bool Axial(double[] p,int i)=>p!=null && p.Length>=i+3 &&
            Near(p[i],0) && Near(p[i+1],0) && Near(Math.Abs(p[i+2]),1);
        static double Annulus(double inner,double outer)=>Math.PI/4*(outer-inner)*(outer+inner);

        internal static SealProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] faces) || faces.Length!=8)return null;
            var walls=new List<(double D,double Low,double High)>();
            var planes=new List<(double Z,double Inner,double Outer,double Normal)>();
            double? x=null,y=null;
            bool Coaxial(double[] p){
                if(!Axial(p,3) || p.Length<7 || !p.All(Point.Finite) || p[6]<=0)return false;
                if(!x.HasValue){x=p[0]*1000;y=p[1]*1000;}
                return Near(x.Value,p[0]*1000) && Near(y.Value,p[1]*1000);
            }
            foreach(IFace2 face in faces){
                if(face.GetLoopCount()!=2 || !(face.GetEdges() is object[] edges) || edges.Length!=2)return null;
                var rings=new List<(double Z,double D)>();
                foreach(IEdge edge in edges){
                    if(edge.GetStartVertex()!=null || edge.GetEndVertex()!=null)return null;
                    var curve=(ICurve)edge.GetCurve();
                    if(!curve.IsCircle())return null;
                    var c=curve.CircleParams as double[];
                    if(!Coaxial(c))return null;
                    rings.Add((c[2]*1000,c[6]*2000));
                }
                var surface=(ISurface)face.GetSurface();
                double area=face.GetArea()*1e6;
                if(surface.IsCylinder()){
                    var p=surface.CylinderParams as double[];
                    if(!Coaxial(p) || rings.Any(r=>!Near(r.D,p[6]*2000)))return null;
                    double low=rings.Min(r=>r.Z),high=rings.Max(r=>r.Z);
                    if(high-low<=Tol || !Measure(area,Math.PI*rings[0].D*(high-low)))return null;
                    walls.Add((rings[0].D,low,high));
                }else{
                    if(!surface.IsPlane() || !Near(rings[0].Z,rings[1].Z))return null;
                    var n=face.Normal as double[];
                    double inner=rings.Min(r=>r.D),outer=rings.Max(r=>r.D);
                    if(!Axial(n,0) || !Measure(area,Annulus(inner,outer)))return null;
                    planes.Add((rings[0].Z,inner,outer,n[2]));
                }
            }
            if(walls.Count!=4 || planes.Count!=4)return null;
            walls.Sort((left,right)=>left.D.CompareTo(right.D));
            var bore=walls[0];var a=walls[1];var b=walls[2];var rim=walls[3];
            if(a.D-bore.D<=Tol || b.D-a.D<=Tol || rim.D-b.D<=Tol ||
                !Near(bore.Low,rim.Low) || !Near(bore.High,rim.High) ||
                !Near(a.Low,b.Low) || !Near(a.High,b.High) ||
                a.Low<rim.Low-Tol || a.High>rim.High+Tol)return null;
            bool front=Near(a.High,rim.High);
            if(front==Near(a.Low,rim.Low))return null;
            double sign=front?1:-1,entry=front?rim.High:rim.Low;
            // The two entry lands and the floor face the same direction.
            // The opposite end must span the full annulus without a second cut.
            bool Plane(double z,double inner,double outer,double normal)=>planes.Count(p=>
                Near(p.Z,z) && Near(p.Inner,inner) && Near(p.Outer,outer) && Near(p.Normal,normal))==1;
            if(!Plane(entry,bore.D,a.D,sign) || !Plane(entry,b.D,rim.D,sign) ||
                !Plane(front?a.Low:a.High,a.D,b.D,sign) ||
                !Plane(front?rim.Low:rim.High,bore.D,rim.D,-sign))return null;

            double thickness=rim.High-rim.Low;
            double volume=Annulus(bore.D,rim.D)*thickness-Annulus(a.D,b.D)*(a.High-a.Low);
            var mass=body.GetMassProperties(1) as double[];
            if(mass==null || mass.Length<4 || !Measure(mass[3]*1e9,volume))return null;
            double Z(double z)=>Near(z,rim.Low)?0:Near(z,rim.High)?thickness:z-rim.Low;
            return new SealProfile(thickness,mass[3]*1e9,
                walls.Select(w=>new SealProfile.Wall(w.D,Z(w.Low),Z(w.High))).ToArray());
        }
    }
}
