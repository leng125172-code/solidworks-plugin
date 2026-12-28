using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Existing views and marks stay fixed. Reserve the complete printed section,
    // including depth rails at both ends and label space above and below.
    internal static class DrillLayout {
        const double EndPad=18,SidePad=12,RailPitch=6;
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

        internal static LayeredCutLayout[] Plan(LayeredSections[] cuts,double thickness,Footprint[] occupied,
            double w,double h,SheetZones zones,double gap){
            if(cuts==null || cuts.Length>26 || cuts.Any(c=>c==null || !Point.Finite(c.Length) || c.Length<=0) ||
                occupied==null || occupied.Any(p=>p==null) || !new[]{thickness,w,h,gap}.All(Point.Finite) ||
                thickness<=0 || w<=0 || h<=0 || gap<0 || zones!=null && !zones.Fits(w,h))return null;
            if(cuts.Length==0)return Array.Empty<LayeredCutLayout>();
            double clearance=Math.Max(5,gap);
            // Multiple stepped holes in one section have separate shoulder
            // depths at the ends, but diameter rails at different X can align.
            // A four-band blind shoulder needs three depth rails (including
            // remaining stock) and room for two diameters and two angles.
            var steps=cuts.Select(c=>c.Voids.GroupBy(b=>b.Site).Where(g=>g.Count()>=3)
                .Select(g=>g.OrderByDescending(b=>b.Right-b.Left).ToArray()).ToArray()).ToArray();
            var ends=steps.Select(groups=>EndPad+RailPitch*groups.Sum(g=>g.Length-1)).ToArray();
            // A full taper has one diameter rail on each side of the cut.
            var sides=steps.Select((groups,i)=>SidePad+RailPitch*groups.Select(g=>g.Length)
                .DefaultIfEmpty(cuts[i].Voids.Any(b=>b.FullTaper(thickness))?1:0).Max()).ToArray();
            var order=Enumerable.Range(0,cuts.Length).OrderByDescending(i=>cuts[i].Length+2*ends[i]).ToArray();
            bool Readable(double scale){
                if(thickness*scale<6 || cuts.Any(c=>c.Length*scale<30))return false;
                foreach(var group in steps.SelectMany(groups=>groups)){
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
                foreach(var b in cuts.SelectMany(c=>c.Voids)){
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
            LayeredCutLayout Find(int index,double scale,bool horizontal,List<Footprint> taken){
                double a=cuts[index].Length*scale+2*ends[index],b=thickness*scale+2*sides[index];
                double width=horizontal?a:b,height=horizontal?b:a;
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
            foreach(var scale in scales){
                if(!Readable(scale))continue;
                foreach(bool preferHorizontal in new[]{true,false}){
                    var plan=new LayeredCutLayout[cuts.Length];
                    var taken=new List<Footprint>(occupied);
                    foreach(int i in order){
                        var slot=Find(i,scale,preferHorizontal,taken)??
                            Find(i,scale,!preferHorizontal,taken);
                        if(slot==null)break;
                        plan[i]=slot;
                        taken.Add(slot.Box);
                    }
                    if(plan.All(p=>p!=null))return plan;
                    if(plan[order[0]]==null)break;
                }
            }
            return null;
        }
    }
}
