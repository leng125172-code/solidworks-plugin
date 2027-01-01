using System;
using System.IO;
using System.Globalization;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal sealed class RaisedProfile {
        internal readonly string Kind;
        internal readonly double Length,Width,Thickness,X,Y,Span,Rise;
        internal bool Boss=>Kind=="BOSS";
        internal bool Step=>Kind=="STEP";
        internal bool Low=>Step && Y==0;
        internal string Name=>Boss?"圆柱凸台":Step?"台阶":"加强筋";
        internal double CutX=>Boss?X:Length/2;
        internal double Height=>Thickness+Rise;
        internal double Start=>Boss?Y-Span/2:Y;
        internal double End=>Start+Span;
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J40 "+reason);
        }
        internal RaisedProfile(string kind,double length,double width,double thickness,double x,double y,
            double span,double rise,double volume){
            Kind=kind;Length=length;Width=width;Thickness=thickness;X=x;Y=y;Span=span;Rise=rise;
            Need((Boss || Step || kind=="RIB") && Point.Finite(x) &&
                new[]{length,width,thickness,span,rise,volume}.All(v=>Point.Finite(v) && v>1e-6) &&
                (Boss?x>span/2+1e-6 && x+span/2<length-1e-6:x==0) &&
                (Low?End<width-1e-6:Start>1e-6 && (Step?Math.Abs(End-width)<1e-6:End<width-1e-6)),
                "请核对凸起类型、边界与板件规格。");
            double expected=length*width*thickness+rise*(Boss?Math.PI*span*span/4:length*span);
            Need(Math.Abs(volume-expected)<Math.Max(.00001,expected*1e-7),"凸起体积与截面不符。");
        }
        internal void Bind(string config,string record){
            var f=record?.Split('|');
            Need(f!=null && f.Length==6 && f[0]=="V1" && f[1]==config && !string.IsNullOrWhiteSpace(config) &&
                SectionDesign.HasRevision(f[2]) && f[3]==Kind && f[4]=="+Z" &&
                !record.Any(char.IsControl),"请核对 SWP_Raised 的设计版本、配置、用途和方向。");
            var dims=new[]{Length,Width,Thickness,X,Y,Span,Rise};
            var values=f[5].Split(',');
            Need(values.Length==dims.Length && values.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double v) && Math.Abs(v-dims[i])<1e-6).All(x=>x),
                "凸起位置、尺寸或基板规格与设计不符。");
        }
        Point[] Contour(){
            var pts=new[]{new Point(0,0),new Point(Width,0),new Point(Width,Thickness),
                new Point(End,Thickness),new Point(End,Height),new Point(Start,Height),
                new Point(Start,Thickness),new Point(0,Thickness)};
            if(Low)pts=pts.Take(6).ToArray();
            else if(Step)pts=pts.Where((p,i)=>i!=2 && i!=3).ToArray();
            return pts;
        }
        // Index in the matched YZ polygon, never the enumeration order of hatch edges.
        internal Point SectionMidpoint(int index){
            var pts=Contour();
            Need(index>=0 && index<pts.Length,"剖面引用超出凸起轮廓。");
            return (pts[index]+pts[(index+1)%pts.Length])*.5;
        }
        internal int[] Match(double area,Edge[] edges){
            var pts=Contour();
            double expected=Width*Thickness+Span*Rise;
            Need(edges!=null && edges.Length==pts.Length && Math.Abs(area-expected)<Math.Max(1e-5,expected*1e-7),
                "凸起剖面面积或边数异常。");
            return Enumerable.Range(0,pts.Length).Select(i=>{
                var target=new Edge(pts[i],pts[(i+1)%pts.Length]);
                var ids=Enumerable.Range(0,edges.Length).Where(j=>edges[j].Same(target)).ToArray();
                Need(ids.Length==1,"凸起截面边界与基准不符。");
                return ids[0];
            }).ToArray();
        }
    }
}
