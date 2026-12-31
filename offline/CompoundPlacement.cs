using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal static class CompoundPlacement {
        internal static readonly string[] Reasons=new[]{"原生引用","显示数据","已有标注","孔口净距","邻近视图","图框禁区","纸边",
                    "主视轮廓","标注行距","文字间距","尺寸线","引线间距","文字压线","位置锁定","注释边界","线段数据"};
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
