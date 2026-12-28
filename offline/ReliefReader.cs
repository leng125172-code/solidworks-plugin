using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // One blind +Z pocket with four 270-degree corner reliefs. A rounded
    // rectangle has the same face count, so face count alone is not a match.
    internal static class ReliefReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static bool Area(IFace2 f,double a)=>a>0 && Math.Abs(f.GetArea()*1e6-a)<=Math.Max(1e-5,a*1e-7);
        static bool Axis(double[] n,int at,int axis)=>n!=null && n.Length>=at+3 &&
            Enumerable.Range(0,3).All(i=>Near(Math.Abs(n[at+i]),axis==i?1:0));
        static bool Same(Point a,Point b)=>Near(a.X,b.X) && Near(a.Y,b.Y);
        static IEdge[] Edges(IFace2 f)=>(f.GetEdges() as object[])?.Cast<IEdge>().ToArray()??Array.Empty<IEdge>();
        static double[] V(object vertex)=>vertex is IVertex v?v.GetPoint() as double[]:null;
        internal static ReliefProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] faces) || faces.Length!=15)return null;
            var cylinders=new List<(IFace2 Face,Point Center,double Radius)>();
            var planes=new List<(IFace2 Face,int Axis,double Position,double Sign)>();
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            double Local(double[] v,int k)=>(v[k]-lo[k])*1000;
            Point XY(double[] v)=>new Point(Local(v,0),Local(v,1));
            double length=Local(hi,0),width=Local(hi,1),top=Local(hi,2);
            foreach(IFace2 face in faces){
                var s=(ISurface)face.GetSurface();
                if(s.IsCylinder()){
                    var c=s.CylinderParams as double[];
                    if(face.GetLoopCount()!=1 || !Axis(c,3,2) || c.Length<7 || !(c[6]>0))return null;
                    cylinders.Add((face,XY(c),c[6]*1000));
                }else if(s.IsPlane()){
                    var n=face.Normal as double[];
                    int axis=Array.FindIndex(new[]{0,1,2},k=>Axis(n,0,k));
                    var v=V(Edges(face).FirstOrDefault()?.GetStartVertex());
                    if(axis<0 || v==null)return null;
                    planes.Add((face,axis,Local(v,axis),n[axis]));
                }else return null;
            }
            if(cylinders.Count!=4 || planes.Count!=11 || planes.Count(f=>f.Axis==2)!=3)return null;
            var levels=planes.Where(f=>f.Axis==2).OrderBy(f=>f.Position).ToArray();
            var back=levels[0];var floor=levels[1];var mouth=levels[2];
            if(!Near(back.Position,0) || !Near(mouth.Position,top) || back.Sign>=0 || floor.Sign<=0 ||
                mouth.Sign<=0 || mouth.Face.GetLoopCount()!=2 ||
                planes.Any(f=>f.Face!=mouth.Face && f.Face.GetLoopCount()!=1))return null;
            double left=cylinders.Min(c=>c.Center.X),bottom=cylinders.Min(c=>c.Center.Y);
            double spanX=cylinders.Max(c=>c.Center.X)-left,spanY=cylinders.Max(c=>c.Center.Y)-bottom;
            double radius=cylinders[0].Radius,z=floor.Position,depth=top-z;
            if(cylinders.Any(c=>!Near(c.Radius,radius)) || !Area(back.Face,length*width))return null;
            var mass=body.GetMassProperties(1) as double[];
            if(mass==null || mass.Length<4)return null;
            ReliefProfile p;
            try{p=new ReliefProfile(length,width,top,left,bottom,spanX,spanY,radius,depth,mass[3]*1e9);}
            catch(InvalidDataException){return null;}
            if(!Area(floor.Face,p.Area) || !Area(mouth.Face,length*width-p.Area))return null;
            var a=new Point(0,0);var b=new Point(length,0);var c0=new Point(length,width);var d=new Point(0,width);
            var stock=new[]{new Edge(a,b),new Edge(b,c0),new Edge(c0,d),new Edge(d,a)};
            // Each expected circular edge may cross the periodic seam independently.
            bool Contour(IEdge[] edges,double height,Edge[] expected){
                var lines=new List<Edge>();
                var arcs=expected.Where(e=>e.Sweep!=0).ToArray();
                var parts=arcs.Select(e=>new List<Edge>()).ToArray();
                foreach(var edge in edges){
                    var u=V(edge.GetStartVertex());var v=V(edge.GetEndVertex());
                    if(u==null || v==null || !Near(Local(u,2),height) || !Near(Local(v,2),height))return false;
                    var curve=(ICurve)edge.GetCurve();
                    if(curve.IsLine()){lines.Add(new Edge(XY(u),XY(v)));continue;}
                    if(!curve.IsCircle())return false;
                    var data=curve.CircleParams as double[];
                    if(!Axis(data,3,2) || data.Length<7 || !Near(data[6]*1000,radius) || !Near(Local(data,2),height))return false;
                    int index=Array.FindIndex(arcs,e=>Same(e.Center,XY(data)));
                    if(index<0)return false;
                    var range=edge.GetCurveParams3();
                    var mid=curve.Evaluate2((range.UMinValue+range.UMaxValue)/2,0) as double[];
                    if(mid==null || !Near(Local(mid,2),height))return false;
                    parts[index].Add(new Edge(XY(u),XY(v),XY(data),0,XY(mid)));
                }
                if(lines.Count+arcs.Length!=expected.Length || expected.Where(e=>e.Sweep==0).Any(e=>lines.Count(e.Same)!=1))return false;
                try{
                    for(int i=0;i<arcs.Length;i++)
                        if(!SlotFragments.Join(parts[i].ToArray(),true).Same(arcs[i]))return false;
                }catch(InvalidDataException){return false;}
                return true;
            }
            if(!Contour(Edges(back.Face),0,stock) || !Contour(Edges(floor.Face),z,p.Rims))return null;
            if(!(mouth.Face.GetLoops() is object[] loops) || loops.Length!=2 ||
                loops.Cast<ILoop2>().Count(l=>l.IsOuter())!=1)return null;
            foreach(ILoop2 loop in loops)
                if(!(loop.GetEdges() is object[] raw) || !Contour(raw.Cast<IEdge>().ToArray(),top,loop.IsOuter()?stock:p.Rims))return null;
            bool Wall(IFace2 face,Edge rim,double low,double run){
                if(!Area(face,run*(top-low)))return false;
                var lower=new List<IEdge>();var upper=new List<IEdge>();var endpoints=new List<Point>();
                foreach(var edge in Edges(face)){
                    var u=V(edge.GetStartVertex());var v=V(edge.GetEndVertex());
                    if(u==null || v==null)return false;
                    double h=Local(u,2),k=Local(v,2);
                    if(Near(h,top) && Near(k,top))upper.Add(edge);
                    else if(Near(h,low) && Near(k,low))lower.Add(edge);
                    else if(Near(Math.Min(h,k),low) && Near(Math.Max(h,k),top) &&
                        Same(XY(u),XY(v)) && ((ICurve)edge.GetCurve()).IsLine())endpoints.Add(XY(u));
                    else return false;
                }
                return endpoints.Count==2 && endpoints.Count(t=>Same(t,rim.A))==1 && endpoints.Count(t=>Same(t,rim.B))==1 &&
                    Contour(lower.ToArray(),low,new[]{rim}) && Contour(upper.ToArray(),top,new[]{rim});
            }
            foreach(var rim in stock.Concat(p.Rims.Take(4))){
                bool vertical=Near(rim.A.X,rim.B.X);
                double pos=vertical?rim.A.X:rim.A.Y,limit=vertical?length:width;
                bool outer=Near(pos,0) || Near(pos,limit);
                double sign=outer?(Near(pos,0)?-1:1):(Near(pos,vertical?left:bottom)?1:-1);
                var found=planes.Where(f=>f.Axis==(vertical?0:1) && Near(f.Position,pos) && Near(f.Sign,sign)).ToArray();
                if(found.Length!=1 || !Wall(found[0].Face,rim,outer?0:z,
                    Math.Abs(vertical?rim.B.Y-rim.A.Y:rim.B.X-rim.A.X)))return null;
            }
            foreach(var rim in p.Rims.Skip(4)){
                var found=cylinders.Where(c=>Same(c.Center,rim.Center)).ToArray();
                if(found.Length!=1 || !Wall(found[0].Face,rim,z,1.5*Math.PI*radius))return null;
            }
            return p;
        }
    }
}
