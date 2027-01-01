using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // A periodic seam may split a trimmed circular edge anywhere inside a slot end.
    // Join only a single, non-branching, consistently oriented chain.
    internal static class SlotFragments {
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G53 槽端圆弧不连续、方向不一致或存在重复。");
        }
        static double Length(Point p)=>Math.Sqrt(p.Dot(p));
        static bool Near(Point a,Point b)=>Length(a-b)<1e-6;
        static double Angle(Point a,Point b)=>Math.Atan2(a.X*b.Y-a.Y*b.X,a.Dot(b));

        // The carrier circle alone cannot distinguish complementary arcs.
        // The two possible midpoints lie on the perpendicular bisector of
        // the chord, including when the chord is a diameter.
        internal static Edge BoundedArc(Point a,Point b,Point center,double radius,Func<Point,double> distance){
            double ra=Length(a-center),rb=Length(b-center);
            Need(Point.Finite(radius) && radius>1e-6 && ra>1e-6 && rb>1e-6 &&
                Math.Abs(ra-radius)<1e-6 && Math.Abs(rb-radius)<1e-6 && Length(b-a)>1e-6);
            // Normalize first. Even sub-tolerance radial error can rotate
            // a very short seam chord. Keep the measured vertices unchanged.
            var u=(a-center)*(1/ra);var v=(b-center)*(1/rb);
            var chord=v-u;
            Need(Length(chord)*radius>1e-6);
            var bisector=u.Dot(v)>0?u+v:new Point(-chord.Y,chord.X);
            var normal=bisector*(radius/Length(bisector));
            var first=center+normal;var second=center-normal;
            double d1=distance(first),d2=distance(second);
            Need(Point.Finite(d1) && Point.Finite(d2) && d1>=0 && d2>=0 && (d1<1e-6)!=(d2<1e-6));
            return new Edge(a,b,center,0,d1<1e-6?first:second);
        }

        internal static Edge Join(Edge[] fragments,bool relief=false){
            var arc=JoinTrimmed(fragments);
            double expected=relief?1.5*Math.PI:arc.Sweep<.75*Math.PI?Math.PI/2:Math.PI;
            Need(Math.Abs(arc.Sweep-expected)<1e-7);
            return new Edge(arc.A,arc.B,arc.Center,expected,arc.Mid);
        }

        // An arc-slot rail can have any sweep shorter than a full turn.
        // Other slot shapes retain their own strict angular constraints above.
        internal static Edge JoinTrimmed(Edge[] fragments){
            Need(fragments!=null && fragments.Length>0);
            var center=fragments[0].Center;
            double r=Length(fragments[0].A-center);
            Need(Point.Finite(r) && r>1e-6);
            var points=fragments.SelectMany(e=>new[]{e.A,e.B}).ToArray();
            int Degree(Point p)=>points.Count(q=>Near(q,p));
            var ends=points.Where(p=>Degree(p)==1).ToArray();
            Need(ends.Length==2 && points.All(p=>Degree(p)<=2));
            var left=fragments.ToList();
            var start=ends[0];var current=start;
            double total=0;
            while(left.Count>0){
                int index=left.FindIndex(e=>Near(e.A,current)||Near(e.B,current));
                Need(index>=0);
                var arc=left[index];left.RemoveAt(index);
                var next=Near(current,arc.A)?arc.B:arc.A;
                Need(Near(arc.Center,center) && !Near(current,next) &&
                    new[]{arc.A,arc.B,arc.Mid}.All(v=>Math.Abs(Length(v-center)-r)<1e-6));
                double a=Angle(current-center,arc.Mid-center),b=Angle(arc.Mid-center,next-center);
                Need(a*b>0 && Math.Abs(a-b)<1e-6 && (total==0 || total*a>0));
                total+=a+b;
                current=next;
            }
            Need(Near(current,ends[1]));
            double sweep=Math.Abs(total);
            Need(sweep>0 && sweep<2*Math.PI);
            var u=start-center;
            var mid=center+u*Math.Cos(total/2)+new Point(-u.Y,u.X)*Math.Sin(total/2);
            return new Edge(start,current,center,sweep,mid);
        }
    }
}
