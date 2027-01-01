using System;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Stock-local XY. Exit is the signed unit vector from the closed end
    // to the mouth, independent of loop winding or rail traversal.
    internal static class EdgeNotch {
        const double Tol=1e-6;
        static readonly Point[] Directions={
            new Point(1,0),new Point(-1,0),new Point(0,1),new Point(0,-1)
        };
        internal static Point Mouth(Point c,Point exit,double width,double height)=>
            exit.X!=0?new Point(exit.X>0?width:0,c.Y):new Point(c.X,exit.Y>0?height:0);

        internal static bool Corner(Edge line,int axis,double at){
            if(line.Sweep!=0 || (axis!=0 && axis!=1) || !Point.Finite(at))return false;
            var corner=axis==0?new Point(at,0):new Point(0,at);
            bool Starts(Point a,Point b)=>(a-corner).Dot(a-corner)<Tol*Tol &&
                (axis==0?Math.Abs(b.X-at)<Tol && b.Y>Tol:Math.Abs(b.Y-at)<Tol && b.X>Tol);
            return Starts(line.A,line.B) || Starts(line.B,line.A);
        }

        // Routing hint only. The stock difference must still prove actual
        // semicircle direction, both rims, straight walls, depth and volume.
        internal static bool Candidate(double width,double height,Edge[] lines,Point a,Point b,Point c,double r){
            if(!Point.Finite(r) || r<=Tol || !Point.Finite(width) || !Point.Finite(height))return false;
            bool Fits(Point u){
                var mouth=Mouth(c,u,width,height);
                var tip=c-u*r;
                var n=new Point(-u.Y,u.X)*r;
                if((mouth-c).Dot(u)<=Tol || !(tip.X>Math.Abs(n.X)+Tol && width-tip.X>Math.Abs(n.X)+Tol &&
                    tip.Y>Math.Abs(n.Y)+Tol && height-tip.Y>Math.Abs(n.Y)+Tol))return false;
                return new Edge(c-n,c+n).Same(new Edge(a,b)) &&
                    lines.Count(new Edge(c-n,mouth-n).Same)==1 && lines.Count(new Edge(c+n,mouth+n).Same)==1;
            }
            return Directions.Count(Fits)==1;
        }
    }
}
