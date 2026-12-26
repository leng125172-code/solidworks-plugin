using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Applies only inside an isolated working copy. The caller discards the
    // copy on exceptions. The CAD solver may reroute the leader on every move.
    internal static class CalloutPlacement {
        public enum Result { Unchanged, Placed, NeedsReview }
        static bool Clear(IDisplayDimension item,IList<IDisplayDimension> others,
                          Footprint view,double w,double h,double gap,SheetZones zones){
            var mark=new Mark(DisplayReader.Read(item));
            if(mark.Review.Count!=0 || ((IAnnotation)item.GetAnnotation()).IsDangling())return false;
            if(zones!=null && (!zones.Fits(w,h) || zones.Conflict(mark.Text,gap)!=null))return false;
            if(mark.Text.Any(t=>!t.Inside(w,h,gap)||t.Conflicts(view,gap)))return false;
            foreach(var other in others){
                var fixedMark=new Mark(DisplayReader.Read(other));
                if(fixedMark.Review.Count!=0 || mark.TextHits(fixedMark,gap) ||
                   mark.Crosses(fixedMark,gap) || fixedMark.Crosses(mark,gap))return false;
            }
            return true;
        }

        public static Result TryPlace(IModelDoc2 doc,IDisplayDimension item,
            IList<IDisplayDimension> others,Footprint view,double w,double h,
            double gap,out int attempts,SheetZones zones=null){
            attempts=0;
            var ann=(IAnnotation)item.GetAnnotation();
            if(!item.IsHoleCallout() || ann.IsDangling() ||
               new Mark(DisplayReader.Read(item)).Review.Count>0 ||
               others.Any(o=>new Mark(DisplayReader.Read(o)).Review.Count>0))
                return Result.NeedsReview;
            if(Clear(item,others,view,w,h,gap,zones))return Result.Unchanged;
            var origin=(double[])ann.GetPosition();
            double mm=item.GetDimension2(0).SystemValue*1000;
            foreach(int step in new[]{6,-6,12,-12,18,-18,24,-24,30,-30}){
                attempts++;
                bool moved=ann.SetPosition2(origin[0],origin[1]+step*.001,origin[2]);
                doc.ForceRebuild3(false);
                if(moved && Math.Abs(item.GetDimension2(0).SystemValue*1000-mm)<.001 &&
                   Clear(item,others,view,w,h,gap,zones))return Result.Placed;
            }
            if(!ann.SetPosition2(origin[0],origin[1],origin[2]))
                throw new InvalidOperationException("Discard working copy: rollback refused");
            doc.ForceRebuild3(false);
            var actual=(double[])ann.GetPosition();
            if(Math.Abs(origin[0]-actual[0])>1e-6 || Math.Abs(origin[1]-actual[1])>1e-6 ||
               ann.IsDangling() || Math.Abs(item.GetDimension2(0).SystemValue*1000-mm)>.001)
                throw new InvalidOperationException("Discard working copy: rollback failed");
            return Result.NeedsReview;
        }
    }
}
