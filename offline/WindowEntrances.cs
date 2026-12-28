using System.Linq;

namespace SWOffline.Layout {
    // Entry selection only. Never infer a through cut by counting its mouths.
    internal sealed class WindowEntrances {
        int front,rear;
        bool square,unequal,slot,inclined,internalRing;
        // Full circular edges on a horizontal face inside the stock indicate
        // a potential shoulder or blind floor. Depth still comes from the solid.
        internal bool HasRoundOpening{get;private set;}
        internal void ObserveRing(double z,double bottom,double top,bool inner=false){
            // A stock-face inner circle triggers inspection only. Count the
            // resolved bores later, never both mouths of a through hole.
            if(inner && (System.Math.Abs(z-bottom)<=1e-9 || System.Math.Abs(z-top)<=1e-9))
                HasRoundOpening=true;
            if(z>bottom+1e-9 && z<top-1e-9)internalRing=true;
        }
        // A diagonal rail is a routing hint only. Recheck both walls, both
        // end caps, stock depth and volume before identifying a through slot.
        internal void ObserveRails(Point[] vectors,int arcs){
            if(vectors.Length==2 && arcs>=2 && vectors.Any(v=>
                System.Math.Abs(v.X)>1e-6 && System.Math.Abs(v.Y)>1e-6))inclined=true;
        }
        internal void Observe(bool back,int lines,params double[] radiiMm){
            if(lines==2 && radiiMm.Length>=2)slot=true;
            if(lines!=4 || (radiiMm.Length!=0 && radiiMm.Length<4))return;
            if(back)rear++;else front++;
            if(radiiMm.Length==0)square=true;
            else if(radiiMm.Max()-radiiMm.Min()>1e-6)unequal=true;
        }
        // Routing hints only. Distinct coaxial radii avoid mistaking split
        // cylinders, separate holes, or a single counterbore for three stages.
        internal bool Route(bool cone,System.Collections.Generic.IEnumerable<(double X,double Y,double R)> walls,bool scheduled=false){
            if(NeedsLayers)return true;
            if(!slot && front+rear==0)return false;
            return cone || (slot && (scheduled || internalRing)) || walls.GroupBy(w=>(System.Math.Round(w.X,6),System.Math.Round(w.Y,6)))
                .Any(g=>g.Select(w=>System.Math.Round(w.R,6)).Distinct().Count()>=(slot?2:3));
        }
        internal bool NeedsLayers=>inclined || slot && front+rear>0 || square || unequal || front>1 || rear>1 || front!=rear;
    }
}
