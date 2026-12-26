using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Coordinates and diameters in mm. In the unrotated front view +Z faces the viewer.
    internal sealed class BoreGeometry {
        internal enum Kind { Through, Blind, Counterbore }
        internal enum Side { Both, Front, Rear }
        internal readonly struct Wall {
            internal readonly double X,Y,D,Low,High;
            internal Wall(double x,double y,double diameter,double a,double b){
                X=x;Y=y;D=diameter;Low=Math.Min(a,b);High=Math.Max(a,b);
            }
        }
        internal readonly struct Spec {
            internal readonly Kind Type;
            internal readonly Side Face;
            internal readonly double Pilot,Outer,Depth;
            internal double RemovedVolume(double thickness){
                var volume=Pilot*Pilot*(Type==Kind.Blind?Depth:thickness);
                if(Type==Kind.Counterbore)volume+=(Outer*Outer-Pilot*Pilot)*Depth;
                return Math.PI*volume/4;
            }
            internal Spec(Kind kind,Side side,double pilot,double outer,double depth){
                Type=kind;Face=side;Pilot=pilot;Outer=outer;Depth=depth;
            }
        }
        internal double X,Y;
        internal Spec Size;
        internal static double Mm(double m)=>Math.Round(m*1000,6);
        static void Check(bool ok){
            if(!ok)throw new InvalidDataException("B01 孔壁不连续、未开口或存在多级孔，请核对剖视图。");
        }
        internal static BoreGeometry[] Classify(double bottom,double top,IEnumerable<Wall> source){
            Check(Point.Finite(bottom) && Point.Finite(top) && top>bottom);
            var result=new List<BoreGeometry>();
            foreach(var group in source.GroupBy(w=>new {w.X,w.Y})){
                var walls=group.OrderBy(w=>w.Low).ToArray();
                Check(walls.Length<=2 && walls.All(w=>Point.Finite(w.X) && Point.Finite(w.Y) && Point.Finite(w.D)
                    && w.D>0 && w.Low>=bottom && w.High<=top && w.High>w.Low));
                var first=walls[0];var last=walls[walls.Length-1];
                bool front=last.High==top,rear=first.Low==bottom;
                Check(front || rear);
                Spec size;
                if(walls.Length==1){
                    size=front && rear?new Spec(Kind.Through,Side.Both,first.D,0,0):
                        new Spec(Kind.Blind,front?Side.Front:Side.Rear,first.D,0,Math.Round(first.High-first.Low,6));
                }else{
                    Check(front && rear && first.High==last.Low && first.D!=last.D);
                    var outer=first.D>last.D?first:last;
                    size=new Spec(Kind.Counterbore,first.D>last.D?Side.Rear:Side.Front,Math.Min(first.D,last.D),
                        outer.D,Math.Round(outer.High-outer.Low,6));
                }
                result.Add(new BoreGeometry{X=first.X,Y=first.Y,Size=size});
            }
            Check(result.Count>0);
            return result.ToArray();
        }
    }
}
