using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Existing views and marks stay fixed. Reserve the complete printed section,
    // including depth rails at both ends and label space above and below.
    internal static class DrillLayout {
        const double EndPad=18,SidePad=12;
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
            var order=Enumerable.Range(0,cuts.Length).OrderByDescending(i=>cuts[i].Length).ToArray();
            bool Readable(double scale){
                if(thickness*scale<6 || cuts.Any(c=>c.Length*scale<30))return false;
                foreach(var b in cuts.SelectMany(c=>c.Voids)){
                    double low=b.Right-b.Left,high=b.TopRight-b.TopLeft;
                    if(b.Left==b.TopLeft && b.Right==b.TopRight)continue;
                    double depth=b.High-b.Low;
                    if(depth*scale<1 || Math.Max(low,high)*scale<3)return false;
                    if(low==0 || high==0){
                        if((low==0?b.Low:thickness-b.High)*scale<.5)return false;
                    }else{
                        // The narrower end is the pilot. Keep the cylindrical
                        // length and each sloping flank legible on paper.
                        if(Math.Min(low,high)*scale<3 || Math.Abs(low-high)*scale/2<1 ||
                            (thickness-depth)*scale<1)return false;
                    }
                }
                return true;
            }
            LayeredCutLayout Find(double length,double scale,bool horizontal,List<Footprint> taken){
                double a=length*scale+2*EndPad,b=thickness*scale+2*SidePad;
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
                        var slot=Find(cuts[i].Length,scale,preferHorizontal,taken)??
                            Find(cuts[i].Length,scale,!preferHorizontal,taken);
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
