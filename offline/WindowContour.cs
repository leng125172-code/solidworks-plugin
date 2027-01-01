using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace SWOffline.Layout {
    // Millimetres in model XY. Match complete sets of trimmed edges, regardless
    // of loop direction or the order returned by the model.
    internal sealed class WindowContour {
        internal readonly struct Edge {
            internal readonly Point A,B,Center,Mid;
            internal readonly double Sweep;
            internal Edge(Point a,Point b,Point center=default,double sweep=0,Point mid=default){
                A=a;B=b;Mid=mid;Center=center;Sweep=sweep;
            }
            internal bool Same(Edge other){
                return Math.Abs(Sweep-other.Sweep)<1e-7 && (Sweep==0 || (Near(Center,other.Center) && Near(Mid,other.Mid))) &&
                    ((Near(A,other.A) && Near(B,other.B)) || (Near(A,other.B) && Near(B,other.A)));
            }
        }
        internal readonly double Left,Right,Bottom,Top,Radius;
        internal readonly int ArcCount;
        const double Tol=1e-6;
        static bool Near(Point a,Point b)=>Math.Abs(a.X-b.X)<=Tol && Math.Abs(a.Y-b.Y)<=Tol;
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("W01 开窗轮廓不完整、圆角不等或非标准直槽，请人工复核。");
        }
        // Stock perimeter plus one or more complete upper/lower openings.
        // Full circles are verified separately by the hole reader.
        internal static bool MatchingRims(Edge[] upper,Edge[] lower)=>
            upper!=null && lower!=null && upper.Length>=8 && upper.Length==lower.Length &&
            upper.All(e=>lower.Count(e.Same)==1) && lower.All(e=>upper.Count(e.Same)==1);

        // A small tilt can leave the Z component almost exactly one.
        // Inspect the transverse components of the cylinder axis too.
        internal static bool AxialCylinder(double[] cylinder)=>cylinder!=null && cylinder.Length>=6 &&
            Math.Abs(cylinder[3])<1e-8 && Math.Abs(cylinder[4])<1e-8 && Math.Abs(Math.Abs(cylinder[5])-1)<1e-8;

        // Return indices so each dimension keeps the original native edges.
        internal static int[][] Split(Edge[] edges){
            Require(edges.Length>=4 && edges.Length%4==0);
            bool Shares(Edge a,Edge b)=>Near(a.A,b.A)||Near(a.A,b.B)||Near(a.B,b.A)||Near(a.B,b.B);
            var remaining=Enumerable.Range(0,edges.Length).ToList();
            var loops=new List<int[]>();
            while(remaining.Count>0){
                var group=new List<int>{remaining[0]};
                remaining.RemoveAt(0);
                for(int i=0;i<group.Count;i++){
                    foreach(var n in remaining.Where(n=>Shares(edges[group[i]],edges[n])).ToArray()){
                        group.Add(n);
                        remaining.Remove(n);
                    }
                }
                loops.Add(group.ToArray());
            }
            var shapes=loops.Select(ids=>new WindowContour(ids.Select(i=>edges[i]).ToArray())).ToArray();
            if(shapes.Length>1)Require(shapes.All(c=>c.ArcCount==2));
            for(int i=0;i<shapes.Length;i++)
            for(int j=i+1;j<shapes.Length;j++){
                var a=shapes[i];var b=shapes[j];
                // Physical separation includes the two semicircular tips.
                // Width projection conflicts are resolved in drawing space.
                Require(a.Right+Tol<b.Left || b.Right+Tol<a.Left || a.Top+Tol<b.Bottom || b.Top+Tol<a.Bottom);
            }
            return loops.ToArray();
        }
        // Model axis along the slot, positive right/up. Return sheet offsets
        // in mm from the transformed centre, independent of COM loop order.
        internal double[] WidthOffsets(WindowContour[] all,double scale,double low,double high,double gap){
            Require(ArcCount==2 && Point.Finite(scale) && scale>0 && low<0 && high>0 && gap>=0);
            bool horizontal=Right-Left>Top-Bottom;
            double Start(WindowContour c)=>horizontal?c.Left:c.Bottom;
            double End(WindowContour c)=>horizontal?c.Right:c.Top;
            var center=(Start(this)+End(this))/2;
            double before=double.NegativeInfinity,after=double.PositiveInfinity;
            foreach(var c in all){
                if(c==this || horizontal!=(c.Right-c.Left>c.Top-c.Bottom))continue;
                double separation=horizontal?Math.Max(c.Bottom-Top,Bottom-c.Top):Math.Max(c.Left-Right,Left-c.Right);
                if(separation*scale>gap+Tol)continue;
                if(End(c)<Start(this))before=Math.Max(before,End(c));
                else if(Start(c)>End(this))after=Math.Min(after,Start(c));
            }
            var candidates=new List<double>();
            // Preserve the original side on ordinary parallel plates. For an
            // inline pair, each end faces out so extensions do not retrace.
            for(int i=0;i<5;i++){
                if(horizontal && double.IsNegativeInfinity(before))candidates.Add(low-5.5*i);
                if(!horizontal && double.IsPositiveInfinity(after))candidates.Add(high+5.5*i);
            }
            // A solitary width may change sides. Keep parallel sets on their shared rail.
            if(all.Count(c=>(c.Right-c.Left>c.Top-c.Bottom)==horizontal)==1)
                for(int i=0;i<5;i++)candidates.Add(horizontal?high+5.5*i:low-5.5*i);
            if(candidates.Count==0){
                if(double.IsNegativeInfinity(before) || double.IsPositiveInfinity(after)){
                    for(int i=0;i<5;i++)candidates.Add(horizontal?high+5.5*i:low-5.5*i);
                }else{
                    // Middle members need an actual gap between tips. Never
                    // route through the neighbouring opening to reach a margin.
                    if((Start(this)-before)*scale>=12+2*gap)candidates.Add(((before+Start(this))/2-center)*scale);
                    if((after-End(this))*scale>=12+2*gap)candidates.Add(((after+End(this))/2-center)*scale);
                }
            }
            return candidates.ToArray();
        }
        internal WindowContour(Edge[] contour){
            Require(contour.Length==4 || contour.Length==8);
            var pts=contour.SelectMany(e=>new[]{e.A,e.B}).ToArray();
            var arcs=contour.Where(e=>e.Sweep!=0).ToArray();
            ArcCount=arcs.Length;
            Require(ArcCount==0 || ArcCount==2 || ArcCount==4);
            if(ArcCount>0){
                var offset=arcs[0].A-arcs[0].Center;
                Radius=Math.Sqrt(offset.Dot(offset));
                Require(Point.Finite(Radius) && Radius>Tol);
            }
            Left=pts.Min(p=>p.X);Right=pts.Max(p=>p.X);
            Bottom=pts.Min(p=>p.Y);Top=pts.Max(p=>p.Y);
            if(ArcCount==2){
                if(Math.Abs(arcs[0].Center.Y-arcs[1].Center.Y)<=Tol){Left-=Radius;Right+=Radius;}
                else{Bottom-=Radius;Top+=Radius;}
            }
            var r=Radius;
            var x0=Left+r;var x1=Right-r;var y0=Bottom+r;var y1=Top-r;
            var expected=new List<Edge>();
            void Line(double a,double b,double c,double d)=>expected.Add(new Edge(new Point(a,b),new Point(c,d)));
            void Arc(double x,double y,double dx,double dy,double ex,double ey,double angle,double mx,double my)=>
                expected.Add(new Edge(new Point(x+dx,y+dy),new Point(x+ex,y+ey),new Point(x,y),angle,new Point(x+mx,y+my)));
            if(x1-x0>Tol){Line(x0,Bottom,x1,Bottom);Line(x0,Top,x1,Top);}
            if(y1-y0>Tol){Line(Left,y0,Left,y1);Line(Right,y0,Right,y1);}
            if(ArcCount==2){
                if(Math.Abs(y1-y0)<=Tol && x1-x0>Tol)
                    foreach(var x in new[]{x0,x1})Arc(x,y0,0,-r,0,r,Math.PI,x==x0?-r:r,0);
                else{
                    Require(Math.Abs(x1-x0)<=Tol && y1-y0>Tol);
                    foreach(var y in new[]{y0,y1})Arc(x0,y,-r,0,r,0,Math.PI,0,y==y0?-r:r);
                }
            }else{
                Require(x1-x0>Tol && y1-y0>Tol);
                if(ArcCount==4)
                    foreach(int i in new[]{-1,1})foreach(int j in new[]{-1,1})
                        Arc(i<0?x0:x1,j<0?y0:y1,i*r,0,0,j*r,Math.PI/2,i*r/Math.Sqrt(2),j*r/Math.Sqrt(2));
            }
            Require(expected.Count==contour.Length && expected.All(e=>contour.Count(e.Same)==1));
        }
    }
}
