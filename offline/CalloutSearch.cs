using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Main view, looking along Z. Each projected bore protects its widest
    // visible or hidden rim, including the rear recess and thread major circle.
    internal sealed class PlateRims {
        readonly (BoreGeometry Bore,Footprint Center,double Radius)[] rims;
        readonly Point origin;
        internal readonly double Scale;
        internal Point Center(BoreGeometry b)=>origin+new Point(b.X,b.Y)*Scale;
        internal PlateRims(IEnumerable<BoreGeometry> holes,double[] transform){
            if(transform==null || transform.Length<13 || !transform.Take(13).All(Point.Finite) ||
               transform[12]<=0 || new[]{0,4,8}.Any(i=>Math.Abs(transform[i]-1)>1e-8))
                throw new System.IO.InvalidDataException("H48 请核对主视孔口投影方向与比例。");
            origin=new Point(transform[9]*1000,transform[10]*1000);
            Scale=transform[12];
            rims=holes.Select(b=>{
                var center=Center(b);
                double diameter=Math.Max(b.Size.Pilot,Math.Max(b.Size.Outer,b.Size.Nominal));
                return (b,new Footprint(center,0,0,0),diameter*Scale/2);
            }).ToArray();
        }
        // Choose the point on the *outer* circle facing the actual elbow.
        // A point on the pilot or on the back of the circle is not equivalent.
        internal Point? UpperTip(BoreGeometry b,Point elbow){
            if(!CalloutSearch.FrontCompound(b.Size))return null;
            var center=Center(b);
            var direction=elbow-center;
            double distance=Math.Sqrt(direction.Dot(direction)),radius=b.Size.Outer*Scale/2;
            if(!Point.Finite(distance) || distance<=radius || direction.Y<=0)return null;
            return center+direction*(radius/distance);
        }
        // Keep the original radial pick. A fresh sheet can quantize a bend
        // differently from a reopened one. Probe only nearby positions on
        // that ray, before the regular clearance and printed-vector checks.
        internal IEnumerable<Point> BendTargets(BoreGeometry bore,Point landing){
            if(!UpperTip(bore,landing).HasValue)yield break;
            var axis=Center(bore);
            var direction=landing-axis;
            double length=Math.Sqrt(direction.Dot(direction));
            yield return landing;
            foreach(double step in new[]{-.5,.5,-1.25,1.25,-2.5,2.5}){
                if(length+step<=bore.Size.Outer*Scale/2)continue;
                yield return landing+direction*(step/length);
            }
        }
        // Select4 with a drawing view uses the paper point to locate the
        // leader on the selected circle. Entity validation stays in model XYZ.
        internal double[] UpperPick(BoreGeometry bore,Point landing){
            var target=UpperTip(bore,landing);
            if(!target.HasValue)return null;
            return new[]{target.Value.X*.001,target.Value.Y*.001,0d};
        }
        internal static bool PickMatches(double[] request,double[] readback)=>
            request?.Length==3 && readback?.Length>=3 && Enumerable.Range(0,3).All(i=>
                Math.Abs(request[i]-readback[i])<1e-8);
        internal bool OnRim(BoreGeometry b,Point tip){
            var delta=tip-Center(b);
            return CalloutSearch.FrontCompound(b.Size) &&
                Math.Abs(Math.Sqrt(delta.Dot(delta))-b.Size.Outer*Scale/2)<.08;
        }
        // SW 2021 linked notes can report the text end first. Accept only
        // a unique endpoint on this opening. Never snap to the nearest hole.
        internal bool Leader(BoreGeometry b,double[] xyz,out Point tip,out Point adjacent,out double z){
            tip=adjacent=default(Point);
            z=0;
            if(xyz==null || xyz.Length<6 || xyz.Length%3!=0 || !xyz.All(Point.Finite))return false;
            Point At(int k)=>new Point(xyz[k]*1000,xyz[k+1]*1000);
            int last=xyz.Length-3;
            bool firstOn=OnRim(b,At(0));
            if(firstOn==OnRim(b,At(last)))return false;
            int at=firstOn?0:last;
            tip=At(at);
            adjacent=At(firstOn?3:last-3);
            z=xyz[at+2];
            return true;
        }
        // Match the independent PDF check's 0.25 mm paper clearance.
        // Exempt only the physical axis the callout is attached to.
        internal BoreGeometry Hit(double x,double y,IList<Footprint> lines){
            foreach(var rim in rims){
                if(rim.Bore.X==x && rim.Bore.Y==y)continue;
                foreach(var line in lines)
                    if(line.Conflicts(rim.Center,rim.Radius+.25))return rim.Bore;
            }
            return null;
        }
    }

    // Only predict the translation of the text. SOLIDWORKS can change the
    // leader and flip the text, so every shortlisted move still needs a rebuild.
    internal static class CalloutSearch {
        // INote.GetExtent can include the diagonal leader. Keep the full
        // envelope unless its lower right corner is verified as the arrow.
        internal static Footprint NoteBounds(double[] box){
            if(box==null || box.Length!=6 || !box.All(Point.Finite))return null;
            var w=(box[3]-box[0])*1000;
            var h=(box[4]-box[1])*1000;
            var x=(box[0]+box[3])*500;
            var y=(box[1]+box[4])*500;
            if(w<=0 || h<=0 || !Point.Finite(w) || !Point.Finite(h) ||
                !Point.Finite(x) || !Point.Finite(y))return null;
            return new Footprint(new Point(x,y),w,h,0);
        }

        // Native line records are in metres. A horizontal stroke inside a
        // diameter or counterbore symbol is not a leader. Require a unique
        // horizontal edge connected to the diagonal at its endpoint.
        internal static bool TryShelf(IEnumerable<double[]> lines,out Point left,out Point right){
            left=right=default;
            if(lines==null)return false;
            var horizontals=new List<(Point a,Point b)>();
            var ends=new List<Point>();
            foreach(var l in lines){
                if(l==null || l.Length!=10 || !l.All(Point.Finite) || l.Skip(4).Any(x=>Math.Abs(x)>1e6))return false;
                var a=new Point(l[4]*1000,l[5]*1000);
                var b=new Point(l[7]*1000,l[8]*1000);
                if(Math.Abs(a.Y-b.Y)<.05){
                    if(Math.Abs(a.X-b.X)>3)horizontals.Add(a.X<b.X?(a,b):(b,a));
                }else if(Math.Abs(a.X-b.X)>.05 && (a-b).Dot(a-b)>25){
                    ends.Add(a);ends.Add(b);
                }
            }
            bool Touch(Point p)=>ends.Any(e=>(p-e).Dot(p-e)<.01);
            var shelves=horizontals.Where(h=>Touch(h.a)!=Touch(h.b)).ToArray();
            if(shelves.Length!=1)return false;
            (left,right)=shelves[0];
            return true;
        }

        // DisplayData returns font anchors, not the lower edges of the ink.
        // Use the leaderless single-line note as the independent reference
        // for both equal-height rows. Never fit the correction to the shelf.
        internal static bool NativeRows(Point left,Point right,(Point Origin,double Height)[] rows,
                                        double bottom,double top){
            if(rows==null || rows.Length<2 || !Point.Finite(bottom) || !Point.Finite(top))return false;
            double h=rows[1].Height;
            if(!(h>0 && top-bottom>=h && top-bottom<2*h) ||
               rows.Any(t=>!(Math.Abs(t.Height-h)<.001)))return false;
            double correction=(top+bottom-h)/2-rows[1].Origin.Y;
            if(!(Math.Abs(correction)<h/2))return false;
            var aligned=rows.Select(t=>(new Point(t.Origin.X,t.Origin.Y+correction),t.Height)).ToArray();
            return aligned.Skip(1).All(t=>t.Item1.Y>=bottom-.001 && t.Item1.Y+h<=top+.001) &&
                Straddles(left,right,aligned);
        }

        // Origins here are already normalized to the bottom of each text row.
        internal static bool Straddles(Point left,Point right,(Point Origin,double Height)[] rows){
            if(rows==null || rows.Length<2)return false;
            double y=(left.Y+right.Y)/2;
            for(int i=0;i<rows.Length;i++){
                var (origin,h)=rows[i];
                double distance=(origin.Y+h/2-y)*(i==0?1:-1);
                if(!(origin.X>=left.X-.3 && origin.X<right.X && Point.Finite(h) && h>0 &&
                    Math.Abs(distance-2.5)<1))return false;
            }
            return true;
        }

        internal static Footprint LinkedText(Footprint box,double[] leader,
            (Point Origin,double Height)[] text,out Footprint diagonal,
            double[] lowerExtent=null,IEnumerable<double[]> lines=null){
            diagonal=null;
            if(box==null || leader==null || leader.Length<6 || leader.Length%3!=0 ||
                !leader.All(Point.Finite) || text==null || text.Length<2 ||
                text.Any(t=>!Point.Finite(t.Height) || t.Height<=0))return box;
            double left=box.Low(true),right=box.High(true),bottom=box.Low(false),top=box.High(false);
            double h=text.Max(t=>t.Height);
            Point At(int k)=>new Point(leader[k]*1000,leader[k+1]*1000);
            bool Arrow(Point p)=>Math.Abs(p.X-right)<.5 && Math.Abs(p.Y-bottom)<.5;
            int end=leader.Length-3;
            if(Arrow(At(0))==Arrow(At(end)))return box;
            int tip=Arrow(At(0))?0:end;
            var head=At(tip);
            var bend=At(tip==0?3:end-3);
            // Only a left-hand, two-row shelf with text on both sides of
            // the bend height. No part of the shelf can point back at the tip.
            if(bend.X<=left || bend.X+2*h>=right || bend.Y<=bottom+h || bend.Y>=top ||
                text.Any(t=>t.Origin.X<left-.5 || t.Origin.X>bend.X || t.Origin.Y<bottom-.5 || t.Origin.Y>top+.5) ||
                !text.Any(t=>t.Origin.Y<bend.Y))return box;
            if(lowerExtent==null){
                if(!text.Any(t=>t.Origin.Y>bend.Y))return box;
            }else{
                // A font anchor can lie below the shelf even for the top row.
                // Only split off the diagonal on independent evidence of the
                // native shelf and both calibrated rows. Retain the full lower
                // extent and the original raw margins in the protected area.
                var lower=NoteBounds(lowerExtent);
                if(lower==null || !TryShelf(lines,out var a,out var b) ||
                    (bend-b).Dot(bend-b)>.01 || a.X<left-.5 ||
                    lower.Low(true)<a.X-.3 || lower.High(true)>b.X+.3 ||
                    !NativeRows(a,b,text,lower.Low(false),lower.High(false)))return box;
            }
            for(int k=0;k<=end;k+=3)if(k!=tip && At(k).X>bend.X+.01)return box;
            // Retain both rows, their gap, a full character beyond the
            // shoulder and at least the reflected upper half of the block.
            double low=Math.Max(bottom,Math.Min(2*bend.Y-top,text.Min(t=>t.Origin.Y-t.Height)));
            if(lowerExtent!=null)low=Math.Min(low,lowerExtent[1]*1000);
            double high=bend.X+h;
            diagonal=Footprint.Segment(head,bend);
            return new Footprint(new Point((left+high)/2,(low+top)/2),high-left,top-low,0);
        }

        // Seed a small number of separate rows in paper millimeters. For
        // larger sets the placement search picks a clear row after rebuild.
        internal static double RowOffsetMm(int index)=>12*Math.Min(index,2);

        internal static bool FrontCompound(BoreGeometry.Spec s)=>
            s.Face==BoreGeometry.Side.Front && BoreGeometry.BoundCompound(s);

        // A row in the lower left has the X ordinate witnesses directly
        // beneath it. Route toward the open margin above the row, increasing
        // lift with X so the more distant leaders pass over the nearer rims.
        // Model coordinates and paper clearances are both expressed in mm.
        internal static bool LiftLeftRow(IGrouping<BoreGeometry.Spec,BoreGeometry>[] groups,
            double midX,double midY,double top,double scale){
            if(groups.Length<2 || !Point.Finite(scale) || !(scale>0))return false;
            var first=groups[0].First();
            if(first.Y>=midY || (top-first.Y)*scale<LeftLiftMm(groups.Length-1)+6)return false;
            bool CanLift(BoreGeometry.Spec s){
                if(s.Compound)return FrontCompound(s);
                // A two-line blind tap still shares the X witnesses with its
                // through neighbours. Keep its shelf above the axis as well.
                if(s.Type==BoreGeometry.Kind.Blind)
                    return s.Face==BoreGeometry.Side.Front && BoreGeometry.BoundTap(s);
                return s.Type==BoreGeometry.Kind.Through && s.Face==BoreGeometry.Side.Both &&
                    (s.Purpose==HoleDesign.Use.Plain || BoreGeometry.BoundTap(s));
            }
            return groups.All(g=>g.Count()==1 && CanLift(g.Key) &&
                g.First().Y==first.Y && g.First().X<midX);
        }
        internal static double LeftLiftMm(int rank)=>12*(rank+1);
        // A linked two-line note has its elbow below the insertion point.
        // Spread the entire row proportionally so an ordinary neighbour
        // cannot swap order. Keep the same six millimetres of top clearance.
        internal static double ShelfMm(int rank,int count,bool hasCompound,double available){
            if(!hasCompound)return LeftLiftMm(rank);
            return Math.Max(12,Math.Min(24,(available-6)/count))*(rank+1);
        }

        // SW includes the diameter chord through the attached edge in
        // GetLineAtIndex3. It straddles the centre even for a rising leader.
        // A verified front compound callout attaches to the entry rim.
        // Other lifted rows still attach to the pilot circle.
        internal static bool FallsBelowRow(IList<Footprint> lines,Point axis,BoreGeometry.Spec s,double scale)=>
            FallsBelowRow(lines,axis,(FrontCompound(s)?s.Outer:s.Pilot)*scale/2);
        internal static bool FallsBelowRow(IList<Footprint> lines,Point axis,double rimRadius)=>
            lines.Any(l=>BelowRow(l,axis,rimRadius));
        internal static bool BelowRow(Footprint l,Point axis,double rimRadius)=>
            l.Low(false)<axis.Y-.01 && !l.SegmentInside(axis,rimRadius+.01);

        // Text extents on paper can exceed the nominal CAD height. Keep
        // a half-height gutter between adjacent single-row through notes.
        internal static bool CrowdedRows(IList<Footprint> a,IList<Footprint> b,double gap){
            foreach(var x in a)foreach(var y in b){
                if(x.Low(true)>y.High(true)+gap || y.Low(true)>x.High(true)+gap)continue;
                double height=Math.Max(x.High(false)-x.Low(false),y.High(false)-y.Low(false));
                if(Math.Max(x.Low(false)-y.High(false),y.Low(false)-x.High(false))<
                   Math.Max(gap,height*.5)-1e-8)return true;
            }
            return false;
        }

        // Find a free vertical interval before moving by a full 6 mm row.
        // Use whole text boxes and only obstacles that span their X range.
        // The CAD solver still has to validate the actual rerouted leader.
        internal static IEnumerable<Point> TightRows(IList<Footprint> text,Footprint[] marks,double gap){
            if(text.Count==0 || gap<0 || !Point.Finite(gap))yield break;
            const double limit=5.95;
            double padding=gap+.1;
            var edges=new SortedSet<double>{-limit,limit};
            foreach(var t in text)
                foreach(var m in marks){
                    if(m.Low(true)>t.High(true)+padding || m.High(true)<t.Low(true)-padding)continue;
                    double up=m.High(false)+padding-t.Low(false);
                    double down=m.Low(false)-padding-t.High(false);
                    if(Math.Abs(up)<limit)edges.Add(up);
                    if(Math.Abs(down)<limit)edges.Add(down);
                }
            var middle=edges.Zip(edges.Skip(1),(a,b)=>(a+b)*.5);
            var candidates=edges.Concat(middle).Concat(new[]{1d,-1,2,-2,3,-3,4,-4,5,-5})
                .Where(y=>Math.Abs(y)>.05).Distinct().OrderBy(Math.Abs).ThenByDescending(y=>y);
            var chosen=new List<double>();
            foreach(double y in candidates){
                if(chosen.Any(v=>Math.Abs(v-y)<.45))continue;
                var delta=new Point(0,y);
                if(text.Any(t=>marks.Any(m=>m.Conflicts(t.Translate(delta),gap))))continue;
                chosen.Add(y);
                yield return delta;
                if(chosen.Count==6)yield break;
            }
        }
        internal static IEnumerable<Point> Alternatives(IList<Footprint> text,Footprint[] views,
            Footprint[] marks,SheetZones zones,double w,double h,double gap){
            if(text.Count==0 || !Point.Finite(w) || !Point.Finite(h) || !Point.Finite(gap) ||
                w<=0 || h<=0 || gap<0 || (zones!=null && !zones.Fits(w,h)))yield break;
            double[] Axis(bool x){
                double lo=text.Min(t=>t.Low(x)),hi=text.Max(t=>t.High(x)),edge=x?w:h;
                double margin=gap+.15;
                var shifts=new List<double>{0,margin-lo,edge-margin-hi};
                foreach(var box in views){
                    shifts.Add(box.Low(x)-margin-hi);
                    shifts.Add(box.High(x)+margin-lo);
                }
                if(zones!=null)foreach(var center in zones.Centres(x,hi-lo,gap))
                    shifts.Add(center-(lo+hi)/2);
                for(int i=1;i<=15;i++){shifts.Add(i*3);shifts.Add(-i*3);}
                return shifts.Where(d=>lo+d>=gap && hi+d<=edge-gap && Math.Abs(d)<=90)
                    .Distinct().ToArray();
            }
            var xs=Axis(true);var ys=Axis(false);
            var ordered=from x in xs from y in ys
                let dist=x*x+y*y
                where dist>1e-6 && dist<=90*90 &&
                    !((x==0 || y==0) && Math.Abs(x+y)<=30 && (x+y)%6==0)
                orderby dist, x, y select new Point(x,y);
            var chosen=new List<Point>();
            foreach(var delta in ordered){
                if(chosen.Any(p=>(delta-p).Dot(delta-p)<16))continue;
                var moved=text.Select(t=>t.Translate(delta)).ToArray();
                if(zones?.Conflict(moved,gap)!=null ||
                    moved.Any(t=>!t.Inside(w,h,gap) || views.Any(v=>v.Conflicts(t,gap)) ||
                        marks.Any(m=>m.Conflicts(t,gap))))continue;
                chosen.Add(delta);
                yield return delta;
                if(chosen.Count==12)yield break;
            }
        }
    }
}
