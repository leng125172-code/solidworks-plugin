using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Extrusions along X. End profiles are measured in stock-local YZ.
    internal static class EdgeFinishReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static bool Same(Point a,Point b)=>Near(a.X,b.X) && Near(a.Y,b.Y);
        static bool Axial(double[] v,int i)=>v!=null && v.Length>=i+3 &&
            Near(Math.Abs(v[i]),1) && Near(v[i+1],0) && Near(v[i+2],0);
        static double Norm(Point d)=>Math.Sqrt(d.Dot(d));
        internal static Edge Fillet(IEdge edge,Point a,Point b,double[] c,double[] lo){
            if(c==null || c.Length<7 || !c.Take(7).All(Point.Finite) || !Axial(c,3))
                throw new InvalidDataException("J60 圆角轴线不符。");
            var center=new Point((c[1]-lo[1])*1000,(c[2]-lo[2])*1000);
            return EdgeFinishProfile.Fillet(a,b,center,c[6]*1000,q=>{
                double x=c[0],y=lo[1]+q.X*.001,z=lo[2]+q.Y*.001;
                var hit=edge.GetClosestPointOn(x,y,z) as double[];
                if(hit==null || hit.Length<3)return double.NaN;
                double dx=hit[0]-x,dy=hit[1]-y,dz=hit[2]-z;
                return Math.Sqrt(dx*dx+dy*dy+dz*dz)*1000;
            });
        }
        internal static EdgeFinishProfile Read(IBody2 body,Action<string> diagnostic=null){
            // Only the self-built fixture probe records these bounded numeric witnesses.
            EdgeFinishProfile Reject(string reason,params double[] values){
                if(diagnostic!=null)diagnostic(reason+string.Concat(values.Select(
                    v=>":"+v.ToString("G15",System.Globalization.CultureInfo.InvariantCulture))));
                return null;
            }
            if(body==null || !(body.GetFaces() is object[] faces) || (faces.Length!=7 && faces.Length!=9))return Reject("body");
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            double X(double[] v)=>(v[0]-lo[0])*1000;
            Point YZ(double[] v)=>new Point((v[1]-lo[1])*1000,(v[2]-lo[2])*1000);
            double length=X(hi),width=YZ(hi).X,height=YZ(hi).Y;
            int End(double x)=>Near(x,0)?0:Near(x,length)?1:-1;
            var caps=new Edge[2][];
            var areas=new double[2];
            var walls=new List<Edge>();
            foreach(IFace2 face in faces){
                if(face.GetLoopCount()!=1 || !(face.GetEdges() is object[] raw) ||
                    (raw.Length!=4 && raw.Length!=faces.Length-2))return Reject("loops");
                var surface=(ISurface)face.GetSurface();
                var sections=new[]{new List<Edge>(),new List<Edge>()};
                var rails=new List<Point>();
                foreach(IEdge e in raw){
                    if(!(e.GetStartVertex() is IVertex a) || !(e.GetEndVertex() is IVertex b))return Reject("vertex");
                    var v=(double[])a.GetPoint();var w=(double[])b.GetPoint();
                    int i=End(X(v)),j=End(X(w));
                    if(i<0 || j<0)return Reject("axialEnd");
                    var curve=(ICurve)e.GetCurve();
                    var u=YZ(v);var t=YZ(w);
                    if(i!=j){
                        if(!curve.IsLine() || !Same(u,t))return Reject("rail");
                        rails.Add(u);
                    }else if(curve.IsLine())sections[i].Add(new Edge(u,t));
                    else if(curve.IsCircle()){
                        var c=curve.CircleParams as double[];
                        if(!Axial(c,3) || c.Length<7 || End(X(c))!=i || !(c[6]>0))return Reject("circleAxis");
                        if(!Near(Norm(u-t),Math.Sqrt(2)*c[6]*1000))return Reject("chord");
                        try{sections[i].Add(Fillet(e,u,t,c,lo));}
                        catch(InvalidDataException){return Reject("boundedArc");}
                    }else return Reject("curve");
                }
                double area=face.GetArea()*1e6;
                if(raw.Length!=4){
                    if(!surface.IsPlane() || !Axial(face.Normal as double[],0))return Reject("capNormal");
                    int side=((double[])face.Normal)[0]<0?0:1;
                    if(caps[side]!=null || sections[side].Count!=raw.Length)return Reject("capEdges");
                    caps[side]=sections[side].ToArray();
                    areas[side]=area;
                    continue;
                }
                if(rails.Count!=2 || sections.Any(s=>s.Count!=1))return Reject("wallTopology");
                var edge=sections[0][0];
                if(!edge.Same(sections[1][0]) || rails.Count(p=>Same(p,edge.A))!=1 ||
                    rails.Count(p=>Same(p,edge.B))!=1)return Reject("wallPair",edge.Mid.X,edge.Mid.Y,
                        sections[1][0].Mid.X,sections[1][0].Mid.Y);
                double path;
                if(edge.Sweep==0){
                    var delta=edge.B-edge.A;
                    path=Norm(delta);
                    if(!surface.IsPlane() || !(face.Normal is double[] n) || !Near(n[0],0) ||
                        !Near(Math.Abs(n[1])*path,Math.Abs(delta.Y)) ||
                        !Near(Math.Abs(n[2])*path,Math.Abs(delta.X)) || !Near(n[1]*delta.X+n[2]*delta.Y,0))return Reject("wallNormal");
                }else{
                    if(!surface.IsCylinder())return Reject("cylinder");
                    var c=surface.CylinderParams as double[];
                    if(!Axial(c,3) || c.Length<7 || !Same(YZ(c),edge.Center) ||
                        !Near(c[6]*1000,Norm(edge.A-edge.Center)))return Reject("cylinderAxis");
                    path=c[6]*1000*edge.Sweep;
                }
                if(!(path>1e-6) || !(Math.Abs(area-length*path)<=Math.Max(.00001,length*path*1e-7)))return Reject("wallArea",area,length*path,edge.Sweep);
                walls.Add(edge);
            }
            if(caps.Any(c=>c==null) || walls.Count!=faces.Length-2)return Reject("caps");
            var slopes=walls.Where(e=>!Near(e.A.X,e.B.X) && !Near(e.A.Y,e.B.Y)).ToArray();
            if(slopes.Length!=1)return Reject("slopes");
            var feature=slopes[0];
            bool inside=faces.Length==9;
            if(inside && feature.Sweep==0)return Reject("innerLine");
            string kind=inside?"INNER":feature.Sweep==0?"CHAMFER":"OUTER";
            double run=Math.Abs(feature.B.X-feature.A.X),rise=Math.Abs(feature.B.Y-feature.A.Y);
            double shoulder=inside?Math.Max(feature.A.X,feature.B.X):0;
            double thickness=inside?Math.Min(feature.A.Y,feature.B.Y):height;
            if(!(body.GetMassProperties(1) is double[] mass) || mass.Length<4)return Reject("volume");
            int cap=-1;
            try{
                var profile=new EdgeFinishProfile(kind,length,width,thickness,run,rise,shoulder,height-thickness,mass[3]*1e9);
                for(cap=0;cap<2;cap++)profile.Match(areas[cap],caps[cap]);
                if(profile.Edges.Length!=walls.Count || profile.Edges.Any(e=>walls.Count(e.Same)!=1))return Reject("wallMatch");
                return profile;
            }catch(InvalidDataException){
                if(cap<0)return Reject("volumeProfile",length,width,thickness,run,rise,shoulder,height,mass[3]*1e9);
                var arc=caps[cap].FirstOrDefault(e=>e.Sweep!=0);
                return Reject("capMatch",cap,areas[cap],arc.Center.X,arc.Center.Y,arc.Mid.X,arc.Mid.Y);
            }
        }
    }
}
