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

        // A tip is a vertex shared by two sloping edges. The other witness
        // must be the stock face under that tip, never an adjacent hole floor.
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
                v.Name+" 钻尖剖切目标缺失或重复。");
            Point Local(IVertex vertex)=>LayeredCutCheck.Local(cut,(double[])vertex.GetPoint(),origin);
            var rims=LayeredHatches.Verify(v,cut,thickness,origin);
            foreach(int id in cut.Targets){
                string where=v.Name+" 第 "+(id+1)+" 孔";
                var triangles=cut.Voids.Where(b=>b.Site==~id &&
                    (Near(b.Left,b.Right)!=Near(b.TopLeft,b.TopRight))).ToArray();
                Need(triangles.Length==1,where+" 没有唯一钻尖截面。");
                var band=triangles[0];
                bool front=Near(band.Left,band.Right);
                double x=front?band.Left:band.TopLeft,z=front?band.Low:band.High;
                double stock=front?0:thickness,remaining=Math.Abs(z-stock);
                Need(z>1e-5 && z<thickness-1e-5,where+" 钻尖余厚无法确定。");
                bool Apex(Point p)=>Near(p.X,x) && Near(p.Y,z);
                var tips=rims.Where(r=>r.Ends.Any(Apex)).ToArray();
                Need(tips.Length==2 && tips.All(r=>r.Ends.Count(Apex)==1) &&
                    tips.Any(r=>r.Ends.Any(p=>p.X<x-1e-5)) &&
                    tips.Any(r=>r.Ends.Any(p=>p.X>x+1e-5)),where+" 钻尖顶点与斜边不符。");
                var opposite=rims.Where(r=>r.Ends.All(p=>Near(p.Y,stock)) &&
                    r.Ends.Min(p=>p.X)<x-1e-5 && r.Ends.Max(p=>p.X)>x+1e-5).ToArray();
                Need(opposite.Length==1,where+" 不能唯一找到尖端对面的板面边。");
                var ends=opposite[0].Ends;
                bool Targets(IDisplayDimension d){
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    if(refs==null || refs.Length!=2)return false;
                    var vertex=refs.OfType<IVertex>().FirstOrDefault();
                    var edge=refs.OfType<IEdge>().FirstOrDefault();
                    return vertex!=null && edge!=null && Apex(Local(vertex)) &&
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
                Need(create && existing.Length==0,where+" 余厚缺失、重复、被覆盖或引用不符。");
                var tip=tips[0];
                var apex=(IVertex)(Apex(tip.Ends[0])?tip.Entity.GetStartVertex():tip.Entity.GetEndVertex());
                Need(apex!=null && Apex(Local(apex)),where+" 钻尖顶点失效。");
                // Prefer the nearer section end. Try a second rail and the
                // opposite end without moving any previously placed text.
                double end=cut.Length*layout.Scale;
                var rails=x<=cut.Length/2?new[]{-6d,-12d,end+6,end+12}:new[]{end+6,end+12,-6d,-12d};
                var pos=axis.Paper(rails[0],(stock+z)/2);
                var fixedMarks=views.All.SelectMany(view=>PlateCoordinates.All(view))
                    .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                doc.ClearSelection2(true);
                try{
                    Need(v.SelectEntity(apex,false) && v.SelectEntity(opposite[0].Entity,true),
                        where+" 不能选择钻尖和板面边。");
                    var mark=(IDisplayDimension)(axis.HorizontalDimension?
                        doc.AddHorizontalDimension2(pos.X*.001,pos.Y*.001,0):
                        doc.AddVerticalDimension2(pos.X*.001,pos.Y*.001,0));
                    Need(mark!=null && Targets(mark),where+" 未关联到钻尖与板面。");
                    doc.ClearSelection2(true);
                    mark.ShowParenthesis=true;
                    const int keep=(int)swDimensionPrecisionSettings_e.swDoNotChangePrecisionSetting;
                    mark.SetPrecision3(digits,keep,keep,keep);
                    doc.ForceRebuild3(false);
                    Need(Targets(mark) && Correct(mark),where+" 钻尖余厚或参考标识不符。");
                    var offsets=rails.Skip(1).Select(t=>t-rails[0]).ToArray();
                    if(!LayeredMarks.Arrange(doc,mark,fixedMarks,others,zones,gap,axis.Along,offsets,owner))warnings++;
                    Need(Targets(mark) && Correct(mark),where+" 移位后钻尖余厚或引用不符。");
                }finally{doc.ClearSelection2(true);}
                rims=LayeredHatches.Verify(v,cut,thickness,origin);
            }
            Need(PlateCoordinates.All(v).Count==cut.Targets.Length,v.Name+" 存在未核实的剖面尺寸。");
            return warnings;
        }
    }
}
