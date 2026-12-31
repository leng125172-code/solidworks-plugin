using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Existing views and marks stay fixed. Reserve the complete printed section,
    // including depth rails at both ends and label space above and below.
    internal static class DrillLayout {
        const double EndPad=18,SidePad=12,RailPitch=6;
        // Allocate in physical order, independently at each end. The hole
        // nearest an end gets its innermost lane even if COM enumerates it last.
        internal static int DepthCount(LayeredSections cut,int id)=>
            StepWitness.IsTaper(cut,id)?0:StepWitness.IsShoulder(cut,id)?3:
            StepWitness.IsStep(cut,id)?cut.Voids.Count(b=>b.Site==~id)-1:1;
        static double Axis(LayeredSections cut,int id){
            var b=cut.Voids.First(v=>v.Site==~id);
            return (b.Left+b.Right)/2;
        }
        static int LaneCount(LayeredSections cut,bool right)=>cut.Targets
            .Where(i=>(Axis(cut,i)>cut.Length/2)==right).Sum(i=>DepthCount(cut,i));
        internal static double Rail(LayeredSections cut,int id,int slot,double scale){
            if(!cut.Targets.Contains(id) || slot<0 || slot>=DepthCount(cut,id) || !(scale>0 && Point.Finite(scale)))
                throw new System.IO.InvalidDataException("H34 轴剖尺寸位置超出预留范围。");
            double x=Axis(cut,id);
            bool right=x>cut.Length/2;
            int prior=cut.Targets.Where(i=>right?Axis(cut,i)>x:Axis(cut,i)<x).Sum(i=>DepthCount(cut,i));
            double offset=RailPitch*(1+prior+slot);
            return right?cut.Length*scale+offset:-offset;
        }
        // A neighbouring extension line can cross an entire bank of rails.
        // Move the label past the stock face without changing its rail. Both
        // distances and spacing are physical millimetres on the paper.
        internal static Point[] EndLabels(LayeredSections cut,int id,LayeredDepthAxis axis,
            double rail,double thickness,double scale,bool bottom){
            if(LaneCount(cut,Axis(cut,id)>cut.Length/2)<2)return Array.Empty<Point>();
            return new[]{6d,10,14}.Select(distance=>
                axis.Paper(rail,bottom?-distance/scale:thickness+distance/scale)).ToArray();
        }
        static IEnumerable<double> Centers(double extent,double size,bool x,SheetZones zones,double clearance){
            double low=clearance+size/2,high=extent-low;
            if(high<low)yield break;
            // Include both extrema and the template edges even on a coarse grid.
            var edges=zones?.Centres(x,size,clearance)??Array.Empty<double>();
            int steps=(int)Math.Min(160,Math.Ceiling((high-low)/2.5));
            var grid=Enumerable.Range(0,steps+1).Select(i=>low+(high-low)*i/Math.Max(1,steps));
            foreach(double c in grid.Concat(edges).Where(v=>v>=low && v<=high).Distinct().OrderBy(v=>v))
                yield return c;
        }

        internal static bool NeedsRear(BoreGeometry[] bores)=>bores!=null &&
            bores.Any(b=>b.Size.NeedsSection) && bores.Any(b=>b.Size.Face==BoreGeometry.Side.Rear);

        internal static LayeredCutLayout Rear(double width,double height,Footprint[] occupied,
            double w,double h,SheetZones zones,double gap){
            double distance=Math.Max(5,gap);
            foreach(double ratio in new[]{1d,.75,.5,.4,1d/3}){
                if(Math.Min(width,height)*ratio<30)continue;
                double rw=width*ratio+6,rh=height*ratio+6;
                var xs=Centers(w,rw,true,zones,distance).Reverse().ToArray();
                foreach(double y in Centers(h,rh,false,zones,distance).Reverse())
                foreach(double x in xs){
                    var center=new Point(x,y);
                    var box=new Footprint(center,rw,rh,0);
                    if(box.Inside(w,h,distance) && zones?.Conflict(new[]{box},distance)==null &&
                       !occupied.Any(o=>o.Conflicts(box,distance)))
                        return new LayeredCutLayout(center,ratio,true,box);
                }
            }
            return null;
        }

        static LayeredSections.Band[][] Steps(LayeredSections c)=>c.Voids.GroupBy(b=>b.Site).Where(g=>g.Count()>=3)
            .Select(g=>g.OrderByDescending(b=>b.Right-b.Left).ToArray()).ToArray();

        internal static bool Printable(LayeredSections cut,double thickness,double scale){
            if(!Point.Finite(scale) || !Point.Finite(thickness))return false;
            if(thickness*scale<6 || cut.Length*scale<30 || scale<cut.MinimumShaftScale)return false;
            foreach(var group in Steps(cut)){
                double previous=double.PositiveInfinity;
                foreach(var band in group){
                    // Compare straight lands only. Both cones are checked
                    // independently below, including a zero-width apex.
                    if(band.Left!=band.TopLeft || band.Right!=band.TopRight)continue;
                    double diameter=band.Right-band.Left;
                    if((band.High-band.Low)*scale<1 || diameter*scale<3 ||
                        (previous-diameter)*scale/2<1)return false;
                    previous=diameter;
                }
            }
            foreach(var b in cut.Voids){
                double low=b.Right-b.Left,high=b.TopRight-b.TopLeft;
                if(b.Left==b.TopLeft && b.Right==b.TopRight)continue;
                double depth=b.High-b.Low;
                if(depth*scale<1 || Math.Max(low,high)*scale<3)return false;
                if(low==0 || high==0){
                    if((low==0?b.Low:thickness-b.High)*scale<.5)return false;
                }else{
                    // Countersinks and conical shoulders leave a pilot.
                    if(Math.Min(low,high)*scale<3 || Math.Abs(low-high)*scale/2<1 ||
                        (!b.FullTaper(thickness) && (thickness-depth)*scale<1))return false;
                }
            }
            return true;
        }

        internal static LayeredCutLayout[] Plan(LayeredSections[] cuts,double thickness,Footprint[] occupied,
            double w,double h,SheetZones zones,double gap,LayeredCutLayout[] pinned=null,Func<LayeredCutLayout[],bool> fitsRear=null){
            if(cuts==null || cuts.Length>26 || cuts.Any(c=>c==null || !Point.Finite(c.Length) || c.Length<=0) ||
                occupied==null || occupied.Any(p=>p==null) || !new[]{thickness,w,h,gap}.All(Point.Finite) ||
                thickness<=0 || w<=0 || h<=0 || gap<0 || zones!=null && !zones.Fits(w,h))return null;
            if(pinned!=null && pinned.Length!=cuts.Length)return null;
            if(cuts.Length==0)return Array.Empty<LayeredCutLayout>();
            double clearance=Math.Max(5,gap);
            // Multiple stepped holes in one section have separate shoulder
            // depths at the ends, but diameter rails at different X can align.
            // A four-band blind shoulder needs three depth rails (including
            // remaining stock) and room for two diameters and two angles.
            var steps=cuts.Select(Steps).ToArray();
            var ends=steps.Select((groups,i)=>Math.Max(EndPad+RailPitch*groups.Sum(g=>g.Length-1),
                6+RailPitch*Math.Max(LaneCount(cuts[i],false),LaneCount(cuts[i],true)))).ToArray();
            // A full taper has one diameter rail on each side of the cut.
            var sides=steps.Select((groups,i)=>SidePad+RailPitch*groups.Select(g=>g.Length)
                .DefaultIfEmpty(cuts[i].Voids.Any(b=>b.FullTaper(thickness))?1:0).Max()).ToArray();
            (double Width,double Height) Size(int index,double scale,bool horizontal){
                double a=cuts[index].Length*scale+2*ends[index],b=thickness*scale+2*sides[index];
                return horizontal?(a,b):(b,a);
            }
            var saved=new LayeredCutLayout[cuts.Length];
            var fixedBoxes=new List<Footprint>(occupied);
            var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<cuts.Length;i++){
                var old=pinned?[i];
                if(old==null)continue;
                if(string.IsNullOrWhiteSpace(old.ExistingLabel) || !labels.Add(old.ExistingLabel.Trim()) ||
                    !Printable(cuts[i],thickness,old.Scale))return null;
                // Reserve space for missing native marks as well as the measured existing marks.
                var (width,height)=Size(i,old.Scale,old.Horizontal);
                var box=new Footprint(old.Center,width,height,0);
                fixedBoxes.Add(box);
                saved[i]=new LayeredCutLayout(old.Center,old.Scale,old.Horizontal,box,old.ExistingLabel);
            }
            var order=Enumerable.Range(0,cuts.Length).Where(i=>saved[i]==null)
                .OrderByDescending(i=>cuts[i].Length+2*ends[i]).ToArray();
            if(order.Length==0)return fitsRear==null || fitsRear(saved)?saved:null;
            bool Readable(double scale)=>order.All(i=>Printable(cuts[i],thickness,scale));
            LayeredCutLayout Find(int index,double scale,bool horizontal,List<Footprint> taken){
                var (width,height)=Size(index,scale,horizontal);
                if(width+2*clearance>w || height+2*clearance>h)return null;
                var xs=Centers(w,width,true,zones,clearance).ToArray();
                foreach(double y in Centers(h,height,false,zones,clearance))
                    foreach(double x in xs){
                        var center=new Point(x,y);
                        var box=new Footprint(center,width,height,0);
                        if(!box.Inside(w,h,clearance) || zones?.Conflict(new[]{box},clearance)!=null ||
                            taken.Exists(p=>p.Conflicts(box,clearance)))continue;
                        return new LayeredCutLayout(center,scale,horizontal,box);
                    }
                return null;
            }
            // Enlarge only when a full-size section would hide the tip or web.
            var scales=Readable(1)?new[]{1d,.5,.4,1d/3,.25}:new[]{2d,5};
            if(Readable(1) && (cuts.Length>=3 || order.Any(i=>cuts[i].MinimumShaftScale>0)))
                scales=new[]{1d,.75,2d/3,.5,.4,1d/3,.25};
            foreach(var scale in scales){
                // A shallow taper may require 1:1 even when the other rows can shrink.
                double Ratio(int i)=>Printable(cuts[i],thickness,scale)?scale:1;
                if(!Readable(scale) && !(scale<1 && Readable(1) && cuts.Length>=3 &&
                    order.Any(i=>Ratio(i)<1)))continue;
                // A long first cut may consume the only band tall enough for
                // the last short cut above it. Also try the next-longest first.
                foreach(var sequence in order.Length>=3?new[]{order,new[]{order[1],order[0]}.Concat(order.Skip(2)).ToArray()}:new[]{order})
                foreach(bool preferHorizontal in new[]{true,false}){
                    var plan=saved.ToArray();
                    var taken=new List<Footprint>(fixedBoxes);
                    foreach(int i in sequence){
                        var slot=Find(i,Ratio(i),preferHorizontal,taken)??
                            Find(i,Ratio(i),!preferHorizontal,taken);
                        if(slot==null)break;
                        plan[i]=slot;
                        taken.Add(slot.Box);
                    }
                    if(plan.All(p=>p!=null) && (fitsRear==null || fitsRear(plan)))return plan;
                    if(plan[sequence[0]]==null)break;
                }
            }
            return null;
        }
    }
}
