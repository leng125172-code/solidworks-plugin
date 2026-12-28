using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal sealed class PocketProfile {
        internal sealed class Site {
            internal readonly double Left,Bottom,SpanX,SpanY,Floor;
            internal double Right=>Left+SpanX;
            internal double Top=>Bottom+SpanY;
            internal Site(double left,double bottom,double spanX,double spanY,double floor){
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
        internal readonly bool Back;
        internal double EntryZ=>Back?0:Thickness;
        internal double PaperX(double left,double right,double frontX)=>Back?left+right-frontX:frontX;
        internal readonly double Length,Width,Thickness,CutY;
        internal string Kind{get;private set;}
        internal string Name=>Kind=="LIGHT"?"减重腔":Kind=="WALL"?"薄壁件":"型腔";
        static void Need(bool ok,string why){
            if(!ok)throw new InvalidDataException("J50 "+why);
        }
        internal PocketProfile(double length,double width,double thickness,double volume,Site[] sites,bool back=false){
            Back=back;
            Length=length;Width=width;Thickness=thickness;
            bool Valid(double x)=>Point.Finite(x) && x>1e-6;
            Need(new[]{length,width,thickness,volume}.All(Valid) && sites!=null && sites.Length>0 &&
                sites.All(s=>s!=null && s.Values.All(Valid) && s.Right<length-1e-6 &&
                    s.Top<width-1e-6 && s.Floor<thickness-1e-6),"盲腔边界、深度或余厚异常。");
            Sites=sites.OrderBy(s=>s.Left).ToArray();
            double low=Sites.Max(s=>s.Bottom),high=Sites.Min(s=>s.Top);
            Need(high-low>2e-6 && Sites.Skip(1).Select((s,i)=>s.Left-Sites[i].Right>1e-6).All(v=>v),
                "无法在同一横剖面内分辨所有型腔。");
            CutY=(low+high)/2;
            double expected=length*width*thickness-Sites.Sum(s=>s.SpanX*s.SpanY*(thickness-s.Floor));
            Need(Math.Abs(volume-expected)<Math.Max(.00001,expected*1e-7),"腔底与毛坯体积不符。");
        }
        internal void Bind(string config,string record){
            Kind=null;
            var f=record?.Split('|');
            Need(f!=null && f.Length==6+Sites.Length && f[0]=="V1" && f[1]==config && !string.IsNullOrWhiteSpace(config) &&
                !string.IsNullOrWhiteSpace(f[2]) && f[2].Trim()==f[2] && f[4]==(Back?"-Z":"+Z") && !record.Any(char.IsControl),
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
            Need(Sites.Length==1?(f[3]=="POCKET" || f[3]=="WALL" && thin):f[3]=="LIGHT",
                "请核对结构用途及薄壁等厚条件。");
            Kind=f[3];
        }
        // Traverse the opening side right to left, then reflect Z for rear cuts. Equal floor
        // heights still need independent references, one per pocket.
        internal (int From,int To,double Value) SectionMark(int site){
            Need(Kind!=null && site>=0 && site<Sites.Length,"缺少型腔设计记录或腔序号无效。");
            int floor=4*(Sites.Length-site);
            return Kind=="POCKET"?(floor-2,floor,Thickness-Sites[site].Floor):(0,floor,Sites[site].Floor);
        }
        internal int[] Match(double area,Edge[] edges){
            var pts=new List<Point>{new Point(0,0),new Point(Length,0),new Point(Length,Thickness)};
            foreach(var s in Sites.Reverse()){
                pts.Add(new Point(s.Right,Thickness));pts.Add(new Point(s.Right,s.Floor));
                pts.Add(new Point(s.Left,s.Floor));pts.Add(new Point(s.Left,Thickness));
            }
            pts.Add(new Point(0,Thickness));
            if(Back)pts=pts.Select(p=>new Point(p.X,Thickness-p.Y)).ToList();
            double expected=Length*Thickness-Sites.Sum(s=>s.SpanX*(Thickness-s.Floor));
            Need(edges!=null && edges.Length==pts.Count && Math.Abs(area-expected)<Math.Max(1e-5,expected*1e-7),
                "横剖材料面积或腔数不符。");
            return Enumerable.Range(0,pts.Count).Select(i=>{
                var target=new Edge(pts[i],pts[(i+1)%pts.Count]);
                var hits=Enumerable.Range(0,edges.Length).Where(j=>edges[j].Same(target)).ToArray();
                Need(hits.Length==1,"横剖基准、腔壁或腔底与实体不符。");
                return hits[0];
            }).ToArray();
        }
    }
}
