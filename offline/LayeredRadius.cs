using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;

namespace SWOffline.Layout {
    // A uniform window shares one mark. Otherwise each corner owns its arc.
    internal sealed class LayeredRadius {
        internal readonly bool Back,Through;
        internal readonly Edge[] Corners;
        internal readonly Point Center;
        internal readonly double Radius,Width,Height;
        internal readonly double Clearance;
        internal readonly int Index;
        internal bool Individual=>Index>=0;
        internal LayeredRadius(ReliefProfile p){
            Index=-1;Width=p.SpanX;Height=p.SpanY/2;Radius=p.Radius;Clearance=0;
            Center=new Point(p.Left+Width/2,p.Bottom+1.5*Height);Corners=p.Rims.Skip(4).ToArray();
        }
        LayeredRadius(SlotProfile site,int index){
            var l=site.Layers.Single();
            Through=site.Type==Kind.Through;
            Back=site.Type==Kind.RearBlind;
            var shape=new WindowCorners(l.Boundary);
            if((!Through && !Back && site.Type!=Kind.FrontBlind) || shape.Uniform!=(index<0) ||
                !shape.Radii.SequenceEqual(l.Window.Radii))
                throw new InvalidDataException("G68 请核对矩形窗口加工面与各角半径。");
            Index=index;
            Center=l.Center;Radius=shape.Radii[Math.Max(index,0)];Width=l.Length;Height=l.Width;
            Clearance=shape.Radii.Max();
            Corners=Individual?new[]{shape.Arcs[index]}:Back?
                new[]{shape.Arcs[1],shape.Arcs[0],shape.Arcs[3],shape.Arcs[2]}:shape.Arcs;
        }
        internal static LayeredRadius[] Read(LayeredPlate plate)=>plate.Sites
            .Where(s=>s.Layers.Any(l=>l.Arcs==4)).SelectMany(s=>s.Layers.Single().Window.Uniform?
                new[]{new LayeredRadius(s,-1)}:Enumerable.Range(0,4).Select(i=>new LayeredRadius(s,i))).ToArray();
        internal (Point Center,double W,double H) TextRegion(Point center,double scale){
            if(!Individual)return (center,Width*scale,(Height-2*Clearance)*scale);
            // An inset at the 45 degree tangent clears every corner, including
            // a single fillet larger than half the short side of the window.
            double inset=Clearance*(1-1/Math.Sqrt(2));
            double w=(Width-2*inset)*scale/2,h=(Height-2*inset)*scale/2;
            double dx=(Index==0 || Index==3?-1:1)*(Back?-1:1)*w/2;
            double dy=(Index<2?1:-1)*h/2;
            return (center+new Point(dx,dy),w,h);
        }
        internal bool Matches(string label){
            if(label==null)return false;
            label=label.Trim();
            var prefix=Individual?"R":"4-R";
            if(!label.StartsWith(prefix,StringComparison.Ordinal))return false;
            var number=label.Substring(prefix.Length);
            if(Through && !Individual){
                if(!number.EndsWith("贯穿",StringComparison.Ordinal))return false;
                number=number.Substring(0,number.Length-2);
            }
            return !number.Contains("+") && NominalText.Matches(number,Radius*.001);
        }
    }
}
