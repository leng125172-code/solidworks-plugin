using System;
using System.Collections.Generic;
using System.IO;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal static class CompoundPlacement {
        // Use the visible note's display data and leader. Its hidden source
        // dimension supplies the hole type and measured diameter only.
        internal static void Place(IModelDoc2 doc,CompoundNotes.Pair pair,
            List<IDisplayDimension> fixedItems,List<CompoundNotes.Pair> otherNotes,
            Footprint outline,double w,double h,double gap,SheetZones zones,
            ViewEnvelope[] neighbors,Func<IList<Footprint>,bool> hitsRim){
            var result=CalloutPlacement.Search(doc,pair.Mouth,pair.Note,fixedItems,
                outline,w,h,gap,out _,zones,neighbors,hitsRim,true,otherNotes);
            if(result==CalloutPlacement.Result.NeedsReview)
                throw new InvalidDataException("B18 组合孔注没有足够空间，请核对两行文字、孔口和引线。");
        }
    }
}
