using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Always measure the acute angle to a horizontal model edge. The slope
    // and the view transform select the sector, never a text override.
    internal sealed class LayeredAngles {
        internal readonly Edge Rail,Reference;
        internal readonly Point Anchor,Slide;
        internal readonly double Degrees;
        internal LayeredAngles(LayeredPlate plate,LayeredLengths.Span span,LayeredWidths width){
            void Check(bool ok){
                if(!ok)throw new InvalidDataException("G61 斜槽方向、切边或基准不一致。");
            }
            Check(span.Axis=='A' && width.Axis=='A' && width.Site==span.Site && width.Back==span.Back);
            double y=span.Anchor.Y>=plate.Height/2?plate.Height:0;
            Reference=new Edge(new Point(0,y),new Point(plate.Width,y));
            Point Mid(Edge e)=>(e.A+e.B)*.5;
            Rail=new[]{width.A,width.B}.OrderBy(e=>Math.Abs(Mid(e).Y-y)).First();
            var u=Rail.B-Rail.A;
            if(u.X<0)u=u*(-1);
            var delta=span.Second.Center-span.First.Center;
            Check(Math.Abs(delta.X-u.X)<1e-6 && Math.Abs(delta.Y-u.Y)<1e-6 &&
                Math.Abs(u.Y)>1e-7 && u.X>1e-7);
            Degrees=Math.Atan2(Math.Abs(u.Y),u.X)*180/Math.PI;
            Check(Math.Abs(Degrees-Math.Min(span.Angle,180-span.Angle))<1e-6);
            var mid=Mid(Rail);
            // Point between the tangent and its horizontal projection lies
            // inside the acute sector, including a negative model slope.
            Anchor=new Point(mid.X,(mid.Y+y)*.5);
            var half=Degrees*Math.PI/360;
            Slide=new Point(Math.Sign((mid.Y-y)*u.Y)*Math.Cos(half),Math.Sign(mid.Y-y)*Math.Sin(half));
        }
    }
}
