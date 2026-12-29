using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    // One section per distinct cutting plane. Distances along the cut start
    // at the stock boundary. Areas are in model mm², independent of scale.
    internal sealed class LayeredSections {
        const double Tol=1e-6;
        internal readonly Point Start,End;
        internal readonly double Length,Area;
        internal double MinimumShaftScale {get;}
        internal readonly int Faces;
        internal readonly int[] Sites,Targets,Crossings;
        internal readonly Band[] Voids;
        // Positive bore indices for the vertex-to-stock witness path.
        internal readonly int[] MixedAxialBores=Array.Empty<int>();

        internal readonly struct Band {
            internal readonly int Site;
            internal readonly double Low,High,Left,Right,TopLeft,TopRight;
            internal double Area=>(Right-Left+TopRight-TopLeft)*(High-Low)/2;
            internal bool FullTaper(double thickness)=>Low==0 && High==thickness &&
                Right>Left && TopRight>TopLeft && TopLeft!=Left && TopRight!=Right;
            internal Band(int site,double low,double high,double a,double b,double c,double d){
                Site=site;Low=low;High=high;Left=a;Right=b;TopLeft=c;TopRight=d;
                Need(high>low && a<=b+Tol && c<=d+Tol && Area>Tol);
            }
        }
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G62 整板剖切线与轮廓相切、重合或切除范围不明确。");
        }
        static double Norm(Point p)=>Math.Sqrt(p.Dot(p));
        static bool Same(Point a,Point b)=>Norm(a-b)<Tol;
        static bool SameCut(LayeredDepths a,LayeredDepths b)=>
            (Same(a.Start,b.Start) && Same(a.End,b.End)) || (Same(a.Start,b.End) && Same(a.End,b.Start));

        // Intersect the infinite line with a verified convex trimmed contour.
        // Endpoints shared by two edges count just once.
        static double[] Chord(Layer layer,Point start,Point u,double length){
            var n=new Point(-u.Y,u.X);
            var hits=new List<double>();
            void Hit(double t){
                Need(t>=-Tol && t<=length+Tol);
                if(!hits.Any(v=>Math.Abs(t-v)<Tol))hits.Add(Math.Max(0,Math.Min(length,t)));
            }
            foreach(var e in layer.Boundary){
                var a=e.A-start;var b=e.B-start;
                double h=a.Dot(n),k=b.Dot(n);
                if(e.Sweep==0){
                    Need(Math.Abs(h)>Tol || Math.Abs(k)>Tol);
                    if(Math.Abs(h)<=Tol)Hit(a.Dot(u));
                    else if(Math.Abs(k)<=Tol)Hit(b.Dot(u));
                    else if(h*k<0)Hit((a+(b-a)*(h/(h-k))).Dot(u));
                    continue;
                }
                var c=e.Center-start;
                var mid=e.Mid-e.Center;
                double r=Norm(mid),d=c.Dot(n);
                if(Math.Abs(d)>r+Tol)continue;
                double half=Math.Sqrt(Math.Max(0,r*r-d*d));
                foreach(double t in new[]{c.Dot(u)-half,c.Dot(u)+half}){
                    // The supporting circle's far side is not part of this trim.
                    if((u*t-c).Dot(mid)<r*r*Math.Cos(e.Sweep/2)-Tol*r)continue;
                    Need(half>Tol);
                    Hit(t);
                }
            }
            Need(hits.Count==0 || hits.Count==2);
            return hits.OrderBy(x=>x).ToArray();
        }

        // A full-length dovetail is an expanding interval in Y towards the
        // floor. Split the trapezoid where its sides cross the stock ends.
        static IEnumerable<Band> Taper(int site,SlotProfile p,Point start,Point u,double length){
            var baseLayer=p.Layers.First();var mouth=p.Layers.Last();
            double lo=baseLayer.Low,hi=mouth.High,y=mouth.Center.Y;
            double Width(double z)=>baseLayer.Width+(mouth.Width-baseLayer.Width)*(z-lo)/(hi-lo);
            double At(double w)=>lo+(hi-lo)*(w-baseLayer.Width)/(mouth.Width-baseLayer.Width);
            var levels=new List<double>{lo,hi};
            foreach(double at in new[]{start.Y,start.Y+u.Y*length}){
                double z=At(2*Math.Abs(at-y));
                if(z>lo+Tol && z<hi-Tol && !levels.Any(v=>Math.Abs(v-z)<Tol))levels.Add(z);
            }
            levels.Sort();
            double Clip(double x)=>Math.Max(0,Math.Min(length,x));
            double Side(double z,int sign)=>Clip((y-start.Y)/u.Y+sign*Width(z)/(2*Math.Abs(u.Y)));
            for(int i=1;i<levels.Count;i++){
                double a=levels[i-1],b=levels[i];
                if(Math.Abs(u.Y)<1e-10){
                    Need(Math.Abs(2*Math.Abs(start.Y-y)-mouth.Width)>Tol &&
                        Math.Abs(2*Math.Abs(start.Y-y)-baseLayer.Width)>Tol);
                    if(2*Math.Abs(start.Y-y)<Width((a+b)/2))yield return new Band(site,a,b,0,length,0,length);
                }else if(Side(a,1)-Side(a,-1)>Tol)
                    yield return new Band(site,a,b,Side(a,-1),Side(a,1),Side(b,-1),Side(b,1));
            }
        }

        // Wall depths are measured from the opening, band elevations from the rear.
        internal static Band[] AxialBands(int site,double t,BoreGeometry.Spec spec,double stock){
            bool rear=spec.Face==BoreGeometry.Side.Rear;
            IEnumerable<HoleProfile.Section> walls=spec.Steps;
            if(spec.Type==BoreGeometry.Kind.Taper)
                walls=new[]{new HoleProfile.Section(0,stock,spec.Outer,spec.Pilot)};
            if(spec.Type==BoreGeometry.Kind.Shoulder)
                walls=walls.Concat(new[]{new HoleProfile.Section(spec.Depth,spec.Depth+spec.TipHeight,spec.Pilot,0)});
            return walls.Select(w=>{
                double lo=rear?w.Start:stock-w.End,hi=rear?w.End:stock-w.Start;
                double lower=(rear?w.A:w.B)/2,upper=(rear?w.B:w.A)/2;
                return new Band(site,lo,hi,t-lower,t+lower,t-upper,t+upper);
            }).OrderBy(v=>v.Low).ToArray();
        }
        // Only a through pilot splits the material. Negative keys (~bore
        // index) cannot collide with slot depth references.
        void IncludeBores(LayeredPlate plate,Point u,List<Band> voids,List<(double Left,double Right)> gaps){
            var normal=new Point(-u.Y,u.X);
            for(int i=0;i<plate.Bores.Length;i++){
                var bore=plate.Bores[i];
                var spec=bore.Size;
                var c=new Point(bore.X,bore.Y)-Start;
                double t=c.Dot(u),offset=Math.Abs(c.Dot(normal));
                double Half(double diameter){
                    double radius=diameter/2;
                    Need(radius>Tol && Math.Abs(radius-offset)>Tol);
                    return offset>radius?0:Math.Sqrt((radius-offset)*(radius+offset));
                }
                void Add(double half,double low,double high){
                    if(half==0)return;
                    Need(t-half>Tol && t+half<Length-Tol);
                    voids.Add(new Band(~i,low,high,t-half,t+half,t-half,t+half));
                }
                if(spec.SectionOnly){
                    if(Half(spec.Outer)==0)continue;
                    var spans=AxialBands(~i,t,spec,plate.Thickness);
                    if(offset<1e-9)voids.AddRange(spans);
                    else{
                        // A cylindrical land has a straight chord. Never approximate
                        // an oblique intersection with a cone by a trapezoid.
                        Need(spec.Type==BoreGeometry.Kind.Stepped);
                        foreach(var band in spans)Add(Half(band.Right-band.Left),band.Low,band.High);
                    }
                    double opening=Half(spec.Pilot);
                    if(spec.Type!=BoreGeometry.Kind.Shoulder && opening>0)gaps.Add((t-opening,t+opening));
                    continue;
                }
                double pilot=Half(spec.Pilot);
                if(spec.Type==BoreGeometry.Kind.Blind){
                    bool back=spec.Face==BoreGeometry.Side.Rear;
                    Add(pilot,back?0:plate.Thickness-spec.Depth,back?spec.Depth:plate.Thickness);
                    if(spec.TipHeight>0 && pilot>0){
                        // Off-axis intersections are conics, not straight flanks.
                        Need(offset<1e-9);
                        double z=back?spec.Depth:plate.Thickness-spec.Depth;
                        voids.Add(back?new Band(~i,z,z+spec.TipHeight,t-pilot,t+pilot,t,t):
                            new Band(~i,z-spec.TipHeight,z,t,t,t-pilot,t+pilot));
                    }
                    continue; // The web keeps adjacent material connected.
                }
                if(spec.Type==BoreGeometry.Kind.Through)Add(pilot,0,plate.Thickness);
                else{
                    bool sink=spec.Type==BoreGeometry.Kind.Countersink;
                    Need((sink || spec.Type==BoreGeometry.Kind.Counterbore) && spec.Outer>spec.Pilot &&
                        (spec.Face==BoreGeometry.Side.Front || spec.Face==BoreGeometry.Side.Rear));
                    double outer=Half(spec.Outer);
                    bool rear=spec.Face==BoreGeometry.Side.Rear;
                    double z=rear?spec.Depth:plate.Thickness-spec.Depth;
                    Need(z>Tol && z<plate.Thickness-Tol);
                    if(sink){
                        if(outer==0)continue;
                        Need(offset<1e-9 && t-outer>Tol && t+outer<Length-Tol);
                        voids.Add(rear?new Band(~i,0,z,t-outer,t+outer,t-pilot,t+pilot):
                            new Band(~i,z,plate.Thickness,t-pilot,t+pilot,t-outer,t+outer));
                        Add(pilot,rear?z:0,rear?plate.Thickness:z);
                    }else{
                        Add(rear?outer:pilot,0,z);
                        Add(rear?pilot:outer,z,plate.Thickness);
                    }
                }
                if(pilot>0)gaps.Add((t-pilot,t+pilot));
            }
        }

        // Straight drill sections use plate-local XY. A non-axial cut
        // through a tip, a countersink, a conical shoulder or a full taper
        // gives a curved boundary.
        internal LayeredSections(double length,double thickness,double y,BoreGeometry[] bores,bool vertical=false){
            void Check(bool ok){
                if(!ok)throw new InvalidDataException("H32 孔剖面偏轴、相切或材料边界不明确。");
            }
            Check(length>Tol && thickness>Tol && bores!=null && bores.Length>0);
            Start=vertical?new Point(y,0):new Point(0,y);
            End=vertical?new Point(y,length):new Point(length,y);
            Length=length;
            var voids=new List<Band>();
            var targets=new List<int>();
            int islands=1;
            for(int i=0;i<bores.Length;i++){
                var b=bores[i];var s=b.Size;
                double t=vertical?b.Y:b.X,offset=Math.Abs((vertical?b.X:b.Y)-y);
                bool sink=s.Type==BoreGeometry.Kind.Countersink,stepped=s.Type==BoreGeometry.Kind.Stepped;
                bool counter=s.Type==BoreGeometry.Kind.Counterbore;
                bool taper=s.Type==BoreGeometry.Kind.Taper,shoulder=s.Type==BoreGeometry.Kind.Shoulder;
                double pilot=s.Pilot/2,r=Math.Max(pilot,s.Outer/2);
                Check(pilot>Tol && Point.Finite(r) && Point.Finite(offset) && Math.Abs(offset-r)>Tol);
                if(offset>r)continue;
                Check(sink || counter || stepped || taper || shoulder || (s.Outer==0 && (s.Type==BoreGeometry.Kind.Through || s.Type==BoreGeometry.Kind.Blind)));
                double half=Math.Sqrt((r-offset)*(r+offset)),a=t-half,d=t+half;
                Check(a>Tol && d<length-Tol && voids.All(v=>Math.Max(v.Right,v.TopRight)<a-Tol ||
                    Math.Min(v.Left,v.TopLeft)>d+Tol));
                if(s.Type==BoreGeometry.Kind.Through){
                    Check(s.TipHeight==0);
                    voids.Add(new Band(~i,0,thickness,a,d,a,d));islands++;continue;
                }
                bool rear=s.Face==BoreGeometry.Side.Rear;
                if(taper){
                    // One continuous flank from stock face to stock face.
                    // The larger rim is at local Z=0 only for a rear entry.
                    Check(offset<1e-9 && (rear || s.Face==BoreGeometry.Side.Front) &&
                        s.TipHeight==0 && r>pilot+Tol && Math.Abs(s.Depth-thickness)<1e-9);
                    voids.Add(rear?new Band(~i,0,thickness,a,d,t-pilot,t+pilot):
                        new Band(~i,0,thickness,t-pilot,t+pilot,a,d));
                    targets.Add(i);
                    islands++;
                    continue;
                }
                if(stepped){
                    // Every depth is measured from the same entry face. A
                    // through pilot divides the material once, not per land.
                    var steps=s.Steps;
                    Check(offset<1e-9 && (rear || s.Face==BoreGeometry.Side.Front) &&
                        s.TipHeight==0 && steps!=null && steps.Length>=3 &&
                        steps[0].A==s.Outer && steps[steps.Length-1].A==s.Pilot);
                    double previous=0,diameter=double.PositiveInfinity;
                    foreach(var step in steps){
                        Check(Math.Abs(step.Start-previous)<1e-9 && step.End-step.Start>Tol &&
                            step.End<=thickness+1e-9 && step.A==step.B && step.A>2*Tol &&
                            diameter-step.A>2*Tol);
                        double low=rear?step.Start:thickness-step.End;
                        double high=rear?step.End:thickness-step.Start;
                        double l=t-step.A/2,h=t+step.A/2;
                        voids.Add(new Band(~i,low,high,l,h,l,h));
                        previous=step.End;diameter=step.A;
                    }
                    Check(Math.Abs(previous-thickness)<1e-9);
                    targets.Add(i);
                    islands++;
                    continue;
                }
                Check((rear || s.Face==BoreGeometry.Side.Front) && s.Depth>Tol && s.TipHeight>=0 &&
                    s.Depth+s.TipHeight<thickness-Tol);
                double z=rear?s.Depth:thickness-s.Depth;
                if(shoulder){
                    // Depths start at the large opening. The shoulder narrows
                    // to the pilot, whereas only the drill tip meets the axis.
                    var chain=s.Steps;
                    Check(offset<1e-9 && r>pilot+Tol && s.TipHeight>Tol &&
                        chain!=null && chain.Length==3 && Math.Abs(chain[0].Start)<1e-9 &&
                        Math.Abs(chain[2].End-s.Depth)<1e-9);
                    double previous=0;
                    for(int j=0;j<3;j++){
                        var wall=chain[j];
                        Check(Math.Abs(wall.Start-previous)<1e-9 && wall.End-wall.Start>Tol &&
                            wall.A==(j==2?s.Pilot:s.Outer) && wall.B==(j==0?s.Outer:s.Pilot));
                        double low=rear?wall.Start:thickness-wall.End;
                        double high=rear?wall.End:thickness-wall.Start;
                        double lower=(rear?wall.A:wall.B)/2,upper=(rear?wall.B:wall.A)/2;
                        voids.Add(new Band(~i,low,high,t-lower,t+lower,t-upper,t+upper));
                        previous=wall.End;
                    }
                    a=t-pilot;d=t+pilot;
                }else if(sink || counter){
                    // Require the centre plane even when only the mouth is hit.
                    // Only the through pilot splits the stock. A cylindrical
                    // recess keeps its main-view callout without a section mark.
                    Check(offset<1e-9 && r>pilot+Tol && s.TipHeight==0);
                    double left=t-pilot,right=t+pilot;
                    double innerLeft=counter?a:left,innerRight=counter?d:right;
                    voids.Add(rear?new Band(~i,0,z,a,d,innerLeft,innerRight):
                        new Band(~i,z,thickness,innerLeft,innerRight,a,d));
                    voids.Add(new Band(~i,rear?z:0,rear?thickness:z,left,right,left,right));
                    if(sink)targets.Add(i);
                    islands++;
                    continue;
                }else voids.Add(new Band(~i,rear?0:z,rear?z:thickness,a,d,a,d));
                if(s.TipHeight==0)continue;
                Check(offset<1e-9);
                targets.Add(i);
                voids.Add(rear?new Band(~i,z,z+s.TipHeight,a,d,t,t):
                    new Band(~i,z-s.TipHeight,z,t,t,a,d));
            }
            Check(targets.Count>0);
            Targets=targets.ToArray();Sites=Array.Empty<int>();
            Voids=voids.OrderBy(v=>v.Left).ThenBy(v=>v.Low).ToArray();
            Crossings=Voids.Select(v=>v.Site).Distinct().ToArray();
            Area=Length*thickness-Voids.Sum(v=>v.Area);
            Faces=islands;
            Check(Area>Tol && Point.Finite(Area));
        }

        // A diametral plane through the validated common X axis. Keep the
        // smaller shaft end beside a relief as its own pair of removed strips.
        internal static LayeredSections Shaft(ShaftProfile p)=>new LayeredSections(p);
        LayeredSections(ShaftProfile p){
            Need(p!=null);
            double stock=p.Bands.Max(b=>b.Diameter);
            // Reserve 1.5 mm of printed width and 1 mm at each radial step.
            // On a shoulder the smaller neighbour governs the visible depth.
            for(int i=1;i<p.Bands.Length;i+=2){
                var groove=p.Bands[i];
                double land=Math.Min(p.Bands[i-1].Diameter,p.Bands[i+1].Diameter);
                double depth=(land-groove.Diameter)/2;
                MinimumShaftScale=Math.Max(MinimumShaftScale,Math.Max(1.5/groove.Width,1/depth));
            }
            Length=p.Length;
            Start=new Point(0,stock/2);
            End=new Point(Length,stock/2);
            var strips=new List<Band>();
            foreach(var b in p.Bands){
                double depth=(stock-b.Diameter)/2;
                if(depth<=Tol/2)continue;
                int site=strips.Count/2;
                strips.Add(new Band(site,0,depth,b.Start,b.End,b.Start,b.End));
                strips.Add(new Band(site,stock-depth,stock,b.Start,b.End,b.Start,b.End));
            }
            Voids=strips.ToArray();
            Sites=Enumerable.Range(0,Voids.Length/2).ToArray();
            Crossings=Sites.ToArray();
            Targets=Array.Empty<int>();
            Faces=1;
            Area=p.Bands.Sum(b=>b.Width*b.Diameter);
            Need(Area>Tol && Point.Finite(Area));
        }

        // G02/G03 are constant extrusions. Slice normal to X halfway between
        // the two validated end faces. Dimensions stay on the visible end.
        internal static LayeredSections Undercut(UndercutProfile p)=>new LayeredSections(p);
        LayeredSections(UndercutProfile p){
            Need(p!=null);
            double x=(p.X1-p.X0)/2,center=p.Center-p.Y0,thickness=p.Z1-p.Z0;
            Length=p.Y1-p.Y0;
            Start=new Point(x,0);
            End=new Point(x,Length);
            double floor=thickness-p.Depth,shoulder=thickness-p.NeckDepth;
            Band Widths(double low,double high,double lower,double upper)=>
                new Band(0,low,high,center-lower/2,center+lower/2,center-upper/2,center+upper/2);
            Voids=p.Tee?new[]{Widths(floor,shoulder,p.Bottom,p.Bottom),
                Widths(shoulder,thickness,p.Opening,p.Opening)}:
                new[]{Widths(floor,thickness,p.Bottom,p.Opening)};
            Sites=new[]{0};
            Crossings=new[]{0};
            Targets=Array.Empty<int>();
            Faces=1;
            Area=Length*thickness-Voids.Sum(b=>b.Area);
            Need(Area>Tol && Point.Finite(Area));
        }

        // The main view carries flat-bottom and counterbore notes, so these
        // sites are not dimension targets. A chord cannot prove their depth.
        internal static LayeredSections[] DrawingCuts(double width,double height,double thickness,
            BoreGeometry[] local,bool vertical){
            var cuts=DrillCuts(width,height,thickness,local,vertical);
            for(int i=0;i<local.Length;i++){
                var b=local[i];
                if(b.Size.Type!=BoreGeometry.Kind.Counterbore && b.Size.Type!=BoreGeometry.Kind.Blind)continue;
                if(!cuts.Any(c=>c.Crossings.Contains(~i) &&
                    Math.Abs(vertical?c.Start.X-b.X:c.Start.Y-b.Y)<1e-9))
                    throw new InvalidDataException($"H32 孔中心 X={b.X} Y={b.Y} 未被轴剖覆盖。");
            }
            return cuts;
        }

        internal static LayeredSections[] DrillCuts(double width,double height,double thickness,
            BoreGeometry[] local,bool vertical){
            var targets=local.Where(b=>b.Size.NeedsSection).ToArray();
            var cuts=targets.Select(b=>vertical?b.X:b.Y).Distinct().OrderBy(t=>t)
                .Select(t=>new LayeredSections(vertical?height:width,thickness,t,local,vertical)).ToArray();
            if(cuts.Length==0 || cuts.Length>26 || cuts.SelectMany(c=>c.Targets).Distinct().Count()!=targets.Length ||
                cuts.Sum(c=>c.Targets.Length)!=targets.Length)
                throw new InvalidDataException("H32 孔轴剖面覆盖不完整或重复。");
            return cuts;
        }

        LayeredSections(LayeredPlate plate,Point start,Point end,int[] targets){
            Start=start;End=end;Length=Norm(End-Start);
            Need(Length>Tol);
            var u=(End-Start)*(1/Length);
            var voids=new List<Band>();
            var gaps=new List<(double Left,double Right)>();
            for(int i=0;i<plate.Sites.Length;i++){
                var site=plate.Sites[i];
                if(site.Type==Kind.Dovetail){
                    voids.AddRange(Taper(i,site,Start,u,Length));
                    continue;
                }
                int count=0;
                double left=0,right=Length;
                foreach(var layer in site.Layers){
                    var hit=Chord(layer,Start,u,Length);
                    if(hit.Length==0)continue;
                    count++;
                    left=Math.Max(left,hit[0]);right=Math.Min(right,hit[1]);
                    voids.Add(new Band(i,layer.Low,layer.High,hit[0],hit[1],hit[0],hit[1]));
                }
                // The validated plate has disjoint site envelopes. Only a
                // continuous through path can separate two material islands.
                if((site.Type==Kind.Through || site.Type==Kind.Stepped) && count==site.Layers.Length){
                    Need(right-left>Tol);
                    gaps.Add((left,right));
                }
            }
            IncludeBores(plate,u,voids,gaps);
            Voids=voids.OrderBy(v=>v.Left).ThenBy(v=>v.Low).ToArray();
            Crossings=Voids.Select(v=>v.Site).Distinct().ToArray();
            Sites=Crossings.Where(i=>i>=0).ToArray();
            Targets=targets;
            MixedAxialBores=targets.Where(id=>id<0 && plate.Bores[~id].Size.NeedsSection)
                .Select(id=>~id).ToArray();
            Need(Targets.All(t=>Crossings.Contains(t)));
            Area=Length*plate.Thickness-Voids.Sum(v=>v.Area);
            Faces=1+gaps.Count(g=>g.Left>Tol && g.Right<Length-Tol);
            Need(Area>Tol && Point.Finite(Area));
        }
        internal static LayeredSections[] Read(LayeredPlate plate){
            var left=LayeredDepths.Read(plate).Where(d=>d.Type!=Kind.Dovetail).ToList();
            var cuts=new List<LayeredSections>();
            // A pilot chord or shoulder chord off the axis is useful context,
            // but cannot serve as the dimensioned section of that bore.
            var pending=Enumerable.Range(0,plate.Bores.Length)
                .Where(i=>plate.Bores[i].Size.SectionOnly ||
                    plate.Bores[i].Size.Type==BoreGeometry.Kind.Counterbore ||
                    plate.Bores[i].Size.Type==BoreGeometry.Kind.Countersink ||
                    plate.Bores[i].Size.Type==BoreGeometry.Kind.Blind).ToList();
            bool Axial(int i,Point a,Point b){
                var bore=plate.Bores[i];
                var u=b-a;
                var d=new Point(bore.X,bore.Y)-a;
                return Math.Abs(d.X*u.Y-d.Y*u.X)<1e-9*Norm(u);
            }
            while(left.Count>0){
                var first=left[0];
                var group=left.Where(d=>SameCut(first,d)).ToArray();
                left.RemoveAll(d=>SameCut(first,d));
                var ids=group.Select(g=>g.Site).Concat(pending.Where(i=>Axial(i,first.Start,first.End))
                    .Select(i=>~i)).ToArray();
                cuts.Add(new LayeredSections(plate,first.Start,first.End,ids));
                pending.RemoveAll(i=>ids.Contains(~i));
            }
            // Share the busiest row/column. If one direction grazes another
            // opening, the perpendicular trace may still be unambiguous.
            while(pending.Count>0){
                var bore=plate.Bores[pending[0]];
                var axes=new[]{
                    (A:new Point(0,bore.Y),B:new Point(plate.Width,bore.Y)),
                    (A:new Point(bore.X,0),B:new Point(bore.X,plate.Height))
                };
                LayeredSections extra=null;
                foreach(var axis in axes.OrderByDescending(a=>pending.Count(i=>Axial(i,a.A,a.B)))){
                    var ids=pending.Where(i=>Axial(i,axis.A,axis.B)).Select(i=>~i).ToArray();
                    try{extra=new LayeredSections(plate,axis.A,axis.B,ids);break;}
                    catch(InvalidDataException ex) when(ex.Message.StartsWith("G62 ",StringComparison.Ordinal)){}
                }
                if(extra==null)throw new InvalidDataException($"G62 H{pending[0]+1} 两个轴剖方向均与其他轮廓相切或无法确认。");
                cuts.Add(extra);
                pending.RemoveAll(i=>extra.Targets.Contains(~i));
            }
            return cuts.ToArray();
        }
    }
}
