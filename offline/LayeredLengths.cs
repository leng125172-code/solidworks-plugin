using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    // Model XY, in stock-local mm. Closed slots use arc-centre pitch.
    // An open slot uses the actual plate edge and the far tangent of the arc.
    internal static class LayeredLengths {
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("G58 槽端圆弧、切边或加工面与槽长不符，请复核。");
        }

        internal sealed class Span {
            internal readonly int Site;
            internal readonly bool Back,Open;
            internal readonly char Axis;
            internal readonly Edge First,Second;
            internal readonly double Value,Total,Angle;
            internal readonly Point Anchor;

            internal Span(int site,bool back,Layer l,LayeredPlate plate){
                Site=site;Back=back;Open=l.Open;
                Require((back?l.Low==0:l.High==plate.Thickness) && l.High>l.Low &&
                    l.Boundary.Length==4 && l.Arcs==(Open?1:2));
                Edge Match(Edge expected){
                    var found=l.Boundary.Where(expected.Same).ToArray();
                    Require(found.Length==1);
                    return found[0];
                }
                // Reconstruct both tangencies from the verified layer. Match
                // actual trims, not just a shared centre or equal radius.
                Angle=l.Degrees;
                double rad=Angle*Math.PI/180;
                var u=new Point(Math.Cos(rad),Math.Sin(rad));
                Axis=Math.Abs(u.X)<1e-9?'Y':Math.Abs(u.Y)<1e-9?'X':'A';
                if(Axis!='Y' && u.X<0)u=u*(-1);
                var normal=new Point(-u.Y,u.X)*l.Radius;
                var start=l.Center-u*(l.Pitch/2);
                var end=Open?new Point(plate.Width,start.Y):l.Center+u*(l.Pitch/2);
                First=Match(new Edge(start-normal,start+normal,start,Math.PI,start-u*l.Radius));
                Match(new Edge(start-normal,end-normal));
                Match(new Edge(start+normal,end+normal));
                if(Open){
                    // The virtual closing edge of the cut is not a second arc.
                    Match(new Edge(end-normal,end+normal));
                    Anchor=First.Center;
                    Value=Total=plate.Width-First.Mid.X;
                }else{
                    Second=Match(new Edge(end-normal,end+normal,end,Math.PI,end+u*l.Radius));
                    Anchor=(First.Center+Second.Center)*.5;
                    var delta=Second.Center-First.Center;
                    Value=Math.Sqrt(delta.Dot(delta));
                    Total=Value+2*l.Radius;
                    Require(Math.Abs(Value-l.Pitch)<1e-6);
                }
                Require(Value>0 && Math.Abs(Total-l.Length)<1e-6);
            }
        }

        internal static Span[] Read(LayeredPlate plate){
            Require(plate!=null);
            var spans=new List<Span>();
            for(int i=0;i<plate.Sites.Length;i++){
                var site=plate.Sites[i];
                Require(site!=null && site.Layers.All(l=>l!=null));
                void Add(Layer layer,bool back){
                    if(layer.Arcs!=1 && layer.Arcs!=2)return;
                    spans.Add(new Span(i,back,layer,plate));
                }
                if(site.Type!=Kind.RearBlind)Add(site.Layers.Last(),false);
                if(site.Type==Kind.RearBlind || site.Type==Kind.Opposed || site.Type==Kind.Stepped)
                    Add(site.Layers.First(),true);
            }
            return spans.ToArray();
        }
    }
}
