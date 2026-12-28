using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // A rectangular stock with blind, straight-sided openings on either Z face.
    // Floor rectangles supply the dimensions. Consume every corresponding
    // opening and wall exactly once, including when several share a plane.
    internal static class PocketReader {
        const double Tol=1e-6;
        static bool Near(double a,double b)=>Math.Abs(a-b)<=Tol;
        static bool Measure(double v,double expected)=>expected>0 && Point.Finite(expected) &&
            Math.Abs(v-expected)<=Math.Max(1e-5,expected*1e-7);
        sealed class Rect {
            internal int Axis,Sign;
            internal double Pos,U,V,W,H;
            internal double Area=>W*H;
            internal bool Matches(int axis,int sign,double pos,double u,double v,double w,double h)=>
                Axis==axis && Sign==sign && Near(Pos,pos) && Near(U,u) && Near(V,v) && Near(W,w) && Near(H,h);
        }
        static Rect Rectangle(ILoop2 loop,int axis,int sign,double[] lo){
            if(!(loop.GetEdges() is object[] edges) || edges.Length!=4)return null;
            int i=axis==0?1:0,j=axis==2?1:2;
            double At(double[] v,int k)=>(v[k]-lo[k])*1000;
            Point Project(double[] v)=>new Point(At(v,i),At(v,j));
            var lines=new List<Edge>();
            double pos=0;
            foreach(IEdge e in edges){
                if(!((ICurve)e.GetCurve()).IsLine() || !(e.GetStartVertex() is IVertex a) ||
                    !(e.GetEndVertex() is IVertex b))return null;
                var p=(double[])a.GetPoint();var q=(double[])b.GetPoint();
                if(lines.Count==0)pos=At(p,axis);
                if(!Near(At(p,axis),pos) || !Near(At(q,axis),pos))return null;
                lines.Add(new Edge(Project(p),Project(q)));
            }
            var points=lines.SelectMany(l=>new[]{l.A,l.B}).ToArray();
            double u=points.Min(p=>p.X),v0=points.Min(p=>p.Y),r=points.Max(p=>p.X),t=points.Max(p=>p.Y);
            if(r-u<=Tol || t-v0<=Tol)return null;
            var corners=new[]{new Point(u,v0),new Point(r,v0),new Point(r,t),new Point(u,t)};
            for(int k=0;k<4;k++)
                if(lines.Count(new Edge(corners[k],corners[(k+1)%4]).Same)!=1)return null;
            return new Rect{Axis=axis,Sign=sign,Pos=pos,U=u,V=v0,W=r-u,H=t-v0};
        }
        internal static PocketProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] faces) || faces.Length<11 || (faces.Length-6)%5!=0)return null;
            int count=(faces.Length-6)/5;
            var lo=LayeredReader.Bounds(body,-1);var hi=LayeredReader.Bounds(body,1);
            double length=(hi[0]-lo[0])*1000,width=(hi[1]-lo[1])*1000,top=(hi[2]-lo[2])*1000;
            var panels=new List<Rect>();
            var mouths=new List<Rect>();
            foreach(IFace2 face in faces){
                if(!((ISurface)face.GetSurface()).IsPlane() || !(face.Normal is double[] n) || n.Length<3 ||
                    !(face.GetLoops() is object[] raw) || raw.Length!=face.GetLoopCount())return null;
                int axis=Array.FindIndex(n,a=>Near(Math.Abs(a),1));
                if(axis<0 || axis>2 || Enumerable.Range(0,3).Any(k=>k!=axis && !Near(n[k],0)))return null;
                var loops=raw.Cast<ILoop2>().ToArray();
                if(loops.Count(l=>l.IsOuter())!=1)return null;
                var outer=Rectangle(loops.Single(l=>l.IsOuter()),axis,Math.Sign(n[axis]),lo);
                if(outer==null)return null;
                double area=outer.Area;
                if(loops.Length>1){
                    if(mouths.Count+loops.Length-1>count ||
                        !outer.Matches(2,1,top,0,0,length,width) && !outer.Matches(2,-1,0,0,0,length,width))return null;
                    foreach(var loop in loops.Where(l=>!l.IsOuter())){
                        var opening=Rectangle(loop,2,outer.Sign,lo);
                        if(opening==null || !Near(opening.Pos,outer.Pos))return null;
                        mouths.Add(opening);
                        area-=opening.Area;
                    }
                }
                if(!Measure(face.GetArea()*1e6,area))return null;
                panels.Add(outer);
            }
            bool Take(int axis,int sign,double pos,double u,double v,double w,double h)=>
                panels.RemoveAll(p=>p.Matches(axis,sign,pos,u,v,w,h))==1;
            if(mouths.Count!=count || !Take(2,-1,0,0,0,length,width) || !Take(2,1,top,0,0,length,width))return null;
            foreach(int sign in new[]{-1,1})
                if(!Take(0,sign,sign<0?0:length,0,0,width,top) || !Take(1,sign,sign<0?0:width,0,0,length,top))return null;
            var floors=panels.Where(p=>p.Axis==2).OrderBy(p=>p.U).ToArray();
            if(floors.Length!=count || floors.Min(f=>f.V+f.H)-floors.Max(f=>f.V)<=Tol)return null;
            var sites=new List<PocketProfile.Site>();
            double volume=length*width*top,previous=0;
            foreach(var f in floors){
                double x=f.U,y=f.V,w=f.W,h=f.H,z=f.Pos;
                // Each floor must face its own opening, even if the next
                // floor shares its Z coordinate but faces the opposite way.
                int direction=f.Sign;
                bool back=direction<0;
                // Walls are bounded in model Z. The record always stores remaining stock.
                double wallLow=back?0:z,d=back?z:top-z,web=back?top-z:z;
                if(x-previous<=Tol || y<=Tol || x+w>=length-Tol || y+h>=width-Tol || web<=Tol || d<=Tol ||
                    !Take(2,direction,z,x,y,w,h) || mouths.RemoveAll(m=>m.Matches(2,direction,back?0:top,x,y,w,h))!=1 ||
                    !Take(0,1,x,y,wallLow,h,d) || !Take(0,-1,x+w,y,wallLow,h,d) ||
                    !Take(1,1,y,x,wallLow,w,d) || !Take(1,-1,y+h,x,wallLow,w,d))return null;
                previous=x+w;
                volume-=w*h*d;
                sites.Add(new PocketProfile.Site(x,y,w,h,web,back));
            }
            if(panels.Count!=0 || mouths.Count!=0 || !(body.GetMassProperties(1) is double[] mprops) ||
                mprops.Length<4 || !Measure(mprops[3]*1e9,volume))return null;
            try{return new PocketProfile(length,width,top,mprops[3]*1e9,sites.ToArray());}
            catch(InvalidDataException){return null;}
        }
    }
}
