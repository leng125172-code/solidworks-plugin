using System;
using SWOffline.Profiles;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal sealed class SheetReview {
        internal readonly List<string> Findings=new List<string>();
        internal readonly List<IAnnotation[]> Targets=new List<IAnnotation[]>();
        internal void Add(string message,params IAnnotation[] targets){
            Findings.Add(message);
            Targets.Add(targets);
        }
        internal double MinTextMm=double.PositiveInfinity;
        internal int Count;
        internal int ViewCount;
        internal int TextPairs;
        internal int LinePairs;
        internal int OutsideSheet,ZoneHits,ForeignText,ForeignLines;

        internal static string Label(IView view,string id)=>view.Name+" / "+id;

        internal static SheetReview Read(IDrawingDoc drawing,SheetZones zones=null,double gap=0,Dictionary<string,string> expected=null,bool layered=false,Dictionary<string,double> drillRefs=null,int drillDigits=-1,List<DetailIndex> indices=null) {
            var report=new SheetReview();
            bool unsafeFont=DimensionStyle.UnsafePdfDocument((IModelDoc2)drawing);
            if(unsafeFont)report.Add(DimensionStyle.PdfWarning);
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
            if(valid && indices!=null)foreach(var index in indices){
                if(!index.Bounds.Inside(width,height,gap) || zones?.Conflict(new[]{index.Bounds},gap)!=null){
                    report.ZoneHits++;
                    report.Add("J18 局部索引圆越界或侵入图框禁放区　"+index.Label);
                }
            }
            var views=new List<IView>();
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView())views.Add(v);
            var envelopes=new List<ViewEnvelope>();
            if(views.Count>1 || zones?.FourCorners==true){
                foreach(var v in views){
                    try{
                        var envelope=new ViewEnvelope(v);
                        envelopes.Add(envelope);
                        if(zones?.FourCorners==true && zones.Conflict(new[]{envelope.Box},gap) is string zone){
                            report.ZoneHits++;
                            report.Add("视图侵入禁放区或净距不足　"+zone+"　"+v.Name);
                        }
                    }
                    catch(System.IO.InvalidDataException ex){report.Add(ex.Message);}
                    catch(System.Runtime.InteropServices.COMException){report.Add("无法核对视图投影　"+v.Name);}
                }
            }
            foreach(var view in views){
                var owner=envelopes.FirstOrDefault(e=>e.Name==view.Name);
                var otherViews=envelopes.Where(e=>e.Name!=view.Name).ToArray();
                report.ViewCount++;
                var seen=new HashSet<string>();
                var dimensions=PlateCoordinates.All(view);
                var pairs=CompoundNotes.Pairs(view,dimensions);
                var sources=CompoundNotes.Sources(pairs);
                foreach(var d in dimensions){
                    var name=d.GetNameForSelection();
                    var label=Label(view,name);
                    if(!seen.Add(label)){
                        report.Add("标注标识重复，当前视图需人工核对　"+label);
                        break;
                    }
                    if(sources.Contains(name))continue;
                    Inspect(d,label,(IAnnotation)d.GetAnnotation(),DisplayReader.Read(d));
                }
                foreach(var pair in pairs){
                    var label=Label(view,pair.Key);
                    var ann=(IAnnotation)pair.Note.GetAnnotation();
                    if(!seen.Add(label)){
                        report.Add("标注标识重复，当前视图需人工核对　"+label,ann);
                        continue;
                    }
                    if(ann.Visible!=(int)swAnnotationVisibilityState_e.swAnnotationVisible || ann.GetLeaderCount()!=1)
                        report.Add("组合孔注不可见或引线数量异常　"+label,ann);
                    var cut=(IAnnotation)pair.Cut.GetAnnotation();
                    if(cut.IsDangling() || cut.GetLeaderCount()!=0 ||
                       cut.Visible!=(int)swAnnotationVisibilityState_e.swAnnotationVisible)
                        report.Add("组合孔注下行缺失或有独立引线　"+label,cut);
                    else if(!unsafeFont && DimensionStyle.UnsafePdfAnnotation(cut))
                        report.Add(DimensionStyle.PdfWarning+"　"+label,cut);
                    Inspect(pair.Mouth,label,ann,pair.Read());
                }
                void Inspect(IDisplayDimension d,string label,IAnnotation ann,DisplayReader.Snapshot snapshot){
                    anchors.Add(ann);
                    if(!unsafeFont && !ann.IsDangling() && DimensionStyle.UnsafePdfAnnotation(ann))
                        report.Add(DimensionStyle.PdfWarning+"　"+label,ann);
                    if(ann.IsDangling())
                        report.Add("关联悬空　"+label,ann);
                    var type=(swDimensionType_e)d.Type2;
                    if(!ann.IsDangling() && !d.IsHoleCallout() &&
                       (type==swDimensionType_e.swOrdinateDimension || type==swDimensionType_e.swHorOrdinateDimension ||
                        type==swDimensionType_e.swVertOrdinateDimension || type==swDimensionType_e.swLinearDimension ||
                        type==swDimensionType_e.swHorLinearDimension || type==swDimensionType_e.swVertLinearDimension)){
                        var dim=d.GetDimension2(0);
                        var fragments=snapshot.Text.Select(f=>f.Text).ToArray();
                        bool reference=d.ShowParenthesis;
                        bool overridden=d.GetOverride();
                        bool ordinate=type==swDimensionType_e.swOrdinateDimension ||
                            type==swDimensionType_e.swHorOrdinateDimension || type==swDimensionType_e.swVertOrdinateDimension;
                        bool drill=dim!=null && !overridden && drillRefs!=null &&
                            view.Type==(int)swDrawingViewTypes_e.swDrawingSectionView &&
                            drillRefs.TryGetValue(label,out double verified) && Math.Abs(verified-dim.SystemValue)<1e-12 &&
                            (reference?NominalText.DrillReference(fragments,verified,drillDigits,nativeParentheses:!ordinate):
                                StepWitness.DiameterText(fragments,verified,true) || StepWitness.DiameterText(fragments,verified,false));
                        // Radius is a centre-to-centre linear dimension. Only a verified
                        // arc-slot witness may carry its R prefix, never a generic number.
                        bool arcRadius=layered && !reference && !overridden && dim!=null && drillRefs!=null &&
                            type==swDimensionType_e.swLinearDimension && view.Type!=(int)swDrawingViewTypes_e.swDrawingSectionView &&
                            drillRefs.TryGetValue(ArcSlotProjection.RadiusKey(label),out double pitch) && Math.Abs(pitch-dim.SystemValue)<1e-12 &&
                            ArcSlotProjection.RadiusText(fragments,dim.SystemValue);
                        // SOLIDWORKS may draw the native brackets separately.
                        // Require the exact, already audited edge pair and value.
                        bool sectionEdge=layered && reference && !ordinate && !overridden && dim!=null &&
                            view.Type==(int)swDrawingViewTypes_e.swDrawingSectionView && drillRefs!=null &&
                            drillRefs.TryGetValue(NominalText.SectionEdgeKey(label),out double web) &&
                            Math.Abs(web-dim.SystemValue)<1e-12 && NominalText.ExactSectionNumber(fragments,web);
                        if(dim==null || overridden ||
                            (!drill && !arcRadius && !sectionEdge && !NominalText.Matches(fragments,dim.SystemValue,reference) &&
                             !(reference && !ordinate && NominalText.Through(fragments,dim.SystemValue,true))))
                            report.Add("P03 线性或坐标尺寸显示与关联值不符或无法核对，请检查精度、单位和覆盖值　"+label,ann);
                    }
                    foreach(var f in snapshot.Text)report.MinTextMm=Math.Min(report.MinTextMm,f.RawHeight*1000);
                    var mark=new Mark(d,snapshot);
                    if(indices!=null)foreach(var index in indices)
                        if(mark.Text.Any(t=>index.Covers(t,gap)))
                            report.Add("J18 尺寸文字侵入局部索引圆或净距不足　"+index.Label+" ↔ "+label,ann);
                    if(owner!=null && (d.IsHoleCallout() || layered && view.Type==(int)swDrawingViewTypes_e.swDrawingSectionView) &&
                        owner.TextHit(mark,gap))report.Add("孔注或剖面尺寸文字进入自身视图　"+label,ann);
                    if(mark.Review.Count!=0)report.Add("显示数据不完整　"+label,ann);
                    if(valid && mark.Text.Any(t=>!t.Inside(width,height,0))){
                        report.OutsideSheet++;
                        report.Add("尺寸文字超出纸边　"+label,ann);
                    }
                    else if(valid && mark.Lines.Any(l=>!l.Inside(width,height,0))){
                        report.OutsideSheet++;
                        report.Add("尺寸线或引线超出纸边　"+label,ann);
                    }
                    else if(valid && zones!=null && zones.AnnotationConflict(mark.Text,mark.Lines,gap,out bool lineHit) is string area){
                        report.ZoneHits++;
                        report.Add((lineHit?"尺寸线或引线":"文字")+"进入禁放区或净距不足　"+area+"　"+label,ann);
                    }
                    foreach(var other in otherViews){
                        bool text=other.TextHit(mark,gap),line=other.LineHit(mark,gap);
                        if(!text && !line)continue;
                        if(text)report.ForeignText++;
                        if(line)report.ForeignLines++;
                        var kind=text?(line?"文字及线段":"文字"):"线段";
                        report.Add(kind+"接近或进入其他视图投影范围　"+label+" → "+other.Name,ann);
                    }
                    items.Add(new KeyValuePair<string,Mark>(label,mark));
                }
            }
            if(expected!=null){
                // Deleted dimensions have no live annotation to select.
                foreach(var label in expected.Keys.Except(items.Select(item=>item.Key),StringComparer.Ordinal))
                    report.Add("D01 预览标注缺失或已改名，请撤销修改或放弃副本后重做　"+expected[label]+"　"+label);
            }
            double clearance=layered || zones?.FourCorners==true?gap:0;
            report.Count=items.Count;
            for(int i=0;i<items.Count;i++){
                var a=items[i];
                for(int j=0;j<i;j++){
                    var b=items[j];
                    if(a.Value.TextHits(b.Value,Math.Max(.25,clearance))){
                        report.TextPairs++;
                        report.Add("文字过近　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                    if(a.Value.ThroughWidthsOverlap(b.Value,gap)){
                        report.LinePairs++;
                        report.Add("S16 贯穿尺寸线重叠或净距不足　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                    if(a.Value.LeaderHitsLeader(b.Value,gap)){
                        report.LinePairs++;
                        report.Add("孔注引线相交或净距不足　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                    if(a.Value.LeaderHitsDimension(b.Value,gap)){
                        report.LinePairs++;
                        report.Add("孔注引线与线性尺寸线交叉或净距不足　"+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                    if(a.Value.Crosses(b.Value,clearance)||b.Value.Crosses(a.Value,clearance)){
                        report.LinePairs++;
                        report.Add((clearance>0?"文字压线或净距不足　":"文字压线　")+a.Key+" ↔ "+b.Key,anchors[i],anchors[j]);
                    }
                }
            }
            return report;
        }
    }
}
