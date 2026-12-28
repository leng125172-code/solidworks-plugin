using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class DrillNativeMarks {
        static void Need(bool valid,string reason){
            if(!valid)throw new InvalidDataException("H35 "+reason);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;

        internal static int Apply(IModelDoc2 doc,PlateViews views,IView v,LayeredSections cut,
            LayeredCutLayout layout,double[] origin,double thickness,bool create,SheetZones zones,double gap,int digits){
            var axis=new LayeredDepthAxis(cut,(double[])v.ModelToViewTransform.ArrayData,origin,
                layout.Scale,layout.Horizontal);
            var owner=new ViewEnvelope(v);
            var others=ViewEnvelope.Others(views,v);
            if(zones==null){
                double w=0,h=0;
                ((ISheet)((IDrawingDoc)doc).GetCurrentSheet()).GetSize(ref w,ref h);
                zones=new SheetZones(w*1000,h*1000,3,Array.Empty<ReservedArea>());
            }
            int warnings=0;
            Need(cut.Targets.Length>0 && cut.Targets.Distinct().Count()==cut.Targets.Length,
                v.Name+" 轴剖目标缺失或重复。");
            Point Local(IVertex vertex)=>LayeredCutCheck.Local(cut,(double[])vertex.GetPoint(),origin);
            var rims=LayeredHatches.Verify(v,cut,thickness,origin);
            foreach(int id in cut.Targets){
                if(StepWitness.IsShoulder(cut,id)){
                    warnings+=StepNativeMarks.Apply(doc,views,v,cut,id,layout,origin,thickness,create,zones,gap);
                    rims=LayeredHatches.Verify(v,cut,thickness,origin);
                    // Also measure remaining stock from the true drill apex below.
                }
                if(StepWitness.IsStep(cut,id) || StepWitness.IsTaper(cut,id)){
                    warnings+=StepNativeMarks.Apply(doc,views,v,cut,id,layout,origin,thickness,create,zones,gap);
                    rims=LayeredHatches.Verify(v,cut,thickness,origin);
                    continue;
                }
                string where=v.Name+" 第 "+(id+1)+" 孔";
                var witness=new AxialWitness(cut,id,thickness,rims.Select(r=>r.Ends).ToArray());
                double x=witness.Vertex.X,z=witness.Vertex.Y,stock=witness.Stock,remaining=Math.Abs(z-stock);
                bool AtVertex(Point p)=>witness.At(p);
                var opposite=rims[witness.StockRim];
                var ends=opposite.Ends;
                bool Targets(IDisplayDimension d){
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    if(refs==null || refs.Length!=2)return false;
                    var vertex=refs.OfType<IVertex>().FirstOrDefault();
                    var edge=refs.OfType<IEdge>().FirstOrDefault();
                    return vertex!=null && edge!=null && AtVertex(Local(vertex)) &&
                        ((ICurve)edge.GetCurve()).IsLine() && edge.GetStartVertex() is IVertex a &&
                        edge.GetEndVertex() is IVertex b && LayeredDepthMarks.SameEdge(Local(a),Local(b),ends);
                }
                bool Correct(IDisplayDimension d){
                    int type=d.Type2;
                    return (type==(int)swDimensionType_e.swLinearDimension ||
                        type==(int)(axis.HorizontalDimension?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension)) &&
                        !d.IsHoleCallout() && !d.GetOverride() && d.ShowParenthesis &&
                        !((IAnnotation)d.GetAnnotation()).IsDangling() &&
                        Near(d.GetDimension2(0).SystemValue*1000,remaining);
                }
                var existing=PlateCoordinates.All(v).Where(Targets).ToArray();
                if(existing.Length==1 && Correct(existing[0]))continue;
                Need(create && existing.Length==0,where+" 参考深度缺失、重复、被覆盖或引用不符。");
                var tip=rims[witness.VertexRim];
                var apex=(IVertex)(AtVertex(tip.Ends[0])?tip.Entity.GetStartVertex():tip.Entity.GetEndVertex());
                Need(apex!=null && AtVertex(Local(apex)),where+" 剖面顶点失效。");
                // Prefer the nearer section end. Try a second rail and the
                // opposite end without moving any previously placed text.
                double end=cut.Length*layout.Scale;
                var rails=x<=cut.Length/2?new[]{-6d,-12d,end+6,end+12}:new[]{end+6,end+12,-6d,-12d};
                var pos=axis.Paper(rails[0],(stock+z)/2);
                var fixedMarks=views.All.SelectMany(view=>PlateCoordinates.All(view))
                    .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                doc.ClearSelection2(true);
                try{
                    Need(v.SelectEntity(apex,false) && v.SelectEntity(opposite.Entity,true),
                        where+" 不能选择剖面顶点和板面边。");
                    var mark=(IDisplayDimension)(axis.HorizontalDimension?
                        doc.AddHorizontalDimension2(pos.X*.001,pos.Y*.001,0):
                        doc.AddVerticalDimension2(pos.X*.001,pos.Y*.001,0));
                    Need(mark!=null && Targets(mark),where+" 未关联到剖面顶点与板面。");
                    doc.ClearSelection2(true);
                    mark.ShowParenthesis=true;
                    const int keep=(int)swDimensionPrecisionSettings_e.swDoNotChangePrecisionSetting;
                    mark.SetPrecision3(digits,keep,keep,keep);
                    doc.ForceRebuild3(false);
                    Need(Targets(mark) && Correct(mark),where+" 剖面参考深度或参考标识不符。");
                    var offsets=rails.Skip(1).Select(t=>t-rails[0]).ToArray();
                    if(!LayeredMarks.Arrange(doc,mark,fixedMarks,others,zones,gap,axis.Along,offsets,owner))warnings++;
                    Need(Targets(mark) && Correct(mark),where+" 移位后剖面参考深度或引用不符。");
                }finally{doc.ClearSelection2(true);}
                rims=LayeredHatches.Verify(v,cut,thickness,origin);
            }
            Need(PlateCoordinates.All(v).Count==StepWitness.Count(cut),v.Name+" 存在未核实的剖面尺寸。");
            return warnings;
        }
    }
}
