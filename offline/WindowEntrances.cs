using System.Linq;

namespace SWOffline.Layout {
    // Entry selection only. Never infer a through cut by counting its mouths.
    internal sealed class WindowEntrances {
        int front,rear;
        bool square,unequal,slot;
        internal void Observe(bool back,int lines,params double[] radiiMm){
            if(lines==2 && radiiMm.Length>=2)slot=true;
            if(lines!=4 || (radiiMm.Length!=0 && radiiMm.Length<4))return;
            if(back)rear++;else front++;
            if(radiiMm.Length==0)square=true;
            else if(radiiMm.Max()-radiiMm.Min()>1e-6)unequal=true;
        }
        internal bool NeedsLayers=>slot && front+rear>0 || square || unequal || front>1 || rear>1 || front!=rear;
    }
}
