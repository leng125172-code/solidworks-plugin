using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal sealed partial class StepWitness {
        internal bool Angular {get;private set;}
        internal Point? DepthVertex {get;private set;}
        internal static bool IsShoulder(LayeredSections cut,int id){
            var bands=cut.Voids.Where(b=>b.Site==~id).ToArray();
            return bands.Length==4 && bands.Count(b=>b.Left!=b.TopLeft)==2;
        }
        internal static bool AngleText(string[] fragments,double degrees){
            if(fragments==null || fragments.Any(string.IsNullOrWhiteSpace) ||
                fragments.Count(s=>s.Any(char.IsDigit))!=1 || !(degrees>0 && degrees<180))return false;
            string text=String.Concat(fragments).Trim().Replace("<MOD-DEG>","°");
            if(!text.EndsWith("°",StringComparison.Ordinal))return false;
            return double.TryParse(text.Substring(0,text.Length-1).Trim().Replace(',','.'),
                System.Globalization.NumberStyles.AllowDecimalPoint,System.Globalization.CultureInfo.InvariantCulture,
                out double n) && Math.Abs(n-degrees)<.0001;
        }

        // Two cylindrical spans alternate with two cones. A depth ends at
        // the *start* of its cone. Both dimensions share the entrance datum.
        static StepWitness[] Shoulder(LayeredSections cut,int id,double thickness,Point[][] edges){
            void Need(bool ok){
                if(!ok)throw new InvalidDataException($"H40 第 {id+1} 孔锥肩、钻尖或加工面边不符。");
            }
            Need(edges!=null && edges.All(e=>e!=null && e.Length==2));
            var bands=cut.Voids.Where(b=>b.Site==~id).OrderBy(b=>b.Low).ToArray();
            bool rear=Near(bands.First().Low,0);
            if(!rear)Array.Reverse(bands);
            double stock=rear?0:thickness,center=(bands[0].Left+bands[0].Right)/2;
            bool right=center>cut.Length/2;
            int Unique(Func<Point[],bool> match){
                var found=Enumerable.Range(0,edges.Length).Where(i=>match(edges[i])).ToArray();
                Need(found.Length==1);
                return found[0];
            }
            double mouth=right?bands[0].Right:bands[0].Left;
            int datum=Unique(e=>e.All(p=>Near(p.Y,stock)) && e.Any(p=>Near(p.X,mouth)) &&
                e.Any(p=>right?p.X>mouth+1e-5:p.X<mouth-1e-5));
            var marks=new List<StepWitness>();
            double start=stock,last=0;
            for(int i=0;i<4;i++){
                var b=bands[i];
                double end=rear?b.High:b.Low;
                double low=b.Right-b.Left,high=b.TopRight-b.TopLeft;
                double big=rear?low:high,small=rear?high:low;
                Need(Near(start,rear?b.Low:b.High) && Near(2*center,b.Left+b.Right) &&
                    Near(2*center,b.TopLeft+b.TopRight) && (i==0 || Near(last,big)) &&
                    big>0 && (i==3?Near(small,0):small>0));
                int Wall(double a,double d)=>Unique(e=>LayeredDepthMarks.SameEdge(
                    new Point(a,b.Low),new Point(d,b.High),e));
                int left=Wall(b.Left,b.TopLeft),other=Wall(b.Right,b.TopRight);
                if(i%2==0){
                    Need(Near(big,small));
                    marks.Add(new StepWitness(left,other,i/2,true,false,rear,big,center));
                    marks.Add(new StepWitness(datum,right?other:left,i/2,false,false,rear,Math.Abs(end-stock),center){
                        DepthVertex=new Point(center+(right?1:-1)*big/2,end)});
                }else{
                    Need(big>small);
                    double angle=360/Math.PI*Math.Atan2(big-small,2*(b.High-b.Low));
                    marks.Add(new StepWitness(left,other,i/2,false,false,rear,angle,center){Angular=true});
                }
                start=end;last=small;
            }
            Need(start>0 && start<thickness);
            return marks.ToArray();
        }
    }
}
