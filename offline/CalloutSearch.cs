using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Only predict the translation of the text. SOLIDWORKS can change the
    // leader and flip the text, so every shortlisted move still needs a rebuild.
    internal static class CalloutSearch {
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
