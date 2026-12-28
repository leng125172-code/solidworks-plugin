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
        internal static BoreGeometry ForCallout(AxialProfiles h){
            var p=h.Profile;
            var face=p.Rear?Side.Rear:Side.Front;
            var first=p.Walls[0];
            Spec size;
            if(p.Type==HoleProfile.Shape.Straight && p.TipAngle==0){
                size=p.Through?new Spec(Kind.Through,Side.Both,first.A,0,0):
                    new Spec(Kind.Blind,face,first.A,0,Math.Round(p.Depth,6));
            }else if(p.Type==HoleProfile.Shape.Counterbore && p.Through){
                size=new Spec(Kind.Counterbore,face,p.Walls[1].A,first.A,Math.Round(first.End,6));
            }else{
                var shape=p.Type==HoleProfile.Shape.Countersink?"锥形沉头":
                    p.Type==HoleProfile.Shape.Taper?"锥孔":
                    p.Type==HoleProfile.Shape.ConicalShoulder?"锥底台肩":
                    p.Type==HoleProfile.Shape.Straight?"钻尖盲孔":"阶梯孔";
                throw new InvalidDataException($"H25 孔中心 X={h.X}，Y={h.Y} mm，{(p.Rear?"反面":"正面")}{shape}，"+
                    $"{p.Walls.Length} 段，{(p.Through?"贯穿":$"总深 {p.FullDepth:0.######} mm")}。尚未验证对应原生孔注，无法交付。");
            }
            return new BoreGeometry{X=h.X,Y=h.Y,Size=size};
        }
        internal static BoreGeometry[] Classify(double bottom,double top,IEnumerable<Wall> source){
            if(!(top>bottom))throw new InvalidDataException("B01 请核对板面方向。");
            return AxialProfiles.Classify(top,bottom,source.Select(w=>new AxialProfiles.Wall(
                new AxialProfiles.Ring(w.X,w.Y,w.Low,w.D),new AxialProfiles.Ring(w.X,w.Y,w.High,w.D))))
                .Select(ForCallout).ToArray();
        }
    }
}
