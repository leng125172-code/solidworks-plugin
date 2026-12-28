using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Full cylindrical walls on the verified axial cut. A diameter is
    // measured across a pair of opposite walls. Every shoulder dimension
    // starts at the entrance face, even when a neighbour has the same value.
    internal sealed class StepWitness {
        internal readonly int First,Second,Index;
        internal readonly bool Diameter,Through,Rear;
        internal readonly double Value,Center;
        internal string Suffix=>Through?"贯穿":"";
        StepWitness(int first,int second,int index,bool diameter,bool through,bool rear,double value,double center){
            First=first;Second=second;Index=index;Diameter=diameter;Through=through;Rear=rear;Value=value;Center=center;
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
        internal static bool IsStep(LayeredSections cut,int id)=>cut.Voids.Count(b=>b.Site==~id)>=3;
        internal static int Count(LayeredSections cut)=>cut.Targets.Sum(id=>IsStep(cut,id)?
            2*cut.Voids.Count(b=>b.Site==~id)-1:1);
        internal static StepWitness[] Read(LayeredSections cut,int id,double thickness,Point[][] edges){
            void Need(bool ok){
                if(!ok)throw new InvalidDataException($"H37 第 {id+1} 孔的孔壁、台肩或入口基准不唯一。");
            }
            var bands=cut.Voids.Where(b=>b.Site==~id).OrderByDescending(b=>b.Right-b.Left).ToArray();
            Need(bands.Length>=3 && edges!=null && edges.All(e=>e!=null && e.Length==2));
            var first=bands[0];
            bool rear=Near(first.Low,0);
            double center=(first.Left+first.Right)/2,stock=rear?0:thickness;
            bool right=center>cut.Length/2;
            int Unique(Func<Point[],bool> match){
                var matches=Enumerable.Range(0,edges.Length).Where(i=>match(edges[i])).ToArray();
                Need(matches.Length==1);
                return matches[0];
            }
            int Pair(Point a,Point b)=>Unique(e=>LayeredDepthMarks.SameEdge(a,b,e));
            double mouth=right?first.Right:first.Left;
            int datum=Unique(e=>e.All(p=>Near(p.Y,stock)) && e.Any(p=>Near(p.X,mouth)) &&
                e.Any(p=>right?p.X>mouth+1e-5:p.X<mouth-1e-5));
            var items=new List<StepWitness>();
            double start=stock;
            for(int i=0;i<bands.Length;i++){
                var b=bands[i];
                bool last=i==bands.Length-1;
                double end=rear?b.High:b.Low;
                Need(Near(start,rear?b.Low:b.High) && Near((b.Left+b.Right)/2,center) &&
                    Near(b.Left,b.TopLeft) && Near(b.Right,b.TopRight) && b.Right-b.Left>1e-5);
                int Wall(double x)=>Pair(new Point(x,b.Low),new Point(x,b.High));
                items.Add(new StepWitness(Wall(b.Left),Wall(b.Right),i,true,last,rear,b.Right-b.Left,center));
                if(last){Need(Near(end,thickness-stock));break;}
                var next=bands[i+1];
                Need(b.Left<next.Left-1e-5 && b.Right>next.Right+1e-5);
                int shoulder=Pair(new Point(right?b.Right:b.Left,end),new Point(right?next.Right:next.Left,end));
                items.Add(new StepWitness(datum,shoulder,i,false,false,rear,Math.Abs(end-stock),center));
                start=end;
            }
            return items.ToArray();
        }
        internal static bool DiameterText(string[] fragments,double metres,bool through){
            if(fragments==null || fragments.Length==0 || fragments.Any(string.IsNullOrWhiteSpace) ||
                fragments.Count(s=>s.Any(char.IsDigit))!=1)return false;
            var text=String.Concat(fragments).Trim();
            const string prefix="<MOD-DIAM>";
            if(!text.StartsWith(prefix,StringComparison.Ordinal))return false;
            text=text.Substring(prefix.Length).Trim();
            if(through!=text.EndsWith("贯穿",StringComparison.Ordinal))return false;
            return NominalText.Matches(through?text.Substring(0,text.Length-2).TrimEnd():text,metres);
        }
    }
}
