using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Local section coordinates are distance from cut.Start and stock Z, in model mm.
    internal static class LayeredHatchCheck {
        internal sealed class Face {
            internal readonly double Area;
            internal readonly Point[][] Loops;
            internal Face(double area,Point[][] loops){Area=area;Loops=loops;}
        }
        const double Tol=1e-5;
        static void Need(bool ok,string detail){
            if(!ok)throw new InvalidDataException("G65 "+detail);
        }
        static bool SameArea(double a,double b)=>Point.Finite(a) && Point.Finite(b) &&
            Math.Abs(a-b)<=Math.Max(1e-6,b*1e-7);
        static double Cross(Point u,Point v)=>u.X*v.Y-u.Y*v.X;
        readonly struct Edge {
            internal readonly Point A,B,Unit;
            internal readonly double Length;
            internal Edge(Point a,Point b){
                A=a;B=b;
                var d=b-a;
                Length=Math.Sqrt(d.Dot(d));
                Need(Point.Finite(Length) && Length>Tol,"材料轮廓包含重合点或过短边。");
                Unit=d*(1/Length);
            }
            internal double Side(Point p)=>Cross(Unit,p-A);
            bool Separates(Edge other){
                double a=Side(other.A),b=Side(other.B);
                if(Math.Min(a,b)>Tol || Math.Max(a,b)<-Tol)return true;
                double s=Unit.Dot(other.A-A),t=Unit.Dot(other.B-A);
                return Math.Max(s,t)<-Tol || Math.Min(s,t)>Length+Tol;
            }
            internal bool Touches(Edge other)=>!Separates(other) && !other.Separates(this);
        }

        static bool Inside(Point[] loop,Point p){
            bool inside=false;
            for(int i=0;i<loop.Length;i++){
                var a=loop[i];var b=loop[(i+1)%loop.Length];
                if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<a.X+(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y))
                    inside=!inside;
            }
            return inside;
        }

        static double AddLoop(Point[] loop,bool outer,List<Edge> measured,double length,double thickness){
            Need(loop!=null && loop.Length>=3 && loop.All(p=>p.X>=-Tol && p.X<=length+Tol &&
                p.Y>=-Tol && p.Y<=thickness+Tol),"剖面边界缺失或超出板厚及剖切范围。");
            double twice=0;
            for(int i=0;i<loop.Length;i++)twice+=Cross(loop[i]-loop[0],loop[(i+1)%loop.Length]-loop[0]);
            Need(Point.Finite(twice) && Math.Abs(twice)>Tol*Tol,"材料轮廓面积无效。");
            // Subtract measured material from the expected stock in the edge balance.
            bool reverse=(twice>0)==outer;
            int start=measured.Count;
            for(int i=0;i<loop.Length;i++){
                var a=loop[i];var b=loop[(i+1)%loop.Length];
                var e=reverse?new Edge(b,a):new Edge(a,b);
                for(int j=0;j<measured.Count;j++){
                    var prior=measured[j];
                    if(j>=start && (j==start+i-1 || (j==start && i==loop.Length-1))){
                        Need(prior.Unit.Dot(e.Unit)>=0 || Math.Abs(Cross(prior.Unit,e.Unit))>1e-8,
                            "剖面边界反向重叠。");
                    }else Need(!e.Touches(prior),"剖面轮廓相交或重叠。");
                }
                measured.Add(e);
            }
            return (outer?1:-1)*Math.Abs(twice)/2;
        }

        // A boundary may be split at arbitrary vertices by the kernel. On each
        // supporting line, outgoing and incoming edges must balance everywhere.
        // This cancels internal shoulders and void mouths on a stock edge.
        static void Balance(List<Edge> edges){
            edges.Sort((a,b)=>a.Length.CompareTo(b.Length));
            while(edges.Count>0){
                var axis=edges.Last();
                var from=new List<double>();var to=new List<double>();
                for(int i=edges.Count-1;i>=0;i--){
                    var e=edges[i];
                    if(Math.Abs(axis.Side(e.A))>Tol || Math.Abs(axis.Side(e.B))>Tol)continue;
                    from.Add(axis.Unit.Dot(e.A-axis.A));to.Add(axis.Unit.Dot(e.B-axis.A));
                    edges.RemoveAt(i);
                }
                Need(from.Count>0,"无法确定剖面边界基准。");
                from.Sort();to.Sort();
                for(int i=0;i<from.Count;i++)
                    Need(Math.Abs(from[i]-to[i])<=Tol,"剖面槽壁、台肩、斜面或余厚与模型不符。");
            }
        }

        internal static void Check(LayeredSections cut,double thickness,Face[] faces){
            Need(cut!=null && Point.Finite(thickness) && thickness>Tol && faces!=null &&
                faces.Length==cut.Faces,"剖面材料面数或板厚无效。");
            var edges=new List<Edge>();
            double total=0;
            foreach(var face in faces){
                Need(face!=null && face.Loops!=null && face.Loops.Length>0 && face.Area>0,
                    "剖面缺少有效材料面。");
                double area=0;
                for(int i=0;i<face.Loops.Length;i++){
                    var loop=face.Loops[i];
                    area+=AddLoop(loop,i==0,edges,cut.Length,thickness);
                    if(i>0)Need(Inside(face.Loops[0],loop[0]),"内环不在所属材料面中。");
                }
                Need(area>0 && SameArea(area,face.Area),"材料面实测面积与边界不符。");
                total+=face.Area;
            }
            Need(SameArea(total,cut.Area),"剖面总材料面积不符。");
            void Outline(params Point[] points){
                for(int i=0;i<points.Length;i++){
                    var a=points[i];var b=points[(i+1)%points.Length];
                    if(!a.Equals(b))edges.Add(new Edge(a,b));
                }
            }
            Outline(new Point(0,0),new Point(cut.Length,0),new Point(cut.Length,thickness),new Point(0,thickness));
            foreach(var v in cut.Voids)
                Outline(new Point(v.Left,v.Low),new Point(v.TopLeft,v.High),
                    new Point(v.TopRight,v.High),new Point(v.Right,v.Low));
            Balance(edges);
        }
    }
}
