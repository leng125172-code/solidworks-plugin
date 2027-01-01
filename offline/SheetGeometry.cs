using System;
using System.Collections.Generic;

namespace SWOffline.Layout {
    // All coordinates and clearances are millimetres on the sheet.
    internal readonly struct Point {
        public readonly double X,Y;
        public Point(double x,double y) {
            if(!Finite(x)||!Finite(y))throw new ArgumentOutOfRangeException();
            X=x;Y=y;
        }
        internal static bool Finite(double d)=>!double.IsNaN(d)&&!double.IsInfinity(d);
        public static Point operator +(Point a,Point b)=>new Point(a.X+b.X,a.Y+b.Y);
        public static Point operator -(Point a,Point b)=>new Point(a.X-b.X,a.Y-b.Y);
        public static Point operator *(Point a,double d)=>new Point(a.X*d,a.Y*d);
        public double Dot(Point b)=>X*b.X+Y*b.Y;
    }

    // Oriented rectangle; a line segment is the zero-height special case.
    internal sealed class Footprint {
        readonly Point center,u,v;
        readonly double halfWidth,halfHeight;
        public Footprint(Point centerMm,double widthMm,double heightMm,double radians) {
            if(!Point.Finite(widthMm)||!Point.Finite(heightMm)||widthMm<0||heightMm<0)
                throw new ArgumentOutOfRangeException();
            center=centerMm;
            halfWidth=widthMm/2;halfHeight=heightMm/2;
            u=new Point(Math.Cos(radians),Math.Sin(radians));
            v=new Point(-u.Y,u.X);
        }
        Footprint(Footprint source,Point shift){
            center=source.center+shift;u=source.u;v=source.v;
            halfWidth=source.halfWidth;halfHeight=source.halfHeight;
        }
        internal Footprint Translate(Point shift)=>new Footprint(this,shift);
        internal bool Aligned(bool horizontal)=>Math.Abs(horizontal?u.Y:u.X)<1e-6;
        internal Point Start=>center-u*halfWidth;
        internal Point End=>center+u*halfWidth;
        internal Footprint TrimEnds(double inset)=>new Footprint(center,
            2*(halfWidth-inset),2*halfHeight,Math.Atan2(u.Y,u.X));
        internal double Low(bool x)=>(x?center.X:center.Y)-Radius(x?new Point(1,0):new Point(0,1));
        internal double High(bool x)=>(x?center.X:center.Y)+Radius(x?new Point(1,0):new Point(0,1));
        public static Footprint Segment(Point a,Point b){
            Point d=b-a;
            return new Footprint((a+b)*.5,Math.Sqrt(d.Dot(d)),0,Math.Atan2(d.Y,d.X));
        }
        // Exact radial extremes of a rotated label, including its corners.
        internal bool ClearAnnulus(Point origin,double inner,double outer,double gap){
            if(!Point.Finite(inner) || !Point.Finite(outer) || !Point.Finite(gap) ||
                inner<=0 || outer<=inner || gap<0 || halfWidth<=0 || halfHeight<=0)return false;
            var d=center-origin;
            var x=Math.Abs(d.Dot(u))+halfWidth;
            var y=Math.Abs(d.Dot(v))+halfHeight;
            return (inner>gap && x*x+y*y<(inner-gap)*(inner-gap)) ||
                   PointGapSquared(origin)>(outer+gap)*(outer+gap);
        }
        internal bool SegmentInside(Point origin,double radius){
            var d=center-origin;
            var along=Math.Abs(d.Dot(u))+halfWidth;
            var across=d.Dot(v);
            return halfHeight==0 && radius>=0 && along*along+across*across<=radius*radius;
        }
        // Exclude witness lines perpendicular to the measured width.
        internal bool AlongWidth(bool verticalDimension)=>
            halfHeight==0 && halfWidth>1e-6 && Math.Abs(verticalDimension?u.X:u.Y)<1e-6;
        double Radius(Point axis)=>halfWidth*Math.Abs(u.Dot(axis))+halfHeight*Math.Abs(v.Dot(axis));
        bool Separated(Footprint b,Point axis)=>
            Math.Abs((center-b.center).Dot(axis))>Radius(axis)+b.Radius(axis)+1e-9;
        double PointGapSquared(Point p){
            Point d=p-center;
            double x=Math.Max(0,Math.Abs(d.Dot(u))-halfWidth);
            double y=Math.Max(0,Math.Abs(d.Dot(v))-halfHeight);
            return x*x+y*y;
        }
        double CornerGapSquared(Footprint b){
            double min=double.PositiveInfinity;
            for(int i=-1;i<=1;i+=2)
                for(int j=-1;j<=1;j+=2)
                    min=Math.Min(min,b.PointGapSquared(center+u*(i*halfWidth)+v*(j*halfHeight)));
            return min;
        }
        public bool Inside(Point origin,double width,double height,double margin){
            var d=center-origin;
            return Math.Abs(d.X)+Radius(new Point(1,0))+margin<=width/2 &&
                   Math.Abs(d.Y)+Radius(new Point(0,1))+margin<=height/2;
        }
        public bool Inside(double width,double height,double margin){
            double rx=Radius(new Point(1,0)),ry=Radius(new Point(0,1));
            return center.X-rx>=margin && center.Y-ry>=margin &&
                   center.X+rx<=width-margin && center.Y+ry<=height-margin;
        }
        public double Gap(Footprint b){
            // The section search compares axis-aligned rectangles on every
            // grid step. Project directly on the sheet axes, retaining the
            // general path's near-contact tolerance and diagonal distance.
            if(u.Y==0 && b.u.Y==0){
                double dx=Math.Max(0,Math.Abs(center.X-b.center.X)-(halfWidth+b.halfWidth));
                double dy=Math.Max(0,Math.Abs(center.Y-b.center.Y)-(halfHeight+b.halfHeight));
                return dx<=1e-9 && dy<=1e-9?0:Math.Sqrt(dx*dx+dy*dy);
            }
            if(!Separated(b,u)&&!Separated(b,v)&&!Separated(b,b.u)&&!Separated(b,b.v))return 0;
            return Math.Sqrt(Math.Min(CornerGapSquared(b),b.CornerGapSquared(this)));
        }
        // Only compare segments belonging to distinct hole annotations.
        // The underline and elbow of one native callout intentionally meet.
        internal static bool LeaderConflict(IList<Footprint> a,IList<Footprint> b,double gap){
            foreach(var first in a)
                foreach(var second in b)
                    if(first.Conflicts(second,gap))return true;
            return false;
        }
        public bool Conflicts(Footprint other,double clearanceMm){
            if(!Point.Finite(clearanceMm)||clearanceMm<0)throw new ArgumentOutOfRangeException();
            return Gap(other)<=clearanceMm+1e-9;
        }
    }
}
