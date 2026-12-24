using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal sealed class SheetReview {
        internal readonly List<string> Findings=new List<string>();
        internal int Count;
        internal int ViewCount;
        internal int TextPairs;
        internal int LinePairs;

        internal static SheetReview Read(IDrawingDoc drawing) {
            var report=new SheetReview();
            var items=new List<KeyValuePair<string,Mark>>();
            var sheet=(IView)drawing.GetFirstView();
            for(var view=(IView)sheet.GetNextView();view!=null;view=(IView)view.GetNextView()){
                report.ViewCount++;
                var seen=new HashSet<string>();
                for(IDisplayDimension d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5()){
                    var label=view.Name+" / "+d.GetNameForSelection();
                    if(!seen.Add(label)){
                        report.Findings.Add("标注标识重复，当前视图需人工核对　"+label);
                        break;
                    }
                    if(((IAnnotation)d.GetAnnotation()).IsDangling())
                        report.Findings.Add("关联悬空　"+label);
                    var mark=new Mark(DisplayReader.Read(d));
                    if(mark.Review.Count!=0)report.Findings.Add("显示数据不完整　"+label);
                    items.Add(new KeyValuePair<string,Mark>(label,mark));
                }
            }
            report.Count=items.Count;
            for(int i=0;i<items.Count;i++){
                var a=items[i];
                for(int j=0;j<i;j++){
                    var b=items[j];
                    if(a.Value.TextHits(b.Value,.25)){
                        report.TextPairs++;
                        report.Findings.Add("文字过近　"+a.Key+" ↔ "+b.Key);
                    }
                    if(a.Value.Crosses(b.Value,0)||b.Value.Crosses(a.Value,0)){
                        report.LinePairs++;
                        report.Findings.Add("文字压线　"+a.Key+" ↔ "+b.Key);
                    }
                }
            }
            return report;
        }
    }
}
