using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;

namespace SWOffline.Layout {
    // One group per physical opening, never group by nominal radius alone.
    internal sealed class LayeredRadius {
        internal readonly bool Back,Through;
        internal readonly Edge[] Corners;
        internal readonly Point Center;
        internal readonly double Radius,Width,Height;
        LayeredRadius(SlotProfile site){
            var l=site.Layers.Single();
            Through=site.Type==Kind.Through;
            Back=site.Type==Kind.RearBlind;
            var shape=new WindowContour(l.Boundary);
            if((!Through && !Back && site.Type!=Kind.FrontBlind) || shape.ArcCount!=4 ||
                Math.Abs(l.Radius-shape.Radius)>1e-6)
                throw new InvalidDataException("G68 请核对圆角矩形的加工面与四角半径。");
            Center=l.Center;Radius=shape.Radius;Width=l.Length;Height=l.Width;
            Corners=l.Boundary.Where(e=>e.Sweep>0).OrderBy(e=>Back?-e.Center.X:e.Center.X)
                .ThenByDescending(e=>e.Center.Y).ToArray();
        }
        internal static LayeredRadius[] Read(LayeredPlate plate)=>plate.Sites
            .Where(s=>s.Layers.Any(l=>l.Arcs==4)).Select(s=>new LayeredRadius(s)).ToArray();
        internal bool Matches(string label){
            if(label==null)return false;
            label=label.Trim();
            if(!label.StartsWith("4-R",StringComparison.Ordinal))return false;
            var number=label.Substring(3);
            if(Through){
                if(!number.EndsWith("贯穿",StringComparison.Ordinal))return false;
                number=number.Substring(0,number.Length-2);
            }
            return !number.Contains("+") && NominalText.Matches(number,Radius*.001);
        }
    }
}
