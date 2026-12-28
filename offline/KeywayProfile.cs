using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Model X from the left end, Z from the shaft axis. The Y=0 axial
    // section, not the side wall chord, supplies the depth reference.
    internal sealed class KeywayProfile {
        internal readonly double Length,Diameter,Left,Right,Width,Depth,SideHeight;
        internal double Start=>Left-Width/2;
        internal double End=>Right+Width/2;
        internal double Total=>End-Start;
        internal double Floor=>Diameter/2-Depth;
        internal double Area=>Length*Diameter-Total*Depth;
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J20 "+reason);
        }
        internal KeywayProfile(double length,double diameter,double leftCenter,double rightCenter,
            double width,double depth,double volume){
            Length=length;Diameter=diameter;Left=leftCenter;Right=rightCenter;Width=width;Depth=depth;
            Need(new[]{length,diameter,leftCenter,rightCenter,width,depth,volume}.All(x=>Point.Finite(x) && x>1e-6) &&
                Start>1e-6 && Right-Left>1e-6 && Length-End>1e-6 && width<diameter && Floor>1e-6,
                "请核对封闭键槽长度、轴径、端距与深度。");
            double r=diameter/2,a=width/2;
            SideHeight=Math.Sqrt(r*r-a*a)-Floor;
            Need(SideHeight>1e-6,"槽底接触轴面或槽壁不完整。");
            // y=a sin(t) removes the rounded tip singularity. Each strip spans
            // the straight pitch and two half-circle tips, under a curved crown.
            const int n=512;
            double step=Math.PI/(2*n),sum=0;
            for(int i=0;i<=n;i++){
                double y=a*Math.Sin(i*step),dx=a*Math.Cos(i*step);
                sum+=(i==0 || i==n?1:i%2==0?2:4)*dx*(Right-Left+2*dx)*(Math.Sqrt(r*r-y*y)-Floor);
            }
            double removed=2*step*sum/3;
            double expected=Math.PI*r*r*length-removed;
            Need(Point.Finite(expected) && Math.Abs(expected-volume)<=Math.Max(.00001,expected*1e-7),
                "键槽曲面切除体积不符。");
        }
        internal void Bind(string config,string record){
            var fields=(record??"").Split('|');
            Need(fields.Length==6 && fields[0]=="V1" && fields[1]==config && !string.IsNullOrWhiteSpace(config) &&
                fields[2].Length>0 && fields[2].Trim()==fields[2] && fields[3]=="KEY" && fields[4]=="+Z" &&
                !record.Any(char.IsControl),"请核对 SWP_Keyway 配置、设计版本、用途和槽口方向。");
            var dims=new[]{Length,Diameter,Start,Total,Width,Depth};
            var sizes=fields[5].Split(',');
            Need(sizes.Length==dims.Length && sizes.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double v) && Math.Abs(v-dims[i])<1e-6).All(x=>x),
                "槽长、宽、轴顶深度、左端距或轴规格与设计不符。");
        }
        internal int[] Match(double area,WindowContour.Edge[] edges){
            double r=Diameter/2;
            var points=new[]{new Point(0,-r),new Point(Length,-r),new Point(Length,r),new Point(End,r),
                new Point(End,Floor),new Point(Start,Floor),new Point(Start,r),new Point(0,r)};
            Need(edges!=null && edges.Length==8 && Math.Abs(area-Area)<Math.Max(1e-5,Area*1e-7),
                "过轴剖面面积或边界异常。");
            return Enumerable.Range(0,8).Select(i=>{
                var expected=new WindowContour.Edge(points[i],points[(i+1)%8]);
                var ids=Enumerable.Range(0,edges.Length).Where(j=>edges[j].Same(expected)).ToArray();
                Need(ids.Length==1,"键槽剖面与轴顶、槽底或端距不符。");
                return ids[0];
            }).ToArray();
        }
    }
}
