using System;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Routing hint only. Do not close the missing side with a sketch line.
    // The temporary stock difference must still prove both rims, the
    // semicircle direction, vertical walls, through depth and volume.
    internal static class RightNotch {
        internal static bool Candidate(double width,double height,Edge[] lines,Point a,Point b,Point c,double r){
            const double tol=1e-6;
            if(!Point.Finite(r) || r<=tol || c.X-r<=tol || width-c.X<=tol ||
                c.Y-r<=tol || height-c.Y-r<=tol)return false;
            var low=new Point(c.X,c.Y-r);
            var high=new Point(c.X,c.Y+r);
            bool Wing(Point p){
                var rail=new Edge(p,new Point(width,p.Y));
                return lines.Count(rail.Same)==1;
            }
            return new Edge(low,high).Same(new Edge(a,b)) && Wing(low) && Wing(high);
        }
    }
}
