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
            LayeredCutLayout layout,double[] origin,double thickness,bool create,SheetZones zones,double gap,int digits,bool mixed=false){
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
            foreach(int id in mixed?cut.MixedAxialBores:cut.Targets){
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
                bool ClearText(Mark item)=>item.Review.Count==0 && item.Text.Count>0 &&
                    item.Text.All(t=>axis.ClearsDepthLevels(t,stock,z,Math.Max(.75,gap)));
                if(existing.Length==1 && Correct(existing[0])){
                    // Never move a pre-existing annotation on the user's drawing.
                    Need(ClearText(new Mark(existing[0],DisplayReader.Read(existing[0]))),
                        where+"[text] 参考尺寸文字与自身尺寸界线重叠，请将文字移到板面外。");
                    continue;
                }
                Need(create && existing.Length==0,where+"[existing] 参考深度缺失、重复、被覆盖或引用不符。");
                var tip=rims[witness.VertexRim];
                var apex=(IVertex)(AtVertex(tip.Ends[0])?tip.Entity.GetStartVertex():tip.Entity.GetEndVertex());
                Need(apex!=null && AtVertex(Local(apex)),where+"[apex] 剖面顶点失效。");
                var lanes=mixed?LayeredDepthPlacement.Plan(cut,~id,witness.Sink?"sink":"web",layout.Scale):null;
                Need(!mixed || lanes.Length>0,where+"[lane] 轴剖参考尺寸无可用位置。");
                double lane=mixed?lanes[0]:DrillLayout.Rail(cut,id,0,layout.Scale);
                var pos=axis.Paper(lane,(stock+z)/2);
                var fixedMarks=views.All.SelectMany(view=>PlateCoordinates.All(view))
                    .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                doc.ClearSelection2(true);
                try{
                    if(!v.SelectEntity(apex,false)){
                        doc.ClearSelection2(true);
                        // Section-generated vertices may only be selectable on the sheet.
                        var target=axis.Paper(x*layout.Scale,z);
                        Need(((IDrawingDoc)doc).ActivateView(v.Name),where+"[activate] 无法激活剖视图。");
                        doc.ClearSelection2(true);
                        Need(doc.Extension.SelectByID2("","VERTEX",target.X*.001,target.Y*.001,0,false,0,null,0),
                            where+"[select-paper] 不能选择剖面顶点。");
                        var manager=(ISelectionMgr)doc.SelectionManager;
                        int count=manager.GetSelectedObjectCount2(-1);
                        if(count==2){
                            // A sheet pick can also select the owning drawing view.
                            Need(manager.GetSelectedObject6(1,-1) is IView ownerView && ownerView.Name==v.Name &&
                                manager.GetSelectedObject6(2,-1) is IVertex vertex && AtVertex(Local(vertex)),
                                where+"[pair] 剖视图与顶点不匹配。");
                            manager.DeSelect2(1,-1);
                            count=manager.GetSelectedObjectCount2(-1);
                        }
                        Need(count==1,where+"[count="+count+"] 顶点数量不符。");
                        var selected=manager.GetSelectedObject6(1,-1) as IVertex;
                        Need(selected!=null,where+"[vertex] 顶点类型不符。");
                        var point=Local(selected);
                        Need(AtVertex(point),where+"[point] 顶点位置不符。");
                        var selectedView=manager.GetSelectedObjectsDrawingView2(1,-1) as IView;
                        Need(selectedView!=null && selectedView.Name==v.Name,where+"[view] 剖视图不符。");
                    }
                    if(!v.SelectEntity(opposite.Entity,true)){
                        var mid=axis.Paper((ends[0].X+ends[1].X)*.5*layout.Scale,stock);
                        Need(doc.Extension.SelectByID2("","EDGE",mid.X*.001,mid.Y*.001,0,true,0,null,0),
                            where+"[select-stock] 不能选择板面边。");
                        var mgr=(ISelectionMgr)doc.SelectionManager;
                        int n=mgr.GetSelectedObjectCount2(-1);
                        if(n==3){
                            for(int i=1;i<=n;i++){
                                if(mgr.GetSelectedObject6(i,-1) is IView parent && parent.Name==v.Name){
                                    mgr.DeSelect2(i,-1);
                                    break;
                                }
                            }
                            n=mgr.GetSelectedObjectCount2(-1);
                        }
                        Need(n==2 && mgr.GetSelectedObject6(1,-1) is IVertex pick && AtVertex(Local(pick)) &&
                            mgr.GetSelectedObject6(2,-1) is IEdge rim && ((ICurve)rim.GetCurve()).IsLine() &&
                            rim.GetStartVertex() is IVertex start && rim.GetEndVertex() is IVertex end &&
                            LayeredDepthMarks.SameEdge(Local(start),Local(end),ends),
                            where+"[stock="+n+"] 板面边或顶点不符。");
                    }
                    var mark=(IDisplayDimension)(axis.HorizontalDimension?
                        doc.AddHorizontalDimension2(pos.X*.001,pos.Y*.001,0):
                        doc.AddVerticalDimension2(pos.X*.001,pos.Y*.001,0));
                    Need(mark!=null,where+"[create] 未能生成剖面尺寸。");
                    Need(Targets(mark),where+"[attachment] 未关联到剖面顶点与板面。");
                    doc.ClearSelection2(true);
                    mark.ShowParenthesis=true;
                    const int keep=(int)swDimensionPrecisionSettings_e.swDoNotChangePrecisionSetting;
                    mark.SetPrecision3(digits,keep,keep,keep);
                    doc.ForceRebuild3(false);
                    Need(Targets(mark),where+"[rebuild-refs] 重建后剖面引用不符。");
                    Need(Correct(mark),where+"[rebuild-value] 剖面参考深度或参考标识不符。");
                    var offsets=mixed?lanes.Skip(1).Select(t=>t-lane).ToArray():new[]{2d,-2d,4d}.Select(t=>t*Math.Sign(lane)).ToArray();
                    var endsOutside=axis.WebLabels(lane,stock,stock==0);
                    if(!LayeredMarks.Arrange(doc,mark,fixedMarks,others,zones,gap,axis.Along,offsets,owner,
                        inside:ClearText,endLabels:endsOutside))warnings++;
                    Need(ClearText(new Mark(mark,DisplayReader.Read(mark))),
                        where+"[text] 无法避开参考尺寸自身的尺寸界线。");
                    Need(Targets(mark) && Correct(mark),where+"[move] 移位后剖面参考深度或引用不符。");
                }finally{doc.ClearSelection2(true);}
                rims=LayeredHatches.Verify(v,cut,thickness,origin);
            }
            if(!mixed)Need(PlateCoordinates.All(v).Count==StepWitness.Count(cut),v.Name+" 存在未核实的剖面尺寸。");
            return warnings;
        }
    }
}
