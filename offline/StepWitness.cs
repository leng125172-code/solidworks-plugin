using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Full cylindrical or tapered walls on the verified axial cut. A diameter is
    // measured across a pair of opposite walls. Every shoulder dimension
    // starts at the entrance face, even when a neighbour has the same value.
    internal sealed partial class StepWitness {
        internal readonly int First,Second,Index;
        internal readonly bool Diameter,Through,Rear;
        internal readonly double Value,Center;
        // For a continuous taper index 0 is always the large end.
        internal bool BottomEnd=>Rear!=(Index==1);
        internal bool EndVertex(Point p,double sign,double thickness)=>
            Math.Abs(p.X-Center-sign*Value/2)<1e-6 && Math.Abs(p.Y-(BottomEnd?0:thickness))<1e-6;
        // For section entities that the view cannot select directly, pick a
        // wall interior or the exact design endpoint. Never snap to a corner
        // when the intended reference is a line (notably for included angles).
        internal Point PickPoint(Point[] ends,bool second,bool taper,double thickness,out bool vertex){
            vertex=taper || second && DepthVertex.HasValue;
            if(!vertex)return (ends[0]+ends[1])*.5;
            bool Match(Point p)=>taper?EndVertex(p,second?1:-1,thickness):
                (p-DepthVertex.Value).Dot(p-DepthVertex.Value)<1e-12;
            if(Match(ends[0])==Match(ends[1]))
                throw new InvalidDataException((taper?"H39":"H40")+" 剖面端点缺失或不唯一。");
            return Match(ends[0])?ends[0]:ends[1];
        }
        // A short shoulder can share a pick aperture with another projected line.
        // Stay on the same two verified segments, and put the short edge first
        // on the second pass. No changes of endpoint or angle references.
        internal static IEnumerable<(bool Reverse,double Fraction)> EdgePicks(bool stepped){
            yield return (false,.5);
            if(!stepped)yield break;
            yield return (true,.5);
            foreach(double fraction in new[]{.25,.75}){
                yield return (false,fraction);
                yield return (true,fraction);
            }
        }
        internal static Point Interior(Point[] ends,double fraction)=>
            ends[0]+(ends[1]-ends[0])*fraction;
        // SelectionManager uses one-based indices. The only permissible extra
        // selection is one copy of the drawing view that owns the section.
        internal static bool CheckSelection(string view,int expected,Func<int> count,
            Func<int,string> parent,Action<int> deselect,Func<int,string> owner,Func<int,bool> matches)=>
            SelectionIssue(view,expected,count,parent,deselect,owner,matches)==null;
        internal static string SelectionIssue(string view,int expected,Func<int> count,
            Func<int,string> parent,Action<int> deselect,Func<int,string> owner,Func<int,bool> matches){
            if(string.IsNullOrEmpty(view) || expected<1 || expected>2)return "input";
            int n=count();
            if(n==expected+1){
                int extra=0;
                for(int i=1;i<=n;i++){
                    string name=parent(i);
                    if(name==null)continue;
                    if(extra!=0 || name!=view)return "parent-"+i;
                    extra=i;
                }
                if(extra==0)return "extra-"+n;
                deselect(extra);
                n=count();
            }
            if(n!=expected)return "count-"+n;
            for(int i=1;i<=n;i++){
                if(owner(i)!=view)return "view-"+i;
                if(!matches(i))return "entity-"+i;
            }
            return null;
        }
        StepWitness(int first,int second,int index,bool diameter,bool through,bool rear,double value,double center){
            First=first;Second=second;Index=index;Diameter=diameter;Through=through;Rear=rear;Value=value;Center=center;
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
        internal static bool IsStep(LayeredSections cut,int id)=>cut.Voids.Count(b=>b.Site==~id)>=3 && !IsShoulder(cut,id);
        internal static bool IsTaper(LayeredSections cut,int id){
            var bands=cut.Voids.Where(b=>b.Site==~id).ToArray();
            return bands.Length==1 && !Near(bands[0].Right-bands[0].Left,bands[0].TopRight-bands[0].TopLeft);
        }
        internal static int Count(LayeredSections cut)=>cut.Targets.Sum(id=>IsShoulder(cut,id)?7:IsTaper(cut,id)?2:IsStep(cut,id)?
            2*cut.Voids.Count(b=>b.Site==~id)-1:1);
        internal static StepWitness[] Read(LayeredSections cut,int id,double thickness,Point[][] edges){
            if(IsShoulder(cut,id))return Shoulder(cut,id,thickness,edges);
            void Need(bool ok){
                if(!ok && IsTaper(cut,id))throw new InvalidDataException($"H39 第 {id+1} 孔两侧锥壁不唯一。");
                if(!ok)throw new InvalidDataException($"H37 第 {id+1} 孔的孔壁、台肩或入口基准不唯一。");
            }
            var bands=cut.Voids.Where(b=>b.Site==~id).OrderByDescending(b=>b.Right-b.Left).ToArray();
            if(IsTaper(cut,id)){
                var wall=bands.Single();
                double bottom=wall.Right-wall.Left,top=wall.TopRight-wall.TopLeft;
                if(!Near(wall.Low,0) || !Near(wall.High,thickness) || !(Math.Min(bottom,top)>0) ||
                    !Near(wall.Left+wall.Right,wall.TopLeft+wall.TopRight) || edges==null ||
                    edges.Any(e=>e==null || e.Length!=2))
                    throw new InvalidDataException("H39 锥孔必须是同轴、贯穿全厚的单一锥面。");
                int left=Pair(new Point(wall.Left,0),new Point(wall.TopLeft,thickness));
                int outer=Pair(new Point(wall.Right,0),new Point(wall.TopRight,thickness));
                return new[]{0,1}.Select(i=>new StepWitness(left,outer,i,true,false,bottom>top,
                    i==0?Math.Max(top,bottom):Math.Min(top,bottom),(wall.Left+wall.Right)/2)).ToArray();
            }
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
        // Small through diameters have long labels. SW may centre the text
        // across its own extension lines even when other labels are clear.
        // Keep every fragment together, either between or beyond both lines.
        internal static bool ClearDiameter(IReadOnlyList<Footprint> text,bool horizontal,
            double center,double paperDiameter,double gap){
            if(text.Count==0 || !(paperDiameter>0) || !(gap>=0))return false;
            double lo=text.Min(f=>f.Low(horizontal)),hi=text.Max(f=>f.High(horizontal));
            double left=center-paperDiameter/2,right=center+paperDiameter/2;
            return hi<left-gap || lo>right+gap || lo>left+gap && hi<right-gap;
        }
        internal static Point[] OuterPositions(Point origin,bool horizontal,double paperDiameter){
            var along=horizontal?new Point(1,0):new Point(0,1);
            // The section label normally occupies the negative end of the line.
            return new[]{12d,16,20}.SelectMany(extra=>new[]{1,-1}.Select(sign=>
                origin+along*(sign*(paperDiameter/2+extra)))).ToArray();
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
