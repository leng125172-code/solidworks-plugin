using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Record the measured geometry separately from the design stamp. Do not
    // depend on COM edge order, traversal direction or transient object IDs.
    internal static class LayerRecord {
        static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
        static string Text(string s)=>s==null?"-":s.Length.ToString(Inv)+":"+s;
        static string Number(double value,int places=6){
            if(!Point.Finite(value))throw new InvalidDataException("G73 综合板几何值无效。");
            double n=Math.Round(value,places,MidpointRounding.AwayFromZero);
            return n==0?"0":n.ToString("0.#######",Inv);
        }
        static string Values(params double[] values)=>string.Join(",",values.Select(n=>Number(n)));
        static string XY(Point p)=>Values(p.X,p.Y);
        static string Edge(WindowContour.Edge e){
            var a=XY(e.A);var b=XY(e.B);
            string ends=string.CompareOrdinal(a,b)<=0?a+"/"+b:b+"/"+a;
            return e.Sweep==0?ends:ends+"/"+XY(e.Center)+"/"+XY(e.Mid)+"/"+Number(e.Sweep,7);
        }
        static string Sorted(string[] rows)=>string.Concat(rows.OrderBy(r=>r,StringComparer.Ordinal).Select(Text));
        static string Site(SlotProfile s)=>s.Type+"|"+Sorted(s.Layers.Select(l=>
            Values(l.Low,l.High)+"|"+Sorted(l.Boundary.Select(Edge).ToArray())).ToArray());
        static string Hole(BoreGeometry b){
            var s=b.Size;
            string walls=s.Steps==null?"-":string.Join(";",s.Steps.Select(w=>Values(w.Start,w.End,w.A,w.B)));
            return s.Type+"|"+s.Face+"|"+s.Purpose+"|"+Text(s.Tolerance)+"|"+
                Values(b.X,b.Y,s.Pilot,s.Outer,s.Depth,s.TipHeight,s.TipAngle,s.Stock,s.EntryAngle,
                    s.Nominal,s.Pitch,s.ThreadDepth)+"|"+walls+(s.LeftHand?"|LH":"");
        }
        // Counterclockwise from +X. A tiny negative angle can round to 360°
        // when the same edge is recovered on the opposite side of its seam.
        internal static double Bearing(double degrees)=>
            Math.Round(degrees,6,MidpointRounding.AwayFromZero)%360;
        static string Arc(LayeredPlate plate){
            var slots=plate.ArcSlots;
            if(slots.Length!=1 || slots[0]==null || plate.Sites.Length!=0 || plate.Bores.Length!=0 ||
                slots[0].Type!=SlotProfile.Kind.Through || slots[0].Web!=0 ||
                Math.Abs(slots[0].Depth-plate.Thickness)>1e-6)
                throw new InvalidDataException("G73 请核对单个贯穿圆弧槽的加工面、深度及板厚。");
            var p=slots[0];
            return p.Type+"|"+XY(p.Center)+"|"+Values(p.Radius,p.Width,Bearing(p.StartDegrees),
                p.Degrees,p.Depth,p.Web);
        }
        internal static string Create(LayeredPlate plate,string config,string stamp,int count,int isoMode){
            if(plate==null || string.IsNullOrWhiteSpace(config) || count<=0 || isoMode<0 ||
                (stamp!=null && string.IsNullOrWhiteSpace(stamp)))
                throw new InvalidDataException("G73 请核对综合板配置、逐孔依据、尺寸数量和轴测显示模式。");
            var header=Text(config)+Text(stamp)+"|"+
                Values(count,isoMode,plate.Width,plate.Height,plate.Thickness)+"|";
            // Preserve the exact byte sequence of all existing non-arc seals.
            if(plate.ArcSlots.Length!=0)return "Layers/2|"+header+Text(Arc(plate));
            return "Layers/1|"+header+Text(Sorted(plate.Sites.Select(Site).ToArray()))+Text(Sorted(plate.Bores.Select(Hole).ToArray()));
        }
    }
}
