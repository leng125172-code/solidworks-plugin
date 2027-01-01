using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class LayeredNativeDepths {
        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("G67 "+message);
        }

        // Section edges can be regenerated when a dimension is inserted or
        // moved. Retain only the intended local endpoints across a rebuild.
        internal static int Apply(IModelDoc2 doc,PlateViews views,IView v,LayeredPlate plate,
            LayeredSections cut,LayeredCutLayout layout,double[] origin,bool create,SheetZones zones,double gap,int digits){
            var axis=new LayeredDepthAxis(cut,(double[])v.ModelToViewTransform.ArrayData,origin,
                layout.Scale,layout.Horizontal);
            var horizontal=axis.HorizontalDimension;
            var owner=new ViewEnvelope(v);
            var others=ViewEnvelope.Others(views,v);
            int warnings=0;
            var rims=LayeredHatches.Verify(v,cut,plate.Thickness,origin);
            LayeredDepthMarks[] Read()=>LayeredDepthMarks.Read(plate,cut,rims.Select(r=>r.Ends).ToArray());
            var expected=Read();
            foreach(var key in expected){
                var item=Read().Single(m=>m.Site==key.Site && m.Role==key.Role);
                var first=rims[item.First];var second=rims[item.Second];
                var a=first.Ends;var b=second.Ends;
                bool Match(IEdge edge,Point[] target){
                    if(!(edge.GetCurve() is ICurve curve) || !curve.IsLine() ||
                        !(edge.GetStartVertex() is IVertex start) || !(edge.GetEndVertex() is IVertex end))return false;
                    Point Vertex(object vertex)=>LayeredCutCheck.Local(cut,(double[])((IVertex)vertex).GetPoint(),origin);
                    return LayeredDepthMarks.SameEdge(Vertex(start),Vertex(end),target);
                }
                bool Targets(IDisplayDimension d){
                    var annotation=(IAnnotation)d.GetAnnotation();
                    var refs=annotation.GetAttachedEntities3() as object[];
                    if(refs==null || refs.Length!=2 || !(refs[0] is IEdge x) || !(refs[1] is IEdge y))return false;
                    return (Match(x,a) && Match(y,b)) || (Match(x,b) && Match(y,a));
                }
                bool Correct(IDisplayDimension d){
                    int type=d.Type2;
                    return (type==(int)swDimensionType_e.swLinearDimension ||
                        type==(int)(horizontal?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension)) &&
                        !d.IsHoleCallout() && !d.GetOverride() && !((IAnnotation)d.GetAnnotation()).IsDangling() &&
                        d.ShowParenthesis==item.Reference &&
                        Math.Abs(d.GetDimension2(0).SystemValue*1000-item.Value)<1e-5;
                }
                var existing=PlateCoordinates.All(v).Where(Targets).ToArray();
                string where=v.Name+(item.Site<0?" 孔 H"+(-item.Site):" 第 "+(item.Site+1)+" 项");
                if(existing.Length==1 && Correct(existing[0]))continue;
                Need(create && existing.Length==0,where+" 深度或余厚缺失、重复、数值或引用不符。");
                var candidates=LayeredDepthPlacement.Plan(cut,item.Site,item.Role,layout.Scale);
                Need(candidates.Length>0,where+" 深度尺寸无可用位置，请调整剖面比例。");
                var point=axis.Paper(candidates[0],item.Z);
                var fixedMarks=views.All.SelectMany(view=>PlateCoordinates.All(view))
                    .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                doc.ClearSelection2(true);
                try{
                    var pair=new[]{a,b};
                    Need(SectionWitnessSelection.Select(doc,v,new object[]{first.Entity,second.Entity},
                        i=>axis.EdgeMidpoint(pair[i]),(i,other)=>other is IEdge edge && Match(edge,pair[i])),
                        where+" 无法确认同一剖视图中两条指定的剖面边。");
                    var mark=(IDisplayDimension)(horizontal?
                        doc.AddHorizontalDimension2(point.X*.001,point.Y*.001,0):
                        doc.AddVerticalDimension2(point.X*.001,point.Y*.001,0));
                    Need(mark!=null && Targets(mark),where+" 新增尺寸未关联指定剖面边。");
                    doc.ClearSelection2(true);
                    mark.ShowParenthesis=item.Reference;
                    doc.ForceRebuild3(false);
                    Need(Targets(mark) && Correct(mark),where+" 生成后的尺寸或参考标识不符。");
                    var offsets=candidates.Skip(1).Select(t=>t-candidates[0]).ToArray();
                    var ends=item.Role=="web"?axis.EdgeWebLabels(candidates[0],a[0].Y,b[0].Y,plate.Thickness):null;
                    if(!LayeredMarks.Arrange(doc,mark,fixedMarks,others,zones,gap,axis.Along,offsets,owner,
                        endLabels:ends))warnings++;
                    Need(Targets(mark) && Correct(mark),where+" 移位后尺寸或关联不符。");
                }finally{doc.ClearSelection2(true);}
                rims=LayeredHatches.Verify(v,cut,plate.Thickness,origin);
            }
            if(cut.MixedAxialBores.Length>0)
                warnings+=DrillNativeMarks.Apply(doc,views,v,cut,layout,origin,plate.Thickness,create,zones,gap,digits,true);
            Need(PlateCoordinates.All(v).Count==expected.Length+cut.MixedAxialBores.Sum(id=>plate.Bores[id].Size.SectionMarks),v.Name+" 有未核实的额外尺寸。");
            return warnings;
        }
    }
}
