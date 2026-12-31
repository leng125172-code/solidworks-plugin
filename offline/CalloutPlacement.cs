using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Applies only inside an isolated working copy. The caller discards the
    // copy on exceptions. The CAD solver may reroute the leader on every move.
    internal static class CalloutPlacement {
        public enum Result { Unchanged, Placed, NeedsReview }
        static Mark Read(IDisplayDimension d,INote note)=>
            new Mark(d,note==null?DisplayReader.Read(d):DisplayReader.ReadNote(note));
        static IEnumerable<(Mark mark,bool hole)> Anchors(IList<IDisplayDimension> others,
            IList<CompoundNotes.Pair> compounds){
            foreach(var other in others)yield return (Read(other,null),other.IsHoleCallout());
            if(compounds!=null)foreach(var p in compounds)yield return (Read(p.Mouth,p.Note),true);
        }
        static bool Clear(Mark mark,IEnumerable<(Mark mark,bool hole)> others,
                          Footprint view,double w,double h,double gap,SheetZones zones,ViewEnvelope[] neighbors,
                          Func<IList<Footprint>,bool> hitsRim,bool separateRows){
            if(mark.Review.Count!=0)return false;
            if(hitsRim!=null && hitsRim(mark.Lines))return false;
            if(neighbors!=null && neighbors.Any(n=>n.TextHit(mark,gap)||n.LineHit(mark,gap)))return false;
            if(zones!=null && (!zones.Fits(w,h) || zones.AnnotationConflict(mark.Text,mark.Lines,gap,out _)!=null))return false;
            if(mark.Lines.Any(l=>!l.Inside(w,h,gap)))return false;
            if(mark.Text.Any(t=>!t.Inside(w,h,gap)||t.Conflicts(view,gap)))return false;
            foreach(var other in others){
                var fixedMark=other.mark;
                if(separateRows && other.hole && CalloutSearch.CrowdedRows(mark.Text,fixedMark.Text,gap))return false;
                if(fixedMark.Review.Count!=0 || mark.TextHits(fixedMark,gap) || mark.LeaderHitsDimension(fixedMark,gap) ||
                   mark.LeaderHitsLeader(fixedMark,gap) || mark.Crosses(fixedMark,gap) || fixedMark.Crosses(mark,gap))return false;
            }
            return true;
        }

        public static Result TryPlace(IModelDoc2 doc,IDisplayDimension item,
            IList<IDisplayDimension> others,Footprint view,double w,double h,
            double gap,out int attempts,SheetZones zones=null,ViewEnvelope[] neighbors=null,
            Func<IList<Footprint>,bool> hitsRim=null,bool separateRows=false,IList<CompoundNotes.Pair> compounds=null)=>
            Search(doc,item,null,others,view,w,h,gap,out attempts,zones,neighbors,hitsRim,separateRows,compounds);

        internal static Result Search(IModelDoc2 doc,IDisplayDimension item,INote note,
            IList<IDisplayDimension> others,Footprint view,double w,double h,double gap,out int attempts,
            SheetZones zones,ViewEnvelope[] neighbors,Func<IList<Footprint>,bool> hitsRim,
            bool separateRows,IList<CompoundNotes.Pair> compounds){
            attempts=0;
            var ann=note==null?(IAnnotation)item.GetAnnotation():(IAnnotation)note.GetAnnotation();
            string linked=note?.PropertyLinkedText;
            bool Attached()=>item.IsHoleCallout() && !ann.IsDangling() &&
                (note==null || (ann.GetLeaderCount()==1 && !String.IsNullOrEmpty(linked) && note.PropertyLinkedText==linked));
            if(!Attached())return Result.NeedsReview;
            var initial=Read(item,note);
            var anchors=Anchors(others,compounds).ToArray();
            if(initial.Review.Count>0 || anchors.Any(o=>o.mark.Review.Count>0))
                return Result.NeedsReview;
            if(Clear(initial,anchors,view,w,h,gap,zones,neighbors,hitsRim,separateRows))return Result.Unchanged;
            var origin=(double[])ann.GetPosition();
            double mm=item.GetDimension2(0).SystemValue*1000;
            // Exhaust nearby candidates before a larger move. The same-view
            // trial keeps its original vertical-only ten-position search.
            var moves=new[]{6,12,18,24,30}.SelectMany(distance=>
                neighbors!=null && neighbors.Length>0
                ? new[]{new Point(0,distance),new Point(0,-distance),
                        new Point(-distance,0),new Point(distance,0)}
                : new[]{new Point(0,distance),new Point(0,-distance)});
            if(neighbors!=null && neighbors.Length>0){
                var views=new[]{view}.Concat(neighbors.Select(n=>n.Box)).ToArray();
                var obstacles=anchors.SelectMany(a=>a.mark.Text.Concat(a.mark.Lines)).ToArray();
                moves=CalloutSearch.TightRows(initial.Text,obstacles,gap).Concat(moves)
                    .Concat(CalloutSearch.Alternatives(initial.Text,views,obstacles,zones,w,h,gap));
            }
            foreach(var delta in moves){
                attempts++;
                bool moved=ann.SetPosition2(origin[0]+delta.X*.001,origin[1]+delta.Y*.001,origin[2]);
                doc.ForceRebuild3(false);
                if(moved && Math.Abs(item.GetDimension2(0).SystemValue*1000-mm)<.001 &&
                   Attached() && Clear(Read(item,note),Anchors(others,compounds),view,w,h,gap,zones,neighbors,hitsRim,separateRows))
                    return Result.Placed;
            }
            if(!ann.SetPosition2(origin[0],origin[1],origin[2]))
                throw new InvalidOperationException("Discard working copy: rollback refused");
            doc.ForceRebuild3(false);
            var actual=(double[])ann.GetPosition();
            if(Math.Abs(origin[0]-actual[0])>1e-6 || Math.Abs(origin[1]-actual[1])>1e-6 ||
               !Attached() || Math.Abs(item.GetDimension2(0).SystemValue*1000-mm)>.001)
                throw new InvalidOperationException("Discard working copy: rollback failed");
            return Result.NeedsReview;
        }
    }
}
