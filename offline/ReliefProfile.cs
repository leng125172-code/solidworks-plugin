using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal sealed class ReliefProfile {
        internal readonly double Length,Width,Thickness,Left,Bottom,SpanX,SpanY,Radius,Depth,Area;
        internal readonly Edge[] Rims;
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J30 "+reason);
        }
        internal ReliefProfile(double length,double width,double thickness,double left,double bottom,
            double spanX,double spanY,double radius,double depth,double volume){
            Length=length;Width=width;Thickness=thickness;Left=left;Bottom=bottom;
            SpanX=spanX;SpanY=spanY;Radius=radius;Depth=depth;
            Need(new[]{length,width,thickness,left,bottom,spanX,spanY,radius,depth,volume}.All(x=>Point.Finite(x)&&x>1e-6) &&
                Math.Min(left,bottom)>radius+1e-6 && left+spanX+radius<length-1e-6 &&
                bottom+spanY+radius<width-1e-6 && Math.Min(spanX,spanY)>2*radius+1e-6 &&
                depth<thickness-1e-6,"清角圆侵入外边、相邻圆相交或余厚不足。");
            Area=spanX*spanY+3*Math.PI*radius*radius;
            double expected=length*width*thickness-Area*depth;
            Need(Math.Abs(expected-volume)<Math.Max(.00001,expected*1e-7),"清角腔切除体积不符。");
            double right=left+spanX,top=bottom+spanY;
            Edge Arc(double x,double y,int sx,int sy){
                var center=new Point(x,y);
                return new Edge(new Point(x+sx*radius,y),new Point(x,y+sy*radius),center,1.5*Math.PI,
                    center+new Point(-sx,-sy)*(radius/Math.Sqrt(2)));
            }
            Rims=new[]{
                new Edge(new Point(left,bottom+radius),new Point(left,top-radius)),
                new Edge(new Point(right,bottom+radius),new Point(right,top-radius)),
                new Edge(new Point(left+radius,bottom),new Point(right-radius,bottom)),
                new Edge(new Point(left+radius,top),new Point(right-radius,top)),
                Arc(left,top,1,-1),Arc(right,top,-1,-1),Arc(right,bottom,-1,1),Arc(left,bottom,1,1)
            };
        }
        internal void Bind(string config,string record){
            var f=record?.Split('|');
            Need(f!=null && f.Length==6 && f[0]=="V1" && f[1]==config && !string.IsNullOrWhiteSpace(config) &&
                !string.IsNullOrWhiteSpace(f[2]) && f[2]==f[2].Trim() && f[3]=="RELIEF" && f[4]=="+Z" &&
                !record.Any(char.IsControl),"请核对 SWP_Relief 设计版本、用途、配置和加工面。");
            var dims=new[]{Length,Width,Thickness,Left,Bottom,SpanX,SpanY,Radius,Depth};
            var values=f[5].Split(',');
            Need(values.Length==dims.Length && values.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double v) && Math.Abs(v-dims[i])<1e-6).All(x=>x),
                "清角规格或底板尺寸与设计记录不符。");
        }
        internal int[] Match(double area,Edge[] edges){
            double r=Left+SpanX,z=Thickness-Depth;
            var pts=new[]{new Point(0,0),new Point(Length,0),new Point(Length,Thickness),new Point(r,Thickness),
                new Point(r,z),new Point(Left,z),new Point(Left,Thickness),new Point(0,Thickness)};
            double expected=Length*Thickness-SpanX*Depth;
            Need(edges!=null && edges.Length==8 && Math.Abs(area-expected)<Math.Max(1e-5,expected*1e-7),
                "清角腔横剖材料面积或边数不符。");
            return Enumerable.Range(0,8).Select(i=>{
                var target=new Edge(pts[i],pts[(i+1)%8]);
                var hits=Enumerable.Range(0,8).Where(j=>edges[j].Same(target)).ToArray();
                Need(hits.Length==1,"横剖缺少对应腔壁、底边或板边。");
                return hits[0];
            }).ToArray();
        }
    }
}
