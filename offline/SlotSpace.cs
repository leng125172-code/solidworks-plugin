using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Paper-space geometry only. Never use the source view as an obstacle:
    // witness lines necessarily start on the slot or window itself.
    internal sealed class SlotSpace {
        readonly double width,height,gap;
        readonly SheetZones zones;
        readonly Footprint[] neighbors;

        internal SlotSpace(double width,double height,double gap,SheetZones zones,Footprint[] neighbors){
            this.width=width;this.height=height;this.gap=gap;
            this.zones=zones;this.neighbors=neighbors;
        }
        internal bool Fits(IList<Footprint> text,IList<Footprint> lines){
            if(!Point.Finite(width) || !Point.Finite(height) || !Point.Finite(gap) ||
               width<=0 || height<=0 || gap<0 || text.Count==0 || lines.Count==0 ||
               (zones!=null && !zones.Fits(width,height)))return false;
            return zones?.AnnotationConflict(text,lines,gap,out _)==null &&
                text.Concat(lines).All(t=>t.Inside(width,height,gap) &&
                    !neighbors.Any(n=>n.Conflicts(t,gap)));
        }
    }
}
