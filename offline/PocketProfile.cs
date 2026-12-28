using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal sealed class PocketProfile {
        internal sealed class Site {
            internal readonly bool Back;
            internal readonly double Left,Bottom,SpanX,SpanY,Floor;
            internal double Right=>Left+SpanX;
            internal double Top=>Bottom+SpanY;
            internal Site(double left,double bottom,double spanX,double spanY,double floor,bool back=false){
                Back=back;
                Left=left;Bottom=bottom;SpanX=spanX;SpanY=spanY;Floor=floor;
            }
            internal double[] Values=>new[]{Left,Bottom,SpanX,SpanY,Floor};
            internal Edge X(bool right){
                double x=right?Right:Left;
                return new Edge(new Point(x,Bottom),new Point(x,Top));
            }
            internal Edge Y(bool top){
                double y=top?Top:Bottom;
                return new Edge(new Point(Left,y),new Point(Right,y));
            }
        }
        internal readonly Site[] Sites;
        internal bool Back=>Sites.All(s=>s.Back);
        internal bool HasRear=>Sites.Any(s=>s.Back);
        internal bool Mixed=>HasRear && !Back;
        internal double EntryZ(bool rear)=>rear?0:Thickness;
        internal double PaperX(bool rear,double left,double right,double frontX)=>rear?left+right-frontX:frontX;
        internal Point Placement(bool rear,double left,double right,double bottom,double along,double across){
            double x=left+(Vertical?across:along);
            return new Point(PaperX(rear,left,right,x),bottom+(Vertical?along:across));
        }
        readonly Point[] section;
        readonly int[] floors,opposite;
        internal readonly double Length,Width,Thickness,CutAt;
        internal readonly bool Vertical;
        internal double Run=>Vertical?Width:Length;
        internal double Start(Site s)=>Vertical?s.Bottom:s.Left;
        internal double End(Site s)=>Vertical?s.Top:s.Right;
        internal double Across(Site s)=>Vertical?s.Left:s.Bottom;
        internal double Span(Site s)=>Vertical?s.SpanX:s.SpanY;
        internal Edge RunEdge(Site s,bool far)=>Vertical?s.Y(far):s.X(far);
        internal Edge AcrossEdge(Site s,bool far)=>Vertical?s.X(far):s.Y(far);
        internal string Kind{get;private set;}
        internal string Name=>Kind=="LIGHT"?"减重腔":Kind=="WALL"?"薄壁件":"型腔";
        static void Need(bool ok,string why){
            if(!ok)throw new InvalidDataException("J50 "+why);
        }
        internal PocketProfile(double length,double width,double thickness,double volume,Site[] sites,bool back=false){
            Length=length;Width=width;Thickness=thickness;
            bool Valid(double x)=>Point.Finite(x) && x>1e-6;
            Need(new[]{length,width,thickness,volume}.All(Valid) && sites!=null && sites.Length>0 &&
                sites.All(s=>s!=null && s.Values.All(Valid) && s.Right<length-1e-6 &&
                    s.Top<width-1e-6 && s.Floor<thickness-1e-6),"盲腔边界、深度或余厚异常。");
            // A single common section must cross every opening away from its walls.
            // Preserve X ordering for a single site or an existing horizontal row.
            Vertical=sites.Min(s=>s.Top)-sites.Max(s=>s.Bottom)<=2e-6;
            Sites=sites.OrderBy(Start).Select(s=>back?
                new Site(s.Left,s.Bottom,s.SpanX,s.SpanY,s.Floor,true):s).ToArray();
            double low=Sites.Max(Across),high=Sites.Min(s=>Across(s)+Span(s));
            Need(high-low>2e-6 && Sites.Skip(1).Select((s,i)=>Start(s)-End(Sites[i])>1e-6).All(v=>v),
                "无法在同一横剖或纵剖面内分辨所有型腔。");
            CutAt=(low+high)/2;
            double expected=length*width*thickness-Sites.Sum(s=>s.SpanX*s.SpanY*(thickness-s.Floor));
            Need(Math.Abs(volume-expected)<Math.Max(.00001,expected*1e-7),"腔底与毛坯体积不符。");
            // Walk both stock faces in XZ or YZ. Keep the single-face traversal stable
            // for existing drawings. Mixed cuts split both outer reference edges.
            floors=new int[Sites.Length];
            opposite=new int[Sites.Length];
            var points=new List<Point>();
            void Trace(bool reverse,bool rear){
                double z=EntryZ(rear);
                points.Add(new Point(reverse?Run:0,z));
                for(int j=0;j<Sites.Length;j++){
                    int i=reverse?Sites.Length-1-j:j;
                    var s=Sites[i];
                    if(s.Back!=rear){
                        // The intact edge opposite this floor spans this site's interval.
                        opposite[i]=points.Count-1;
                        continue;
                    }
                    double floor=rear?Thickness-s.Floor:s.Floor;
                    double x=reverse?End(s):Start(s),end=reverse?Start(s):End(s);
                    points.Add(new Point(x,z));
                    floors[i]=points.Count;
                    points.Add(new Point(x,floor));
                    points.Add(new Point(end,floor));
                    points.Add(new Point(end,z));
                }
                points.Add(new Point(reverse?0:Run,z));
            }
            Trace(false,!Back);
            Trace(true,Back);
            section=points.ToArray();
        }
        internal void Bind(string config,string record){
            Kind=null;
            var f=record?.Split('|');
            string faces=Mixed?string.Join(",",Sites.Select(s=>s.Back?"-Z":"+Z")):Back?"-Z":"+Z";
            Need(f!=null && f.Length==6+Sites.Length && f[0]=="V1" && f[1]==config && !string.IsNullOrWhiteSpace(config) &&
                !string.IsNullOrWhiteSpace(f[2]) && f[2].Trim()==f[2] && f[4]==faces && !record.Any(char.IsControl),
                "请核对 SWP_Pocket 的配置、版本、加工面与腔数。");
            bool MatchValues(string text,double[] dims){
                var tokens=text.Split(',');
                return tokens.Length==dims.Length && tokens.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture,out double v) && Math.Abs(v-dims[i])<1e-6).All(v=>v);
            }
            Need(MatchValues(f[5],new[]{Length,Width,Thickness}) &&
                Sites.Select((s,i)=>MatchValues(f[i+6],s.Values)).All(v=>v),"型腔位置、规格或余厚与设计不符。");
            var a=Sites[0];
            bool thin=new[]{a.Left,a.Bottom,Length-a.Right,Width-a.Top}.All(x=>Math.Abs(x-a.Floor)<1e-6);
            Need(Sites.Length==1?(f[3]=="POCKET" || f[3]=="WALL" && thin):(f[3]=="LIGHT" || f[3]=="POCKETS"),
                "请核对结构用途及薄壁等厚条件。");
            Kind=f[3];
        }
        internal (int From,int To,double Value) SectionMark(int site){
            Need(Kind!=null && site>=0 && site<Sites.Length,"缺少型腔设计记录或腔序号无效。");
            int floor=floors[site];
            return (Kind=="POCKET" || Kind=="POCKETS")?(floor-2,floor,Thickness-Sites[site].Floor):(opposite[site],floor,Sites[site].Floor);
        }
        internal int[] Match(double area,Edge[] edges){
            double expected=Run*Thickness-Sites.Sum(s=>(End(s)-Start(s))*(Thickness-s.Floor));
            Need(edges!=null && edges.Length==section.Length && Math.Abs(area-expected)<Math.Max(1e-5,expected*1e-7),
                "剖面材料面积或腔数不符。");
            return Enumerable.Range(0,section.Length).Select(i=>{
                var target=new Edge(section[i],section[(i+1)%section.Length]);
                var hits=Enumerable.Range(0,edges.Length).Where(j=>edges[j].Same(target)).ToArray();
                Need(hits.Length==1,"剖面基准、腔壁或腔底与实体不符。");
                return hits[0];
            }).ToArray();
        }
    }
}
