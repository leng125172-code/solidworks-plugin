using System;
using System.Linq;
using System.IO;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // A section is taken from removed stock, in model mm. The caller must
    // establish planar shoulders and straight walls before supplying layers.
    internal sealed class SlotProfile {
        internal enum Kind { Through,FrontBlind,RearBlind,Opposed,Stepped,Dovetail,Tee }
        internal sealed class Layer {
            internal readonly double Low,High,Length,Width,Pitch,Degrees,Radius;
            internal readonly Point Center,Exit;
            internal readonly bool Open;
            internal readonly int Arcs;
            internal readonly Edge[] Boundary;
            internal readonly WindowCorners Window;
            internal double Area=>Window!=null?Window.Area:Open?(Length-Radius)*Width+Math.PI*Radius*Radius/2:
                Length*Width-(4-Math.PI)*Radius*Radius;
            internal Layer(double low,double high,Edge[] edges,double stockWidth,double stockHeight=double.NaN){
                Low=low;High=high;Boundary=edges.ToArray();
                var arcs=edges.Where(e=>e.Sweep!=0).ToArray();
                Arcs=arcs.Length;
                Require(edges.All(e=>Point.Finite(e.Sweep)));
                if(Arcs==1){
                    // A notch has one real semicircle and two rails. The
                    // fourth line closes the removed solid on the stock edge.
                    var a=arcs[0];var p=a.Center;
                    var direction=p-a.Mid;
                    bool horizontal=Math.Abs(direction.Y)<1e-6;
                    Radius=Math.Abs(horizontal?direction.X:direction.Y);
                    Require(edges.Length==4 && Radius>1e-6 && Close(a.Sweep,Math.PI) &&
                        (horizontal || Math.Abs(direction.X)<1e-6));
                    Exit=horizontal?new Point(Math.Sign(direction.X),0):new Point(0,Math.Sign(direction.Y));
                    Degrees=horizontal?0:90;
                    // Old callers supplying only width can only certify a
                    // right-hand mouth. Four-way reading needs both extents.
                    Require(Exit.X==1 || (Point.Finite(stockHeight) && stockHeight>0));
                    var mouth=EdgeNotch.Mouth(p,Exit,stockWidth,stockHeight);
                    Width=Radius*2;Length=(mouth-a.Mid).Dot(Exit);
                    Require(Length>Radius+1e-6);
                    var n=new Point(-Exit.Y,Exit.X)*Radius;
                    foreach(var expected in new[]{new Edge(p+n,mouth+n),new Edge(p-n,mouth-n),
                        new Edge(mouth-n,mouth+n),new Edge(p-n,p+n,p,Math.PI,p-Exit*Radius)})
                        Require(edges.Count(expected.Same)==1);
                    Center=p;Open=true;
                    return;
                }
                if(Arcs==2){
                    var p=arcs[0].Center;var q=arcs[1].Center;
                    var delta=q-p;
                    Pitch=Math.Sqrt(delta.Dot(delta));
                    Require(Pitch>1e-6);
                    var u=delta*(1/Pitch);var v=new Point(-u.Y,u.X);
                    Point Transform(Point w)=>new Point((w-p).Dot(u),(w-p).Dot(v));
                    var contour=new WindowContour(edges.Select(e=>new Edge(Transform(e.A),Transform(e.B),
                        Transform(e.Center),e.Sweep,Transform(e.Mid))).ToArray());
                    Radius=contour.Radius;Width=2*Radius;Length=Pitch+Width;
                    Center=(p+q)*.5;
                    Degrees=(Math.Atan2(u.Y,u.X)*180/Math.PI+180)%180;
                    return;
                }
                if(Arcs==4){
                    Window=new WindowCorners(edges);
                    Center=new Point((Window.Left+Window.Right)/2,(Window.Top+Window.Bottom)/2);
                    Length=Window.Right-Window.Left;Width=Window.Top-Window.Bottom;
                    Radius=Window.Radii.Max(); // clearance only; labels use individual corners
                    return;
                }
                var window=new WindowContour(edges);
                Center=new Point((window.Left+window.Right)/2,(window.Top+window.Bottom)/2);
                Length=window.Right-window.Left;Width=window.Top-window.Bottom;Radius=window.Radius;
            }
        }
        internal readonly Layer[] Layers;
        internal readonly Kind Type;
        internal readonly double Web,FlankAngle,Depth;
        static bool Close(double a,double b)=>Math.Abs(a-b)<1e-6;
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("S01 槽壁、开口方向或余厚不明确，请核对剖面。");
        }
        internal SlotProfile(double thickness,double voidVolume,params Layer[] source){
            Require(Point.Finite(thickness) && thickness>0 && source.Length>0);
            Layers=source.OrderBy(a=>a.Low).ToArray();
            var bottom=Layers.First();var top=Layers.Last();
            Require(Layers.All(a=>a.Low>=0 && a.Low<=a.High && a.High<=thickness &&
                Close(a.Center.X,top.Center.X) && Close(a.Center.Y,top.Center.Y) &&
                Close(a.Degrees,top.Degrees) && a.Arcs==top.Arcs));
            bool rear=bottom.Low==0,front=top.High==thickness;
            Require(front || rear);
            void CheckVolume(double calculated){
                Require(Point.Finite(voidVolume) && voidVolume>0 && Math.Abs(voidVolume-calculated)<=1e-7*voidVolume);
            }
            if(Layers.Length>=3){
                // Symmetric dovetail, straight in X. Reject curved or stepped tapers.
                Require(front && !rear && bottom.Width>top.Width && top.High>bottom.Low);
                Depth=thickness-bottom.Low;
                double run=(bottom.Width-top.Width)/2;
                for(int i=0;i<Layers.Length;i++){
                    var a=Layers[i];
                    Require(a.Arcs==0 && a.Low==a.High && (i==0 || a.Low>Layers[i-1].Low) &&
                        Close(a.Length,top.Length) && Close(a.Width,top.Width+2*run*(thickness-a.Low)/Depth));
                }
                CheckVolume(Depth*(bottom.Area+top.Area)/2);
                Type=Kind.Dovetail;FlankAngle=Math.Atan2(Depth,run)*180/Math.PI;
                return;
            }
            Require(Layers.All(a=>a.High>a.Low));
            CheckVolume(Layers.Sum(a=>a.Area*(a.High-a.Low)));
            if(Layers.Length==1){
                Depth=top.High-top.Low;Web=thickness-Depth;
                Type=front && rear?Kind.Through:front?Kind.FrontBlind:Kind.RearBlind;
                return;
            }
            if(front && !rear && top.Arcs==0 && top.Low==bottom.High){
                Require(Close(top.Length,bottom.Length) && top.Width<bottom.Width);
                Depth=thickness-bottom.Low;Web=bottom.Low;Type=Kind.Tee;
                return;
            }
            Require(front && rear && top.Low>=bottom.High && top.Arcs==2);
            Web=top.Low-bottom.High;
            if(Web>0){
                Require(Web>1e-6);
                Type=Kind.Opposed;
            }else{
                Require(top.Length>bottom.Length && top.Width>bottom.Width);
                Type=Kind.Stepped;Depth=thickness-top.Low;
            }
        }
    }
}
