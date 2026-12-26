using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal sealed class SheetReview {
        internal readonly List<string> Findings=new List<string>();
        internal readonly List<IAnnotation[]> Targets=new List<IAnnotation[]>();
        void Add(string message,params IAnnotation[] targets){
            Findings.Add(message);
            Targets.Add(targets);
        }
        internal double MinTextMm=double.PositiveInfinity;
        internal int Count;
        internal int ViewCount;
        internal int TextPairs;
        internal int LinePairs;
        internal int OutsideSheet,ZoneHits;

        internal static SheetReview Read(IDrawingDoc drawing,SheetZones zones=null,double gap=0) {
            var report=new SheetReview();
            var items=new List<KeyValuePair<string,Mark>>();
            var anchors=new List<IAnnotation>();
            var sheet=(IView)drawing.GetFirstView();
            double width=0,height=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref width,ref height);
            width*=1000;
            height*=1000;
            bool valid=Point.Finite(width) && Point.Finite(height) && width>0 && height>0;
            if(!valid)report.Add("无法读取纸幅，请检查图纸设置");
            if(valid && zones!=null && !zones.Fits(width,height)){
                report.Add("纸幅与禁放区配置不符，请核对模板");
                zones=null;
            }
            for(var view=(IView)sheet.GetNextView();view!=null;view=(IView)view.GetNextView()){
                report.ViewCount++;
                var seen=new HashSet<string>();
                for(IDisplayDimension d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5()){
                    var label=view.Name+" / "+d.GetNameForSelection();
                    if(!seen.Add(label)){
                        report.Add("标注标识重复，当前视图需人工核对　"+label);
                        break;
                    }
                    var ann=(IAnnotation)d.GetAnnotation();
                    anchors.Add(ann);
                    if(ann.IsDangling())
                        report.Add("关联悬空　"+label,ann);
                    var snapshot=DisplayReader.Read(d);
                    foreach(var f in snapshot.Text)report.MinTextMm=Math.Min(report.MinTextMm,f.RawHeight*1000);
                    var mark=new Mark(snapshot);
                    if(mark.Review.Count!=0)report.Add("显示数据不完整　"+label,ann);
                    if(valid && mark.Text.Any(t=>!t.Inside(width,height,0))){
                        report.OutsideSheet++;
                        report.Add("尺寸文字超出纸边　"+label,ann);
                    }
                    else if(valid && zones?.Conflict(mark.Text,gap) is string area){
                        report.ZoneHits++;
                        report.Add("文字进入禁放区或净距不足　"+area+"　"+label,ann);
                    }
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
                        report.Add("文字过近　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                    if(a.Value.Crosses(b.Value,0)||b.Value.Crosses(a.Value,0)){
                        report.LinePairs++;
                        report.Add("文字压线　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                }
            }
            return report;
        }
    }
}
