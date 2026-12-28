using System.Linq;

namespace SWOffline.Layout {
    // Entry selection only. Never infer a through cut by counting its mouths.
    internal sealed class WindowEntrances {
        int front,rear;
        bool square,unequal,slot,inclined;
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
        internal bool NeedsLayers=>inclined || slot && front+rear>0 || square || unequal || front>1 || rear>1 || front!=rear;
    }
}
