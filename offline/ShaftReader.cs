using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Read a solid, coaxial chain along model X. No groove use is inferred here.
    internal static class ShaftReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static bool Measure(double actual,double expected)=>expected>0 && Point.Finite(expected) &&
            Math.Abs(actual-expected)<=Math.Max(.00001,expected*1e-7);
        static bool Axial(double[] p,int i)=>p!=null && p.Length>=i+3 &&
            Near(Math.Abs(p[i]),1) && Near(p[i+1],0) && Near(p[i+2],0);

        internal static ShaftProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] raw) || raw.Length<7)return null;
            var walls=new List<(double Start,double End,double D)>();
            var planes=new List<(double X,double[] Diameters,double Normal,double Area)>();
            double? y=null,z=null;
            bool Coaxial(double[] p){
                if(!Axial(p,3) || p.Length<7 || !p.All(Point.Finite) || p[6]<=0)return false;
                if(!y.HasValue){y=p[1]*1000;z=p[2]*1000;}
                return Near(y.Value,p[1]*1000) && Near(z.Value,p[2]*1000);
            }
            foreach(IFace2 face in raw){
                var surface=(ISurface)face.GetSurface();
                bool cylinder=surface.IsCylinder();
                if(!cylinder && (!surface.IsPlane() || !Axial(face.Normal as double[],0)))return null;
                if(!(face.GetEdges() is object[] edges) || edges.Length<1 || edges.Length>2 ||
                    edges.Length!=face.GetLoopCount())return null;
                var rings=new List<(double X,double D)>();
                foreach(IEdge edge in edges){
                    if(edge.GetStartVertex()!=null || edge.GetEndVertex()!=null)return null;
                    var curve=(ICurve)edge.GetCurve();
                    if(!curve.IsCircle())return null;
                    var c=curve.CircleParams as double[];
                    if(!Coaxial(c))return null;
                    rings.Add((c[0]*1000,c[6]*2000));
                }
                double area=face.GetArea()*1e6;
                if(cylinder){
                    var p=surface.CylinderParams as double[];
                    if(rings.Count!=2 || !Coaxial(p) || rings.Any(r=>!Near(r.D,p[6]*2000)))return null;
                    double start=rings.Min(r=>r.X),end=rings.Max(r=>r.X);
                    if(!Measure(area,Math.PI*rings[0].D*(end-start)))return null;
                    walls.Add((start,end,rings[0].D));
                }else{
                    if(!rings.All(r=>Near(r.X,rings[0].X)))return null;
                    planes.Add((rings[0].X,rings.Select(r=>r.D).OrderBy(d=>d).ToArray(),
                        ((double[])face.Normal)[0],area));
                }
            }
            if(walls.Count<3 || planes.Count!=walls.Count+1)return null;
            walls.Sort((a,b)=>a.Start.CompareTo(b.Start));
            planes.Sort((a,b)=>a.X.CompareTo(b.X));
            // Outside the two end discs the diameter is zero. A shoulder faces
            // +X where stock narrows and -X where it widens.
            for(int i=0;i<planes.Count;i++){
                var plane=planes[i];
                double left=i==0?0:walls[i-1].D,right=i==walls.Count?0:walls[i].D;
                if((i>0 && !Near(plane.X,walls[i-1].End)) ||
                   (i<walls.Count && !Near(plane.X,walls[i].Start)) ||
                   Near(left,right) || !Near(plane.Normal,Math.Sign(left-right)) ||
                   !Measure(plane.Area,Math.PI/4*Math.Abs(left*left-right*right)))return null;
                double inner=Math.Min(left,right),outer=Math.Max(left,right);
                if(plane.Diameters.Length!=(inner==0?1:2) || !Near(plane.Diameters.Last(),outer) ||
                   (inner>0 && !Near(plane.Diameters[0],inner)))return null;
            }
            var mass=body.GetMassProperties(1) as double[];
            if(mass==null || mass.Length<4 ||
                !Measure(mass[3]*1e9,walls.Sum(w=>Math.PI/4*w.D*w.D*(w.End-w.Start))))return null;
            double origin=walls[0].Start;
            var bands=walls.Select(w=>new ShaftProfile.Band(w.Start-origin,w.End-origin,w.D)).ToArray();
            return new ShaftProfile(walls.Last().End-origin,mass[3]*1e9,bands);
        }
    }
}
