using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;

namespace SWOffline.Layout {
    // A rail is a straight model edge on the actual entry face.
    // Two physically different mouths can share a width or even a projected outline.
    internal sealed class LayeredWidths {
        internal readonly Edge A,B;
        internal readonly bool Back,ThroughLabel,Reference;
        internal readonly double Value;
        internal readonly Point Anchor;
        internal readonly int Site;
        internal readonly char Axis;
        LayeredWidths(int site,bool back,Edge a,Edge b,double value,SlotProfile profile){
            Site=site;Back=back;A=a;B=b;Value=value;
            var ab=a.B-a.A;
            var cd=b.B-b.A;
            var length=Math.Sqrt(ab.Dot(ab));
            if(length<1e-6 || Math.Abs(ab.X*cd.Y-ab.Y*cd.X)>1e-5 ||
                Math.Abs(Math.Abs(ab.X*(b.A.Y-a.A.Y)-ab.Y*(b.A.X-a.A.X))/length-value)>1e-5)
                throw new InvalidDataException("G55 轮廓边与槽宽不符。");
            Axis=Math.Abs(ab.X)<1e-6?'X':Math.Abs(ab.Y)<1e-6?'Y':'A';
            Anchor=(a.A+a.B+b.A+b.B)*.25;
            var rim=profile.Layers[0];
            Reference=profile.Type==Kind.Through && rim.Arcs==0;
            ThroughLabel=Reference || (profile.Type==Kind.Through && (rim.Arcs==1 || rim.Arcs==2 ||
                (Axis=='X' && rim.Window!=null && !rim.Window.Uniform)));
        }
        internal bool LabelMatches(string[] fragments,bool parentheses){
            if(ThroughLabel)return parentheses==Reference && NominalText.Through(fragments,Value*.001,Reference);
            return !parentheses && fragments!=null && fragments.Length==1 &&
                NominalText.Matches(fragments[0],Value*.001);
        }
        internal static LayeredWidths[] Read(LayeredPlate plate){
            var marks=new List<LayeredWidths>();
            for(int i=0;i<plate.Sites.Length;i++){
                var s=plate.Sites[i];
                void Rim(SlotProfile.Layer layer,bool back){
                    if(Math.Abs(back?layer.Low:layer.High-plate.Thickness)>1e-6)
                        throw new InvalidDataException("G55 截面没有到达指定加工面。");
                    var lines=layer.Boundary.Where(e=>e.Sweep==0).ToArray();
                    void Pair(Edge[] edges,double value){
                        if(edges.Length!=2)throw new InvalidDataException("G55 槽边或窗边不完整。");
                        marks.Add(new LayeredWidths(i,back,edges[0],edges[1],value,s));
                    }
                    if(layer.Arcs==2)Pair(lines,layer.Width);
                    else{
                        // The closing line of an opening is virtual.
                        // Four ordinates locate a square-corner opening. Keep only
                        // a reference width to carry its through designation.
                        if(s.Type!=Kind.Through || layer.Arcs!=0)
                            Pair(lines.Where(e=>layer.Exit.Y!=0?Math.Abs(e.A.X-e.B.X)<1e-6:
                                Math.Abs(e.A.Y-e.B.Y)<1e-6).ToArray(),layer.Width);
                        if(layer.Arcs==4 || (layer.Arcs==0 && s.Type!=Kind.Dovetail && s.Type!=Kind.Tee))
                            Pair(lines.Where(e=>Math.Abs(e.A.X-e.B.X)<1e-6).ToArray(),layer.Length);
                    }
                }
                if(s.Type!=Kind.RearBlind)Rim(s.Layers.Last(),false);
                if(s.Type==Kind.RearBlind || s.Type==Kind.Opposed || s.Type==Kind.Stepped)
                    Rim(s.Layers[0],true);
            }
            return marks.ToArray();
        }
    }
}
