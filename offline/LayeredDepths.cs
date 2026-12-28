using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    // One local depth profile per site. Start/End bound the cut on the stock;
    // other features along that same cut must remain visible in the CAD section.
    internal sealed class LayeredDepths {
        internal readonly int Site;
        internal readonly Kind Type;
        internal readonly Point Center,Start,End;
        internal readonly double Angle,FrontDepth,RearDepth,Web,ShoulderDepth,FlankAngle;
        internal readonly Segment[] Layers;

        // Removed material in the local section, ordered from Z minimum to maximum.
        internal readonly struct Segment {
            internal readonly double Low,High,LowWidth,HighWidth;
            internal Segment(double low,double high,double lowWidth,double highWidth){
                Low=low;High=high;LowWidth=lowWidth;HighWidth=highWidth;
            }
        }

        const double Tol=1e-6;
        static bool Near(double a,double b)=>Math.Abs(a-b)<Tol;
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("G60 剖切方向、切除层、台肩或中间余厚与槽壁不符。");
        }
        LayeredDepths(LayeredPlate plate,int site){
            Site=site;
            var p=plate.Sites[site];
            Type=p.Type;
            var first=p.Layers.First();var last=p.Layers.Last();
            Center=first.Center;
            bool verticalWindow=(Type==Kind.FrontBlind || Type==Kind.RearBlind) &&
                first.Arcs!=2 && first.Width>first.Length;
            Angle=verticalWindow?0:(first.Degrees+90)%180;
            double rad=Angle*Math.PI/180;
            var direction=new Point(Math.Cos(rad),Math.Sin(rad));
            double Limit(double origin,double span,double component)=>
                Math.Abs(component)<1e-12?double.PositiveInfinity:
                (component>0?span-origin:-origin)/component;
            double Reach(int sign)=>Math.Min(Limit(Center.X,plate.Width,sign*direction.X),
                Limit(Center.Y,plate.Height,sign*direction.Y));
            double before=Reach(-1),after=Reach(1);
            Require(before>Tol && after>Tol);
            Start=Center-direction*before;
            End=Center+direction*after;

            // Measure the two actual straight rails crossed at mid-pitch.
            // A tangent, a corner hit, or a missing rail cannot establish width.
            double Measure(Layer layer){
                Require(!layer.Open && Near(Center.X,layer.Center.X) && Near(Center.Y,layer.Center.Y) &&
                    Near(layer.Degrees,first.Degrees) && layer.Low>=0 && layer.High<=plate.Thickness);
                Layer read;
                try{read=new Layer(layer.Low,layer.High,layer.Boundary,plate.Width);}
                catch(InvalidDataException e){
                    throw new InvalidDataException("G60 横剖所在层的轮廓已变化。",e);
                }
                Require(read.Arcs==layer.Arcs && Near(read.Length,layer.Length) && Near(read.Width,layer.Width)
                    && Near(read.Radius,layer.Radius) && Near(read.Center.X,Center.X) && Near(read.Center.Y,Center.Y));
                var points=new List<double>();
                double Across(Point v)=>direction.X*v.Y-direction.Y*v.X;
                foreach(var edge in layer.Boundary.Where(e=>e.Sweep==0)){
                    var a=edge.A-Center;var b=edge.B-Center;
                    var u=Across(a);var v=Across(b);
                    if(u*v>=0)continue;
                    Require(Math.Abs((b-a).Dot(direction))<Tol);
                    points.Add((a+(b-a)*(u/(u-v))).Dot(direction));
                }
                double width=verticalWindow?layer.Length:layer.Width;
                Require(points.Count==2 && Near(points.Min(),-width/2) && Near(points.Max(),width/2)
                    && points.Min()>-before && points.Max()<after);
                return width;
            }
            var widths=p.Layers.Select(Measure).ToArray();
            if(Type==Kind.Dovetail){
                Require(widths.Length>=3 && first.Low>Tol && last.High==plate.Thickness &&
                    widths[0]-widths.Last()>Tol);
                FrontDepth=plate.Thickness-first.Low;
                Web=first.Low;
                FlankAngle=Math.Atan2(FrontDepth,(widths[0]-widths.Last())/2)*180/Math.PI;
                Require(Near(FlankAngle,p.FlankAngle) && Near(FrontDepth,p.Depth));
                for(int i=0;i<widths.Length;i++){
                    var l=p.Layers[i];
                    Require(l.Low==l.High && (i==0 || l.Low>p.Layers[i-1].Low) &&
                        Near(widths[i],widths[0]+(widths.Last()-widths[0])*(l.Low-first.Low)/FrontDepth));
                }
                Layers=new[]{new Segment(first.Low,last.High,widths[0],widths.Last())};
                return;
            }
            Require(p.Layers.All(l=>l.High-l.Low>Tol));
            Layers=p.Layers.Select((l,i)=>new Segment(l.Low,l.High,widths[i],widths[i])).ToArray();
            if(Type==Kind.FrontBlind || Type==Kind.RearBlind){
                Require(Layers.Length==1 && (Type==Kind.FrontBlind?last.High==plate.Thickness:first.Low==0));
                if(Type==Kind.FrontBlind)FrontDepth=plate.Thickness-first.Low;
                else RearDepth=last.High;
                Web=plate.Thickness-FrontDepth-RearDepth;
                Require(Web>Tol && Near(p.Depth,FrontDepth+RearDepth));
            }else{
                Require(Layers.Length==2 && last.High==plate.Thickness && first.High<=last.Low);
                if(Type==Kind.Tee){
                    Require(first.Low>Tol && first.High==last.Low && widths[0]-widths[1]>Tol);
                    FrontDepth=plate.Thickness-first.Low;
                    ShoulderDepth=plate.Thickness-last.Low;
                    Web=first.Low;
                    Require(Near(p.Depth,FrontDepth));
                }else{
                    Require(first.Low==0);
                    FrontDepth=plate.Thickness-last.Low;
                    RearDepth=first.High;
                    Web=last.Low-first.High;
                    if(Type==Kind.Stepped){
                        Require(Web==0 && widths[1]-widths[0]>Tol && Near(FrontDepth,p.Depth));
                        ShoulderDepth=FrontDepth;
                    }else Require(Type==Kind.Opposed && Web>Tol);
                }
            }
            Require(Near(Web,p.Web) && Near(FrontDepth+RearDepth+Web,plate.Thickness));
        }

        internal static LayeredDepths[] Read(LayeredPlate plate){
            Require(plate!=null && plate.Sites.All(s=>s!=null && s.Layers.All(l=>l!=null)));
            var results=new List<LayeredDepths>();
            for(int i=0;i<plate.Sites.Length;i++)
                if(plate.Sites[i].Type!=Kind.Through)results.Add(new LayeredDepths(plate,i));
            return results.ToArray();
        }
    }
}
