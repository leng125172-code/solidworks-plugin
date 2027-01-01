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

        // SW terminates its broken line exactly at the typographic box.
        // Count only explicitly present outer blanks. The numeric reference
        // and the internal space before the suffix always stay protected.
        internal const string Pad="   ";
        // R176: the owning view was excluded from the other-view checks.
        // Use the actual stock origin and view transform, not the padded view
        // outline. Reserve even the open lips and the whole disk of an arc.
        internal static Footprint[] ProjectContour(LayeredPlate plate,Point zero,double sx,double sy){
            if(!Point.Finite(sx) || !Point.Finite(sy) || sx==0 || Math.Abs(Math.Abs(sx)-Math.Abs(sy))>Tol)
                throw new ArgumentException("Invalid notch view scale");
            Point Project(Point p)=>zero+new Point(p.X*sx,p.Y*sy);
            var corners=new[]{new Point(0,0),new Point(plate.Width,0),
                new Point(plate.Width,plate.Height),new Point(0,plate.Height)};
            var result=corners.Select((p,i)=>Footprint.Segment(Project(p),Project(corners[(i+1)%4]))).ToList();
            Footprint Disk(Point c,double diameter)=>new Footprint(Project(c),
                diameter*Math.Abs(sx),diameter*Math.Abs(sy),0);
            foreach(var edge in plate.Sites.SelectMany(s=>s.Layers).SelectMany(l=>l.Boundary)){
                var radial=edge.A-edge.Center;
                result.Add(edge.Sweep==0?Footprint.Segment(Project(edge.A),Project(edge.B)):
                    Disk(edge.Center,2*Math.Sqrt(radial.Dot(radial))));
            }
            foreach(var bore in plate.Bores)
                result.Add(Disk(new Point(bore.X,bore.Y),Math.Max(bore.Size.Pilot,bore.Size.Outer)));
            return result.ToArray();
        }

        internal static double Padding(string label,double width,double h,double plain,double padded){
            if(label==null || label!=Pad+label.Trim()+Pad || !label.Trim().EndsWith("贯穿",StringComparison.Ordinal) ||
                !Point.Finite(width) || !Point.Finite(h) || !Point.Finite(plain) || !Point.Finite(padded) ||
                width<=0 || h<=0 || plain<=0 || padded<=plain)return 0;
            // Keep one third of each measured blank inside the protected box.
            return Math.Min(h*.5,width*(padded-plain)/(3*padded));
        }

        // R169: the two extension lines of the width itself reached into
        // the suffix. Check native line segments too, including the line
        // below the text. Allow for the descenders absent from RawHeight.
        internal static bool WidthClear(System.Collections.Generic.IList<Footprint> text,
                                        System.Collections.Generic.IList<Footprint> lines,double gap){
            if(text.Count==0 || lines.Count==0)return false;
            // Width text is axis aligned. R169 printed ink descends 0.93 mm
            // below a 3.5 mm baseline. Include 0.1 mm for half the stroke.
            foreach(var t in text){
                var height=Math.Min(t.High(true)-t.Low(true),t.High(false)-t.Low(false));
                var margin=Math.Max(gap,.30*height+.1);
                if(lines.Any(l=>t.Conflicts(l,margin)))return false;
            }
            return true;
        }

        internal static bool PaddedClear(Footprint text,System.Collections.Generic.IList<Footprint> lines,
                                         double inset,double gap){
            bool x=text.Aligned(true);
            if(!x && !text.Aligned(false) || !(inset>0 && 2*inset<text.High(x)-text.Low(x)))return false;
            // R175. Only an outward, parallel segment ending exactly at the
            // padded boundary can use that whitespace. Never trim a witness
            // line's exclusion zone, or allow a diagonal across the label.
            var content=text.TrimEnds(inset);
            if(!WidthClear(new[]{content},lines,gap))return false;
            foreach(var l in lines){
                if(WidthClear(new[]{text},new[]{l},gap))continue;
                if(!l.AlongWidth(!x) || (Math.Abs(l.High(x)-text.Low(x))>Tol &&
                    Math.Abs(l.Low(x)-text.High(x))>Tol))return false;
            }
            return true;
        }

        // Absolute paper mm. A coordinate extension crossing the width
        // text can run parallel to every normal shift tried by Arrange.
        // Offer both ends, then a parallel lane farther from the cap.
        internal static Point[] LabelCandidates(char axis,Point anchor,double span,Point away,bool depth,double lane,
                                                MarkExtent extent=default){
            if((axis!='X' && axis!='Y') || !Point.Finite(span) || span<=0 ||
                !Point.Finite(lane) || lane<=0 || Math.Abs(away.Dot(away)-1)>Tol ||
                Math.Abs(axis=='X'?away.X:away.Y)>Tol)throw new ArgumentException("Invalid notch projection");
            var direction=axis=='X'?new Point(1,0):new Point(0,1);
            var end=direction*(span/2+10);
            var farther=anchor+away*6;
            if(!depth){
                var original=new[]{anchor+end,anchor-end,farther+end,farther-end};
                if(extent.Reach<=span/2+10)return original;
                var outside=direction*extent.Reach;
                return new[]{anchor+outside,anchor-outside,farther+outside,farther-outside}.Concat(original).ToArray();
            }
            var opposite=anchor-away*(2*lane);
            return new[]{opposite,opposite-away*6,farther,anchor+end,anchor-end,opposite+end,opposite-end};
        }

        // R172: an outward arrow tail occupied 6.35 mm beyond each rail.
        // Reserve the actual tail plus half the full label and clearance.
        // The native placement still has to pass Arrange after rebuilding.
        internal readonly struct MarkExtent {
            internal readonly double Reach;
            internal MarkExtent(char axis,Point anchor,System.Collections.Generic.IList<Footprint> text,
                                System.Collections.Generic.IList<Footprint> lines,double gap){
                Reach=0;
                if(text.Count==0 || lines.Count==0)return;
                bool x=axis=='X';
                double center=x?anchor.X:anchor.Y;
                double ends=Math.Max(lines.Max(l=>l.High(x))-center,center-lines.Min(l=>l.Low(x)));
                double width=text.Max(t=>t.High(x))-text.Min(t=>t.Low(x));
                double height=text.Max(t=>t.High(!x))-text.Min(t=>t.Low(!x));
                Reach=ends+width*.5+Math.Max(gap,.30*height+.1)+.5;
            }
        }

        // OffsetText keeps the dimension between the two rails. Give its
        // native leader room on both sides of the centre and beyond both tails.
        internal static Point[] OffsetLabels(char axis,Point anchor,Point away,MarkExtent extent){
            if(!(extent.Reach>0))return Array.Empty<Point>();
            var along=axis=='X'?new Point(1,0):new Point(0,1);
            return (from lane in new[]{9d,15d}
                    from shift in new[]{0d,extent.Reach,-extent.Reach}
                    select anchor+away*lane+along*shift).ToArray();
        }

        // Only aggregate geometric measurements for the review dialog.
        // Never keep native objects, file names or annotation contents.
        internal sealed class Placement {
            int read,near,wrong;
            double best;
            string example;
            internal void Observe(Point target,Point actual,System.Collections.Generic.IList<Footprint> text,
                                  System.Collections.Generic.IList<Footprint> lines){
                if(example!=null || text.Count==0 || lines.Count==0)return;
                var pair=(from t in text from l in lines orderby t.Gap(l) select new {t,l}).First();
                string XY(Point p)=>FormattableString.Invariant($"({p.X:0.000},{p.Y:0.000})");
                example="\r\n首个移位（纸面 mm）目标 "+XY(target)+"，实读 "+XY(actual)+
                    "\r\n文字框 "+XY(new Point(pair.t.Low(true),pair.t.Low(false)))+" 至 "+
                    XY(new Point(pair.t.High(true),pair.t.High(false)))+
                    "\r\n最近线段 "+XY(pair.l.Start)+" 至 "+XY(pair.l.End);
            }
            internal void Record(System.Collections.Generic.IList<Footprint> text,
                                 System.Collections.Generic.IList<Footprint> lines,bool aligned,bool clear){
                if(text.Count==0 || lines.Count==0)return;
                read++;
                if(!aligned){wrong++;return;}
                if(!clear)near++;
                best=Math.Max(best,text.Min(t=>lines.Min(l=>t.Gap(l))));
            }
            public override string ToString()=>FormattableString.Invariant(
                $"读回 {read}，方向不符 {wrong}，过近 {near}，同向最大净距 {best:0.000} mm")+example;
        }

        internal static bool Corner(Edge line,int axis,double at){
            if(line.Sweep!=0 || (axis!=0 && axis!=1) || !Point.Finite(at))return false;
            var corner=axis==0?new Point(at,0):new Point(0,at);
            bool Starts(Point a,Point b)=>(a-corner).Dot(a-corner)<Tol*Tol &&
                (axis==0?Math.Abs(b.X-at)<Tol && b.Y>Tol:Math.Abs(b.Y-at)<Tol && b.X>Tol);
            return Starts(line.A,line.B) || Starts(line.B,line.A);
        }

        // A cut bounded by two rails and one stock lip can have a single
        // cylindrical end split across several faces at import. Each face
        // must have passed the upper/lower rim and wall area checks first.
        internal static Edge[] WallBoundary(Edge[] walls){
            var flat=walls.Where(e=>e.Sweep==0).ToArray();
            var cap=SlotFragments.Join(walls.Where(e=>e.Sweep!=0).ToArray());
            if(flat.Length!=3 || Math.Abs(cap.Sweep-Math.PI)>1e-7)
                throw new System.IO.InvalidDataException("G53 开口槽端未形成完整半圆。");
            return flat.Concat(new[]{cap}).ToArray();
        }

        // After Join proves the semicircle, constrain an extreme-distance
        // reference to a trimmed piece that really contains the far tangent.
        // The closest fragment midpoint can be on a very short adjacent edge.
        internal static bool CarriesTip(Edge part,Point tip){
            double Length(Point p)=>Math.Sqrt(p.Dot(p));
            var u=part.Mid-part.Center;
            var radius=Length(u);
            if(radius<=Tol || Math.Abs(Length(tip-part.Center)-radius)>Tol)return false;
            return Length(tip-part.Mid)<=Math.Max(Length(part.A-part.Mid),Length(part.B-part.Mid))+Tol;
        }

        // Test the rails first. Only read the trimmed segments of a possible
        // semicircle on this outer loop. The stock difference must still
        // prove both rims, straight walls, depth and volume.
        internal static bool FromRim(double width,double height,Edge[] lines,Point c,double r,Func<Edge[]> read){
            if(!Point.Finite(r) || r<=Tol || !Point.Finite(width) || !Point.Finite(height))return false;
            var directions=Directions.Where(u=>Fits(width,height,lines,c,r,u)).ToArray();
            if(directions.Length!=1)return false;
            var exit=directions[0];
            var offset=new Point(-exit.Y,exit.X)*r;
            var expected=new Edge(c-offset,c+offset,c,Math.PI,c-exit*r);
            return expected.Same(SlotFragments.Join(read()));
        }
        static bool Fits(double width,double height,Edge[] lines,Point c,double r,Point u){
            var mouth=Mouth(c,u,width,height);
            var tip=c-u*r;
            var n=new Point(-u.Y,u.X)*r;
            if((mouth-c).Dot(u)<=Tol || !(tip.X>Math.Abs(n.X)+Tol && width-tip.X>Math.Abs(n.X)+Tol &&
                tip.Y>Math.Abs(n.Y)+Tol && height-tip.Y>Math.Abs(n.Y)+Tol))return false;
            return lines.Count(new Edge(c-n,mouth-n).Same)==1 && lines.Count(new Edge(c+n,mouth+n).Same)==1;
        }
    }
}
