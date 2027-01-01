using System;
using System.IO;
using System.Linq;
using System.Globalization;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal sealed class EdgeFinishProfile {
        internal readonly double Length,Width,Thickness,Run,Rise,Shoulder,Lift;
        // For swLinearDimension the enum alone does not specify which
        // projection of a chamfer the dimension measures. Equal legs even
        // have identical system values and identical attached vertices.
        internal static char ArrowAxis(double[] a,double[] b){
            const double tol=1e-7;
            bool Valid(double[] p)=>p!=null && p.Length>=6 && p.Take(6).All(Point.Finite);
            if(!Valid(a) || !Valid(b))return '?';
            bool Along(int i){
                int j=1-i;
                return Math.Abs(a[i]-b[i])>tol && Math.Abs(a[j]-b[j])<tol &&
                    Math.Abs(a[2]-b[2])<tol && new[]{a,b}.All(p=>
                        Math.Abs(p[3+i])>tol && Math.Abs(p[3+j])<tol && Math.Abs(p[5])<tol);
            }
            return Along(0)?'Z':Along(1)?'Y':'?';
        }
        internal readonly string Kind;
        internal readonly Edge[] Edges;
        internal readonly double Area;
        internal string Mode{get;private set;}
        internal bool Inner=>Kind=="INNER";
        internal bool Chamfer=>Kind=="CHAMFER";
        internal double Height=>Thickness+Lift;
        internal string Name=>Inner?"内圆角":!Chamfer?"外圆角":Mode=="LEGS"?"双距离倒角":"距离角度倒角";
        internal double Degrees=>Math.Atan2(Mode=="ANGLE_Z"?Run:Rise,Mode=="ANGLE_Z"?Rise:Run)*180/Math.PI;
        // The midpoint of a chord lies off the actual fillet.
        internal static Point Pick(Edge edge)=>edge.Sweep==0?(edge.A+edge.B)*.5:edge.Mid;
        // Periodic parameter intervals can put the arithmetic mean on the
        // complementary arc. Only a unique hit on the trimmed quadrant counts.
        internal static Edge Fillet(Point a,Point b,Point center,double radius,Func<Point,double> distance){
            Edge arc;
            try{
                arc=SlotFragments.JoinTrimmed(new[]{SlotFragments.BoundedArc(a,b,center,radius,distance)});
            }catch(InvalidDataException ex){
                throw new InvalidDataException("J60 无法确认圆角实体边的有效弧段。",ex);
            }
            Need(Math.Abs(arc.Sweep-Math.PI/2)<1e-7,"圆角实体边不是四分之一圆弧。");
            return arc;
        }
        internal int ReferenceIndex{
            get{
                Need(Mode=="ANGLE_Y" || Mode=="ANGLE_Z","未指定角度参考边。");
                return Mode=="ANGLE_Y"?2:4;
            }
        }
        internal Point AngleOffset(double scale){
            bool z=ReferenceIndex==4;
            Need(Point.Finite(scale) && scale>0,"剖面比例不符。");
            double half=Degrees*Math.PI/360;
            // Continue the sloping edge into the acute sector outside the material.
            return z?new Point(-15*Math.Sin(half),(Thickness-Rise)*scale-15*Math.Cos(half)):
                new Point(Run*scale+15*Math.Cos(half),Thickness*scale+15*Math.Sin(half));
        }
        static void Need(bool ok,string text){
            if(!ok)throw new InvalidDataException("J60 "+text);
        }
        internal EdgeFinishProfile(string kind,double length,double width,double thickness,double run,double rise,
            double shoulder,double lift,double volume){
            Kind=kind;Length=length;Width=width;Thickness=thickness;Run=run;Rise=rise;Shoulder=shoulder;Lift=lift;
            Need((Chamfer || Inner || kind=="OUTER") && new[]{length,width,thickness,run,rise,volume}.All(v=>Point.Finite(v) && v>1e-6)
                && (Chamfer || Math.Abs(run-rise)<1e-6) && (Inner?
                    shoulder>run+1e-6 && shoulder<width-1e-6 && lift>rise+1e-6 && Point.Finite(lift):
                    shoulder==0 && lift==0 && width>run+1e-6 && thickness>rise+1e-6),"倒角或圆角与基板边界冲突。");
            double corner=Chamfer?run*rise/2:run*run*(1-Math.PI/4);
            Area=width*thickness+(Inner?(width-shoulder)*lift+corner:-corner);
            Need(Math.Abs(volume-length*Area)<Math.Max(.00001,volume*1e-7),"修边后材料体积不符。");
            var points=Inner?
                new[]{new Point(0,0),new Point(width,0),new Point(width,Height),new Point(shoulder,Height),
                    new Point(shoulder,thickness+rise),new Point(shoulder-run,thickness),new Point(0,thickness)}:
                new[]{new Point(0,0),new Point(width,0),new Point(width,thickness),new Point(run,thickness),
                    new Point(0,thickness-rise)};
            Edges=points.Select((a,i)=>new Edge(a,points[(i+1)%points.Length])).ToArray();
            if(!Chamfer){
                int index=Inner?4:3;
                var center=Inner?new Point(shoulder-run,thickness+rise):new Point(run,thickness-rise);
                var mid=center+new Point(Inner?1:-1,Inner?-1:1)*(run/Math.Sqrt(2));
                Edges[index]=new Edge(points[index],points[index+1],center,Math.PI/2,mid);
            }
        }
        internal int[] Match(double area,Edge[] edges){
            Need(edges!=null && edges.Length==Edges.Length && Math.Abs(area-Area)<Math.Max(.00001,Area*1e-7),
                "修边截面面积或边数异常。");
            return Edges.Select(e=>{
                var ids=Enumerable.Range(0,edges.Length).Where(j=>edges[j].Same(e)).ToArray();
                Need(ids.Length==1,"修边截面直边、圆心或圆弧方向不符。");
                return ids[0];
            }).ToArray();
        }
        internal void Bind(string config,string record){
            Mode=null;
            var f=record?.Split('|');
            Need(f!=null && f.Length==6 && f[0]=="V1" && f[1]==config && !string.IsNullOrWhiteSpace(config) &&
                SectionDesign.HasRevision(f[2]) && f[4]=="+Z" && !record.Any(char.IsControl) &&
                (Chamfer?new[]{"LEGS","ANGLE_Y","ANGLE_Z"}.Contains(f[3]):f[3]==Kind),
                "请核对 SWP_EdgeFinish 的设计版本、配置、加工面和起量边。");
            bool z=f[3]=="ANGLE_Z",angular=z || f[3]=="ANGLE_Y";
            double angle=Math.Atan2(z?Run:Rise,z?Rise:Run)*180/Math.PI;
            var dims=new[]{Length,Width,Thickness,z?Rise:Run,angular?angle:Rise,Shoulder,Lift};
            var values=f[5].Split(',');
            Need(values.Length==dims.Length && values.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double v) && Math.Abs(v-dims[i])<1e-6).All(x=>x),
                "基板、修边距离、半径、角度或台阶规格与设计不符。");
            Mode=f[3];
        }
    }
}
