using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Plan only the supplementary sections. All existing view centre points
    // and all clearance dimensions are in sheet mm. Horizontal describes
    // the long (in-plane) section axis, including after a quarter turn.
    internal sealed class LayeredCutLayout {
        internal readonly Point Center;
        internal readonly double Scale;
        internal readonly Footprint Box;
        internal readonly bool Horizontal;

        internal readonly string ExistingLabel;
        internal static LayeredCutLayout Pinned(Point center,double scale,bool horizontal,string label)=>
            new LayeredCutLayout(center,scale,horizontal,default(Footprint),label);

        const double Gap=5.1;
        const double Border=3;
        readonly struct Rect {
            internal readonly double Left,Right,Bottom,Top;
            internal Point Center=>new Point((Left+Right)/2,(Bottom+Top)/2);
            internal Footprint Box=>new Footprint(Center,Right-Left,Top-Bottom,0);
            internal Rect(Point p,double width,double height){
                Left=p.X-width/2;Right=p.X+width/2;
                Bottom=p.Y-height/2;Top=p.Y+height/2;
            }
            internal bool Intersects(Rect other)=>Left<other.Right+Gap && Right>other.Left-Gap &&
                Bottom<other.Top+Gap && Top>other.Bottom-Gap;
        }

        internal LayeredCutLayout(Point center,double scale,bool horizontal,Footprint box,string label=null){
            ExistingLabel=label;
            Center=center;Scale=scale;Horizontal=horizontal;Box=box;
        }
        LayeredCutLayout(Rect rect,double scale,bool horizontal)
            :this(rect.Center,scale,horizontal,rect.Box){}

        internal static LayeredCutLayout[] Plan(LayeredPlate plate,LayeredSheet layout,
                                                 double w,double h,SheetZones zones,LayeredCutLayout[] pinned=null){
            if(plate==null || layout==null || zones==null || !zones.Fits(w,h) ||
               plate.NeedsBack && layout.RearScale<=0)return null;
            double x=plate.Width,y=plate.Height,z=plate.Thickness,k=layout.Scale;
            // Mirror LayeredSheet's view reservations, including dimension rails.
            var fixedViews=new List<Rect>{
                new Rect(layout.Main,x*k+46,y*k+48),
                new Rect(layout.Side,z*k+22,y*k+42),
                new Rect(layout.Iso,(x+z)/Math.Sqrt(2)*layout.IsoScale+6,
                    (x+z+2*y)/Math.Sqrt(6)*layout.IsoScale+6)
            };
            if(layout.RearScale>0)fixedViews.Add(new Rect(layout.Rear,x*layout.RearScale+32,y*layout.RearScale+32));
            bool Fits(Footprint box)=>box.Inside(w,h,Border) && zones.Conflict(new[]{box},Border)==null;
            for(int i=0;i<fixedViews.Count;i++){
                var view=fixedViews[i].Box;
                if(!Fits(view) || fixedViews.Take(i).Any(r=>view.Conflicts(r.Box,5)))return null;
            }
            var sections=LayeredSections.Read(plate);
            if(pinned!=null && pinned.Length!=sections.Length)return null;
            if(sections.Length==0)return Array.Empty<LayeredCutLayout>();
            // The cut chord can be shorter than the projection of the stock
            // beyond it. Reserve the union of the projected stock corners.
            var spans=sections.Select(c=>{
                var d=c.End-c.Start;
                return (x*Math.Abs(d.X)+y*Math.Abs(d.Y))/c.Length;
            }).ToArray();
            // Two included angles extend 26 mm beyond the entrance.
            // Reserve both sides for opposing machining directions.
            double Across(int i,double scale){
                var cut=sections[i];
                double margin=7;
                foreach(int id in cut.MixedAxialBores){
                    if(StepWitness.IsShoulder(cut,id))margin=Math.Max(margin,36);
                    else if(StepWitness.IsTaper(cut,id))margin=Math.Max(margin,18);
                    else if(StepWitness.IsStep(cut,id))
                        margin=Math.Max(margin,18+6*(cut.Voids.Count(b=>b.Site==~id)-2));
                }
                return z*scale+2*margin;
            }
            // Rebuild reservation boxes from verified scale and actual centre.
            // Never move or rescale a section inherited from the source drawing.
            var saved=new LayeredCutLayout[sections.Length];
            var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<saved.Length;i++){
                var old=pinned?[i];
                if(old==null)continue;
                double s=old.Scale;
                if(string.IsNullOrWhiteSpace(old.ExistingLabel) || !labels.Add(old.ExistingLabel.Trim()) ||
                    !Point.Finite(s) || !Point.Finite(old.Center.X) || !Point.Finite(old.Center.Y) ||
                    z*s<4 || spans[i]*s<30 || !LayeredDepthPlacement.Fits(sections[i],s))return null;
                double a=spans[i]*s+10,b=Across(i,s);
                var r=new Rect(old.Center,old.Horizontal?a:b,old.Horizontal?b:a);
                if(!Fits(r.Box) || fixedViews.Any(f=>r.Box.Conflicts(f.Box,5)))return null;
                fixedViews.Add(r);
                saved[i]=new LayeredCutLayout(old.Center,s,old.Horizontal,r.Box,old.ExistingLabel);
            }
            var order=Enumerable.Range(0,sections.Length).Where(i=>saved[i]==null).OrderByDescending(i=>spans[i]).ToArray();
            if(order.Length==0)return saved;
            var occupied=new List<Rect>(fixedViews);
            bool Place(double width,double height,out Rect result){
                result=default(Rect);
                if(width+2*Border>w || height+2*Border>h)return false;
                // Advance directly to the end of an occupied interval.
                // Scan sheet zones on a bounded grid, including the 10 mm GB frame.
                double step=Math.Max(2.5,Math.Max(w,h)/240);
                double rowStep=Math.Max(1,Math.Max(w,h)/600);
                for(double bottom=Border+.01;bottom+height<=h-Border;bottom+=rowStep){
                    double left=Border+.01;
                    while(left+width<=w-Border){
                        var candidate=new Rect(new Point(left+width/2,bottom+height/2),width,height);
                        double next=left;
                        foreach(var other in occupied)
                            if(candidate.Intersects(other))next=Math.Max(next,other.Right+Gap);
                        if(next>left+1e-7){left=next;continue;}
                        if(Fits(candidate.Box)){
                            result=candidate;
                            return true;
                        }
                        left+=step;
                    }
                }
                return false;
            }
            // Prefer one common scale. Try the native projection first, then
            // pack long sides into rows/columns when a turn saves space.
            double shortest=order.Min(i=>spans[i]);
            var scales=z<4 || shortest<30?new[]{5d,2}:new[]{1d,.5,.4,1d/3,.25};
            foreach(double scale in scales){
                if(z*scale<4 || shortest*scale<30 || !order.All(i=>LayeredDepthPlacement.Fits(sections[i],scale)))continue;
                // If even the leading section has no place in either orientation,
                // re-ordering orientations of the others cannot rescue this scale.
                foreach(int preference in new[]{0,1,2}){
                    var plan=saved.ToArray();
                    occupied.Clear();occupied.AddRange(fixedViews);
                    foreach(int index in order){
                        var direction=sections[index].End-sections[index].Start;
                        bool horizontal=preference==0?Math.Abs(direction.X)>=Math.Abs(direction.Y):preference==1;
                        // 5 mm per end. Across includes the angular dimension clearance.
                        double a=spans[index]*scale+10,b=Across(index,scale);
                        if(!Place(horizontal?a:b,horizontal?b:a,out var rect)){
                            horizontal=!horizontal;
                            if(!Place(horizontal?a:b,horizontal?b:a,out rect))break;
                        }
                        occupied.Add(rect);
                        plan[index]=new LayeredCutLayout(rect,scale,horizontal);
                    }
                    if(plan[order[0]]==null)break;
                    if(plan.All(p=>p!=null))return plan;
                }
            }
            return null;
        }
    }
}
