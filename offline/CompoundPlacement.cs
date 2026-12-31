using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal static class CompoundPlacement {
        internal static readonly string[] Reasons=new[]{"原生引用","显示数据","已有标注","孔口净距","邻近视图","图框禁区","纸边",
                    "主视轮廓","标注行距","文字间距","尺寸线","引线间距","文字压线","位置锁定","注释边界","线段数据"};
        // Numeric diagnostics for a rejected placement only. The controller
        // never stores user text. Offsets are in paper hundredths of a mm.
        internal sealed class Trace {
            internal int Pick,Passes,Reattach;
            internal string Immediate="0",Rebuilt="0";
            int first,last;
            internal int Stage {
                get=>last;
                set{last=value;if(Passes==1)first=value;}
            }
            internal string Before="0",After="0",Lowest="0";
            internal static int Unit(double value)=>(int)Math.Round(Math.Max(-999999,Math.Min(999999,value*100)));
            internal static string Offset(Point p,Point axis)=>Unit(p.X-axis.X)+","+Unit(p.Y-axis.Y);
            internal string Summary()=>$" 定位({Pick}/{first}/{Stage}/{Passes}/{Before}/{After}/{Lowest}) 回读({Reattach}/{Immediate}/{Rebuilt})";
        }
        // Observe the current leader before changing it. A valid native
        // attachment is retained rather than reattached on each move.
        internal static bool Aim(IModelDoc2 doc,CompoundNotes.Pair pair,PlateRims rims,BoreGeometry bore,Trace trace){
            trace.Passes++;
            var a=(IAnnotation)pair.Note.GetAnnotation();
            if(a.IsDangling() || a.GetLeaderCount()!=1){trace.Stage=1;return false;}
            var points=a.GetLeaderPointsAtIndex(0) as double[];
            if(!rims.Leader(bore,points,out var tip,out var elbow,out double z)){
                trace.Stage=2;return false;
            }
            var axis=rims.Center(bore);
            if(trace.Passes==1)trace.Before=Trace.Offset(tip,axis)+","+Trace.Offset(elbow,axis);
            trace.After=Trace.Offset(tip,axis);
            if(tip.Y>=axis.Y){trace.Stage=3;return true;}
            var target=rims.UpperTip(bore,elbow);
            if(!target.HasValue){trace.Stage=4;return false;}
            var xy=target.Value;
            doc.ClearSelection2(true);
            try{
                if(!a.Select3(false,null) || !a.SetLeaderAttachmentPointAtIndex(0,xy.X*.001,xy.Y*.001,z)){
                    trace.Stage=5;return false;
                }
            }finally{doc.ClearSelection2(true);}
            bool ReadTip(out Point current){
                var raw=a.GetLeaderPointsAtIndex(0) as double[];
                return rims.Leader(bore,raw,out current,out _,out _);
            }
            if(trace.Passes==1 && ReadTip(out var immediate))
                trace.Immediate=Trace.Offset(immediate,axis);
            doc.ForceRebuild3(false);
            CompoundNotes.Check(pair,bore);
            if(!ReadTip(out var fresh)){trace.Stage=7;return false;}
            if(trace.Passes==1)trace.Rebuilt=Trace.Offset(fresh,axis);
            // A solver may keep the default lower attachment even after the
            // move returned true. Reattach once, with the text already placed,
            // to this note's verified drawing edge. Never attach a free point.
            if(fresh.Y<axis.Y && trace.Reattach==0){
                var refs=a.GetAttachedEntities3() as object[];
                if(refs?.Length!=1 || !(refs[0] is IEdge)){trace.Stage=6;return false;}
                trace.Reattach=a.SetAttachedEntities(refs)?1:2;
                doc.ForceRebuild3(false);
                CompoundNotes.Check(pair,bore);
                if(!ReadTip(out fresh)){trace.Stage=7;return false;}
            }
            trace.After=Trace.Offset(fresh,axis);
            trace.Stage=fresh.Y<axis.Y?8:9;
            return trace.Stage==9;
        }
        // Use the visible note's display data and leader. Its hidden source
        // dimension supplies the hole type and measured diameter only.
        internal static void Place(IModelDoc2 doc,CompoundNotes.Pair pair,
            List<IDisplayDimension> fixedItems,List<CompoundNotes.Pair> otherNotes,
            Footprint outline,double w,double h,double gap,SheetZones zones,
            ViewEnvelope[] neighbors,Func<IList<Footprint>,bool> hitsRim,Action afterMove){
            var rejected=new List<CalloutPlacement.Obstacle>();
            var result=CalloutPlacement.Search(doc,pair.Mouth,pair.Note,fixedItems,
                outline,w,h,gap,out _,zones,neighbors,hitsRim,true,otherNotes,rejected.Add,afterMove);
            if(result==CalloutPlacement.Result.NeedsReview){
                string reasons=String.Join("、",rejected.GroupBy(x=>x).OrderByDescending(g=>g.Count())
                    .Select(g=>Reasons[(int)g.Key]+"("+g.Count()+")"));
                throw new InvalidDataException("B18 组合孔排版未通过，请核对"+reasons+"。");
            }
        }
    }
}
