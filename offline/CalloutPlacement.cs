using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Applies only inside an isolated working copy. The caller discards the
    // copy on exceptions. The CAD solver may reroute the leader on every move.
    internal static class CalloutPlacement {
        public enum Result { Unchanged, Placed, NeedsReview }
        internal enum Obstacle { Reference, Display, Anchor, Rim, View, Zone, Paper, Outline, Rows,
            Text, Dimension, Leader, Cross, Move, Extent, Line }
        static Obstacle DisplayIssue(Mark m)=>m.Review.Contains("unsupported-note-extent") ||
            m.Review.Contains("missing-note-extent")?Obstacle.Extent:
            m.Review.Any(x=>x.Contains("line"))?Obstacle.Line:Obstacle.Display;
        static Mark Read(IDisplayDimension d,CompoundNotes.Pair note)=>
            new Mark(d,note==null?DisplayReader.Read(d):note.Read());
        static IEnumerable<(Mark mark,bool hole)> Anchors(IList<IDisplayDimension> others,
            IList<CompoundNotes.Pair> compounds){
            foreach(var other in others)yield return (Read(other,null),other.IsHoleCallout());
            if(compounds!=null)foreach(var p in compounds)yield return (Read(p.Mouth,p),true);
        }
        static bool Clear(Mark mark,IEnumerable<(Mark mark,bool hole)> others,
                          Footprint view,double w,double h,double gap,SheetZones zones,ViewEnvelope[] neighbors,
                          Func<IList<Footprint>,bool> hitsRim,bool separateRows,Action<Obstacle> reject){
            bool Fail(Obstacle reason){reject?.Invoke(reason);return false;}
            if(mark.Review.Count!=0)return Fail(DisplayIssue(mark));
            if(hitsRim!=null && hitsRim(mark.Lines))return Fail(Obstacle.Rim);
            if(neighbors!=null && neighbors.Any(n=>n.TextHit(mark,gap)||n.LineHit(mark,gap)))return Fail(Obstacle.View);
            if(zones!=null && (!zones.Fits(w,h) || zones.AnnotationConflict(mark.Text,mark.Lines,gap,out _)!=null))
                return Fail(Obstacle.Zone);
            if(mark.Lines.Any(l=>!l.Inside(w,h,gap)) || mark.Text.Any(t=>!t.Inside(w,h,gap)))return Fail(Obstacle.Paper);
            if(mark.Text.Any(t=>t.Conflicts(view,gap)))return Fail(Obstacle.Outline);
            foreach(var other in others){
                var fixedMark=other.mark;
                if(separateRows && other.hole && CalloutSearch.CrowdedRows(mark.Text,fixedMark.Text,gap))return Fail(Obstacle.Rows);
                if(fixedMark.Review.Count!=0)return Fail(Obstacle.Anchor);
                if(mark.TextHits(fixedMark,gap))return Fail(Obstacle.Text);
                if(mark.LeaderHitsDimension(fixedMark,gap))return Fail(Obstacle.Dimension);
                if(mark.LeaderHitsLeader(fixedMark,gap))return Fail(Obstacle.Leader);
                if(mark.Crosses(fixedMark,gap) || fixedMark.Crosses(mark,gap))return Fail(Obstacle.Cross);
            }
            return true;
        }

        public static Result TryPlace(IModelDoc2 doc,IDisplayDimension item,
            IList<IDisplayDimension> others,Footprint view,double w,double h,
            double gap,out int attempts,SheetZones zones=null,ViewEnvelope[] neighbors=null,
            Func<IList<Footprint>,bool> hitsRim=null,bool separateRows=false,IList<CompoundNotes.Pair> compounds=null)=>
            Search(doc,item,null,others,view,w,h,gap,out attempts,zones,neighbors,hitsRim,separateRows,compounds);

        internal static Result Search(IModelDoc2 doc,IDisplayDimension item,CompoundNotes.Pair note,
            IList<IDisplayDimension> others,Footprint view,double w,double h,double gap,out int attempts,
            SheetZones zones,ViewEnvelope[] neighbors,Func<IList<Footprint>,bool> hitsRim,
            bool separateRows,IList<CompoundNotes.Pair> compounds,Action<Obstacle> reject=null,Action afterMove=null,Action<Footprint> measure=null){
            attempts=0;
            var ann=note==null?(IAnnotation)item.GetAnnotation():(IAnnotation)note.Note.GetAnnotation();
            string linked=note?.Linked;
            var offset=note?.RowOffset()??default;
            bool Aligned(){
                var delta=note.RowOffset()-offset;
                return delta.Dot(delta)<1e-6;
            }
            bool Attached()=>item.IsHoleCallout() && !ann.IsDangling() &&
                (note==null || (ann.GetLeaderCount()==1 && !String.IsNullOrEmpty(linked) && note.Linked==linked && Aligned()));
            if(!Attached()){reject?.Invoke(Obstacle.Reference);return Result.NeedsReview;}
            var initial=Read(item,note);
            var anchors=Anchors(others,compounds).ToArray();
            if(initial.Review.Count>0){reject?.Invoke(DisplayIssue(initial));return Result.NeedsReview;}
            if(anchors.Any(o=>o.mark.Review.Count>0)){reject?.Invoke(Obstacle.Anchor);return Result.NeedsReview;}
            if(note!=null && initial.Text.Count==1)measure?.Invoke(initial.Text[0]);
            if(Clear(initial,anchors,view,w,h,gap,zones,neighbors,hitsRim,separateRows,reject))return Result.Unchanged;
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
            bool Move(double x,double y)=>note==null?ann.SetPosition2(x,y,origin[2]):note.MoveTo(doc,x,y);
            foreach(var delta in moves){
                attempts++;
                bool moved=Move(origin[0]+delta.X*.001,origin[1]+delta.Y*.001);
                doc.ForceRebuild3(false);
                if(!moved){reject?.Invoke(Obstacle.Move);continue;}
                afterMove?.Invoke();
                if(!(Math.Abs(item.GetDimension2(0).SystemValue*1000-mm)<.001) || !Attached()){
                    reject?.Invoke(Obstacle.Reference);continue;
                }
                if(Clear(Read(item,note),Anchors(others,compounds),view,w,h,gap,zones,neighbors,hitsRim,separateRows,reject))
                    return Result.Placed;
            }
            if(!Move(origin[0],origin[1]))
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
