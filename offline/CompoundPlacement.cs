using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal static class CompoundPlacement {
        internal static readonly string[] Reasons=new[]{"原生引用","显示数据","已有标注","孔口净距","邻近视图","图框禁区","纸边",
                    "主视轮廓","标注行距","文字间距","尺寸线","引线间距","文字压线","位置锁定","注释边界","线段数据"};
        // In a lifted row the automatic arrow can stay pinned to the
        // underside even after moving the text. Use the current arrow plane.
        internal static bool Aim(IModelDoc2 doc,CompoundNotes.Pair pair,PlateRims rims,BoreGeometry bore){
            var a=(IAnnotation)pair.Note.GetAnnotation();
            if(a.IsDangling() || a.GetLeaderCount()!=1)return false;
            var points=a.GetLeaderPointsAtIndex(0) as double[];
            if(points==null || points.Length<6 || !points.All(Point.Finite))return false;
            var elbow=new Point(points[3]*1000,points[4]*1000);
            var target=rims.UpperTip(bore,elbow);
            if(!target.HasValue)return false;
            var xy=target.Value;
            if(!a.SetLeaderAttachmentPointAtIndex(0,xy.X*.001,xy.Y*.001,points[2]))return false;
            doc.ForceRebuild3(false);
            CompoundNotes.Check(pair,bore);
            var fresh=a.GetLeaderPointsAtIndex(0) as double[];
            if(fresh==null || fresh.Length<6 || !fresh.All(Point.Finite))return false;
            var tip=new Point(fresh[0]*1000,fresh[1]*1000);
            return rims.OnRim(bore,tip) && tip.Y>=rims.Center(bore).Y;
        }
        // Use the visible note's display data and leader. Its hidden source
        // dimension supplies the hole type and measured diameter only.
        internal static void Place(IModelDoc2 doc,CompoundNotes.Pair pair,
            List<IDisplayDimension> fixedItems,List<CompoundNotes.Pair> otherNotes,
            Footprint outline,double w,double h,double gap,SheetZones zones,
            ViewEnvelope[] neighbors,Func<IList<Footprint>,bool> hitsRim){
            var rejected=new List<CalloutPlacement.Obstacle>();
            var result=CalloutPlacement.Search(doc,pair.Mouth,pair.Note,fixedItems,
                outline,w,h,gap,out _,zones,neighbors,hitsRim,true,otherNotes,rejected.Add);
            if(result==CalloutPlacement.Result.NeedsReview){
                string reasons=String.Join("、",rejected.GroupBy(x=>x).OrderByDescending(g=>g.Count())
                    .Select(g=>Reasons[(int)g.Key]+"("+g.Count()+")"));
                throw new InvalidDataException("B18 组合孔排版未通过，请核对"+reasons+"。");
            }
        }
    }
}
