using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // DisplayData uses metres on the sheet. The two projections can have
    // independent scales. Do not derive a minor diameter from the pitch.
    internal static class ShaftThreadDisplay {
        static void Need(bool ok,string why){
            if(!ok)throw new InvalidDataException("J20 "+why);
        }
        static bool Near(double x,double y)=>Math.Abs(x-y)<.001;
        static double Mm(double[] item,int i)=>item[i]*1000;
        internal static double Check(bool right,double length,double major,double left,double rightEdge,
                double axisY,double scale,double sideX,double sideY,double sideScale,double[][] lines,double[][] arcs){
            Need(new[]{length,major,left,rightEdge,axisY,scale,sideX,sideY,sideScale}.All(Point.Finite) &&
                length>0 && major>0 && scale>0 && sideScale>0 && rightEdge-left>length*scale,
                "轴端或视图比例无效。");
            Need(lines!=null && lines.Length==2 && lines.All(l=>l!=null && l.Length==10 && l.All(Point.Finite)),
                "主视图须有两条完整的外螺纹小径线。");
            double x0=right?rightEdge-length*scale:left;
            double x1=right?rightEdge:left+length*scale;
            foreach(var l in lines){
                double a=Mm(l,4),b=Mm(l,7);
                Need(Near(Math.Min(a,b),x0) && Near(Math.Max(a,b),x1) &&
                    Near(Mm(l,5),Mm(l,8)) && Near(Mm(l,6),Mm(l,9)),
                    "主视图螺纹线方向、加工端或终止位置与设计不符。");
            }
            double u=Mm(lines[0],5)-axisY,v=Mm(lines[1],5)-axisY;
            double minor=Math.Abs(u-v)/scale;
            Need(u*v<0 && Near(u,-v) && minor*scale>.001 && (major-minor)*scale>.001,
                "主视图螺纹线不对称或小径超出轴径。");
            Need(arcs!=null && arcs.Length==1 && arcs[0]!=null && arcs[0].Length==17 && arcs[0].All(Point.Finite),
                "端视图须有一条完整的螺纹圆弧。");
            var arc=arcs[0];
            Need(Near(Mm(arc,10),sideX) && Near(Mm(arc,11),sideY) &&
                Near(Mm(arc,6),Mm(arc,12)) && Near(Mm(arc,9),Mm(arc,12)) &&
                Math.Abs(arc[13])<1e-8 && Math.Abs(arc[14])<1e-8 && Math.Abs(Math.Abs(arc[15])-1)<1e-8 &&
                (arc[16]==0 || Math.Abs(arc[16])==1),"端视图螺纹圆心或方向无效。");
            double sx=Mm(arc,4)-sideX,sy=Mm(arc,5)-sideY,ex=Mm(arc,7)-sideX,ey=Mm(arc,8)-sideY;
            double radius=minor*sideScale/2;
            Need(Near(Math.Sqrt(sx*sx+sy*sy),radius) && Near(Math.Sqrt(ex*ex+ey*ey),radius),
                "端视图与主视图的小径不一致。");
            double angle=Math.Atan2(sx*ey-sy*ex,sx*ex+sy*ey)*Math.Sign(arc[15])*(arc[16]==0?-1:1);
            // The test fixture specifies the long arc. A short arc has the same endpoints.
            Need(Math.Abs(angle+Math.PI/2)<.01,"端视图螺纹圆弧与样件要求的四分之三圈不符。");
            return minor;
        }
    }
}
