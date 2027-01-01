using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // A single through slot in the front view. All references must survive a
    // fresh read; no construction points, copied geometry or numeric overrides.
    internal static class ArcSlotMarks {
        enum Role {Radius,Width,Angle}
        static void Need(bool ok,string detail){
            if(!ok)throw new InvalidDataException("S25 圆弧槽"+detail);
        }
        static bool Linear(IDisplayDimension d)=>d.Type2==(int)swDimensionType_e.swLinearDimension;
        static bool RadiusValue(IDisplayDimension d,double radius){
            var dim=d.GetDimension2(0);
            return Linear(d) && dim!=null && !d.GetOverride() && !d.ShowParenthesis && !d.IsHoleCallout() &&
                Math.Abs(dim.SystemValue*1000-radius)<1e-5 &&
                dim.GetArcEndCondition(1)==(int)swArcEndCondition_e.swArcEndConditionCenter &&
                dim.GetArcEndCondition(2)==(int)swArcEndCondition_e.swArcEndConditionCenter &&
                ArcSlotProjection.RadiusText(DisplayReader.Read(d).Text.Select(t=>t.Text).ToArray(),dim.SystemValue);
        }
        // Called only after Apply(false) proves the two exact model references.
        internal static Dictionary<string,double> RadiusReferences(PlateViews views,ArcSlotProfile slot){
            var hits=PlateCoordinates.All(views.Main).Where(d=>RadiusValue(d,slot.Radius)).ToArray();
            Need(hits.Length==1,"分布半径标识缺失或重复。");
            return new Dictionary<string,double>(StringComparer.Ordinal){
                {ArcSlotProjection.RadiusKey(SheetReview.Label(views.Main,hits[0].GetNameForSelection())),hits[0].GetDimension2(0).SystemValue}
            };
        }
        internal static int Apply(ISldWorks app,IModelDoc2 doc,PlateViews views,ArcSlotProfile slot,
                                  double[] origin,double thickness,bool create,SheetZones zones,double gap){
            Need(slot.CanMarkSector,
                "当前只允许小于 180° 的单个贯穿槽，请核对加工面和圆心角。");
            var view=views.Main;
            var frame=new ViewEnvelope(view);
            var m=(double[])view.ModelToViewTransform.ArrayData;
            Point Paper(Point p)=>new Point(m[9]*1000+(origin[0]*1000+p.X)*m[0]*m[12],
                m[10]*1000+(origin[1]*1000+p.Y)*m[4]*m[12]);
            Point Dir(Point p)=>new Point(p.X*m[0],p.Y*m[4]);
            LayeredRims Rims()=>new LayeredRims(view,origin,thickness);
            var arcs=Rims().ArcSlot(app,slot);
            var pivot=Paper(slot.Center);
            bool Same(object a,object b)=>a!=null && b!=null && app.IsSame(a,b)==1;
            bool On(object item,IEdge[] group)=>item is IEdge && group.Any(e=>Same(e,item));
            ICenterMark Center(bool afterInsert=false){
                bool sawMark=false;
                var viewCenter=view.Position as double[];
                bool wrongTrackPosition=false;
                ICenterMark match=null;
                for(var it=(ICenterMark)view.GetFirstCenterMark();it!=null;it=(ICenterMark)it.GetNext()){
                    sawMark=true;
                    var grouped=it.IsGrouped;
                    var count=it.GroupCount;
                    var at=SlotCenterLocation.Find(grouped,count,i=>it.GetPosition(i) as double[],viewCenter,m[12],pivot,1e-5);
                    Need(at!=SlotCenterLocation.Match.Unreadable,"圆心标记位置不可读。");
                    var ann=(IAnnotation)it.GetAnnotation();
                    if(at==SlotCenterLocation.Match.Other){
                        // A mark already attached to this rail must not authorize
                        // a duplicate, even if its coordinates are unexpected.
                        var attached=ann?.GetAttachedEntities3() as object[];
                        if(attached!=null && attached.Any(e=>On(e,arcs.Inner) || On(e,arcs.Outer))){
                            wrongTrackPosition=true;
                        }
                        continue;
                    }
                    Need(at==SlotCenterLocation.Match.Single && ann!=null,"圆心标记成组或缺少注解。");
                    var refs=ann.GetAttachedEntities3() as object[];
                    Need(match==null && !it.HasDetachCenterMark() && !ann.IsDangling() &&
                        refs!=null && refs.Length>0 && refs.All(e=>On(e,arcs.Inner) || On(e,arcs.Outer)),
                        "圆心标记重复、脱离轨道或关联错误。");
                    Need(SlotCenterDisplay.Matches(ann,pivot,1e-5),"圆心十字线与轨道中心不符。");
                    match=it;
                }
                Need(!wrongTrackPosition,"轨道标记位置与图纸圆心不符。");
                if(afterInsert){
                    Need(sawMark,"重建后主视图没有圆心标记。");
                    Need(match!=null,"重建后主视图仅有其他位置的标记。");
                }
                return match;
            }
            Center();
            // In 29.5.1 a mark on the ordinate rail redirects the native
            // reference to an external sketch segment, even when inserted
            // after the ordinate. Keep the outer rail for the cross only.
            void Coordinates(bool write){
                for(int axis=0;axis<2;axis++){
                    var rims=Rims();
                    arcs=rims.ArcSlot(app,slot);
                    var targets=arcs.Inner.AsEnumerable();
                    if(axis==arcs.Plan.PhaseAxis)targets=targets.Concat(arcs.Start);
                    double x=axis==0?(frame.Left+frame.Right)/2:frame.Right+11;
                    double y=axis==0?frame.Bottom-11:(frame.Bottom+frame.Top)/2;
                    var result=PlateCoordinates.Fill(app,doc,view,axis,rims.Datum(axis),targets,x*.001,y*.001,
                        axis==0?frame.Right+8:frame.Top+8,gap,checkOnly:!write,explainExisting:true,
                        extendExisting:write,strictEdges:true);
                    Need(result=="present" || (write && result=="created"),(axis==0?" X":" Y")+" 圆心或起始端坐标关联不符。");
                }
            }
            Coordinates(create);
            arcs=Rims().ArcSlot(app,slot);
            var center=Center();
            if(center==null && create){
                doc.ClearSelection2(true);
                try{
                    Need(view.SelectEntity(arcs.Outer[0],false),"外轨道选择失败。");
                    // A normal arc centre, not the midway point of a slot.
                    Need(((IDrawingDoc)doc).InsertCenterMark3((int)swCenterMarkStyle_e.swCenterMark_Single,false,false)!=null,
                        "轨道圆心标记创建失败。");
                }finally{doc.ClearSelection2(true);}
                doc.ForceRebuild3(false);
                arcs=Rims().ArcSlot(app,slot);
                center=Center(afterInsert:true);
                Coordinates(false);
            }
            Need(center!=null,"缺少关联轨道圆心标记。");

            bool Attached(Role role,object[] refs){
                bool Has(IVertex vertex)=>refs.OfType<IVertex>().Any(v=>Same(v,vertex));
                if(role==Role.Radius)return refs.Length==2 && refs.Any(e=>On(e,arcs.Inner)) && refs.Any(e=>On(e,arcs.Start));
                if(role==Role.Width)return refs.Length==2 && ((Has(arcs.InnerEnd) && Has(arcs.OuterEnd)) ||
                    (refs.Any(e=>On(e,arcs.Inner)) && refs.Any(e=>On(e,arcs.Outer))));
                // GetAttachedEntities3 in 29.5.1 exposes only the pivot rail
                // and first vertex. Valid also requires both live endpoints
                // and the pivot in the ordered native ReferencePoints.
                if(refs.Length==2)return Has(arcs.OuterStart) && refs.Any(e=>On(e,arcs.Inner));
                var annotation=center.GetAnnotation();
                return refs.Length==3 && Has(arcs.OuterStart) && Has(arcs.OuterEnd) &&
                    refs.Any(e=>ReferenceEquals(e,center) || ReferenceEquals(e,annotation) ||
                        (e is ICenterMark mark && ReferenceEquals(mark.GetAnnotation(),annotation)));
            }
            // The complete annulus also contains both semicircular ends.
            double inner=(slot.Radius-slot.Width/2)*m[12],outer=(slot.Radius+slot.Width/2)*m[12];
            bool ClearWidth(Mark mark)=>mark.Review.Count==0 && mark.Text.Count>0 &&
                mark.Text.All(box=>box.ClearAnnulus(pivot,inner,outer,gap));
            bool Valid(Role role,IDisplayDimension d,string rebuilding=null){
                bool Invalid(string why){
                    if(rebuilding!=null)Need(false,rebuilding+"重建后"+why+"。");
                    return false;
                }
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=ann.GetAttachedEntities3() as object[];
                if(ann.IsDangling() || refs==null || !Attached(role,refs))return Invalid("模型引用不符");
                if(d.GetOverride() || d.IsHoleCallout() ||
                    d.ShowParenthesis || ann.Visible!=(int)swAnnotationVisibilityState_e.swAnnotationVisible)return Invalid("标注样式或可见性不符");
                var dim=d.GetDimension2(0);
                var shot=DisplayReader.Read(d);
                if(dim==null || shot.Issues.Count!=0)return Invalid("显示数据不完整");
                var parts=shot.Text.Select(t=>t.Text).ToArray();
                if(role==Role.Radius)return RadiusValue(d,slot.Radius);
                if(role==Role.Width){
                    if(!Linear(d))return Invalid("尺寸类型不符");
                    if(!(Math.Abs(dim.SystemValue*1000-slot.Width)<1e-5))return Invalid("实测值不符");
                    if(!d.ShowDimensionValue || !NominalText.Through(parts,dim.SystemValue,false))
                        return Invalid("数值或贯穿文字不符");
                    if(rebuilding==null && !ClearWidth(new Mark(d,shot)))return false;
                    if(refs.All(e=>e is IVertex))return true; // preserve verified existing linear spans
                    var witnesses=dim.ReferencePoints as object[];
                    return (dim.GetArcEndCondition(1)==(int)swArcEndCondition_e.swArcEndConditionMin &&
                        dim.GetArcEndCondition(2)==(int)swArcEndCondition_e.swArcEndConditionMin &&
                        ArcSlotProjection.WidthPoints(slot,origin,witnesses?.Select(p=>(p as IMathPoint)?.ArrayData as double[]).ToArray()))
                        || Invalid("内外轨道量取位置不符");
                }
                if(d.Type2!=(int)swDimensionType_e.swAngularDimension ||
                    !(Math.Abs(dim.SystemValue*180/Math.PI-slot.Degrees)<1e-5) ||
                    !StepWitness.AngleText(parts,slot.Degrees))return Invalid("角度值或文字不符");
                if(refs.Length==3)return true; // all three attached objects verified above
                var points=dim.ReferencePoints as object[];
                return ArcSlotProjection.AnglePoints(points?.Select(p=>(p as IMathPoint)?.ArrayData as double[]).ToArray(),
                    arcs.OuterStart.GetPoint() as double[],arcs.OuterEnd.GetPoint() as double[],
                    ((ICurve)arcs.Inner[0].GetCurve()).CircleParams as double[]) || Invalid("起点终点或圆心不符");
            }
            // Do not silently add dimensions next to a competing annotation
            // on the same slot. Ordinates have already been checked as a set.
            arcs=Rims().ArcSlot(app,slot);
            center=Center();
            Need(center!=null,"标注定位后圆心标记失效。");
            var corners=new[]{arcs.InnerStart,arcs.InnerEnd,arcs.OuterStart,arcs.OuterEnd};
            foreach(var d in PlateCoordinates.All(view)){
                var type=(swDimensionType_e)d.Type2;
                if(type==swDimensionType_e.swOrdinateDimension || type==swDimensionType_e.swHorOrdinateDimension ||
                    type==swDimensionType_e.swVertOrdinateDimension)continue;
                var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                if(refs==null || !refs.Any(e=>On(e,arcs.Inner) || On(e,arcs.Outer) || On(e,arcs.Start) ||
                    On(e,arcs.End) || e is IVertex && corners.Any(c=>Same(c,e))))continue;
                Need(Attached(Role.Radius,refs) || Attached(Role.Width,refs) || Attached(Role.Angle,refs),
                    "已有尺寸引用了不同轨道或端部，请先复核。");
            }
            int warnings=0;
            void Measure(Role role,string name,Point anchor,Point slide){
                arcs=Rims().ArcSlot(app,slot);
                center=Center();
                Need(center!=null,"圆心标记已失效。");
                var existing=PlateCoordinates.All(view).Where(d=>{
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    return refs!=null && Attached(role,refs);
                }).ToArray();
                if(existing.Length==1 && Valid(role,existing[0]))return;
                Need(create && existing.Length==0,name+"缺失、重复、覆盖或数值不符。");
                var fixedMarks=views.All.SelectMany(v=>PlateCoordinates.All(v)).Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                IDisplayDimension added;
                doc.ClearSelection2(true);
                try{
                    bool selected=role==Role.Radius?view.SelectEntity(arcs.Inner[0],false) && view.SelectEntity(arcs.Start[0],true):
                        role==Role.Width?view.SelectEntity(arcs.Inner[0],false) && view.SelectEntity(arcs.Outer[0],true):
                        view.SelectEntity(arcs.Inner[0],false) && view.SelectEntity(arcs.OuterStart,true) && view.SelectEntity(arcs.OuterEnd,true);
                    Need(selected && ((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)==(role==Role.Angle?3:2),
                        name+"选择未命中全部关联对象。");
                    if(role==Role.Angle){
                        var mgr=(ISelectionMgr)doc.SelectionManager;
                        Need(Same(mgr.GetSelectedObject6(1,-1),arcs.Inner[0]) &&
                             Same(mgr.GetSelectedObject6(2,-1),arcs.OuterStart) &&
                             Same(mgr.GetSelectedObject6(3,-1),arcs.OuterEnd),"圆心角选择的轨道或切点不符。");
                        int error=0;
                        added=(IDisplayDimension)doc.Extension.AddSpecificDimension(anchor.X*.001,anchor.Y*.001,0,
                            (int)swDimensionType_e.swAngularDimension,ref error);
                        Need(error==0,"圆心角创建返回错误。");
                    }else added=(IDisplayDimension)doc.AddDimension2(anchor.X*.001,anchor.Y*.001,0);
                    Need(added!=null,name+"无法创建原生尺寸。");
                    if(role==Role.Radius)added.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,"R");
                    if(role==Role.Width){
                        // Measuring the cap endpoints makes SW insert a diameter
                        // symbol even after clearing its prefix. Measure rail gap.
                        added.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
                    }
                }finally{doc.ClearSelection2(true);}
                doc.ForceRebuild3(false);
                arcs=Rims().ArcSlot(app,slot);
                center=Center();
                Need(center!=null && Valid(role,added,name),name+"重建后未能确认实际引用、数值和显示。");
                if(!LayeredMarks.Arrange(doc,added,fixedMarks,ViewEnvelope.Others(views,view),zones,gap,slide,
                    inside:mark=>role!=Role.Width || ClearWidth(mark)))warnings++;
                if(role==Role.Width)Need(ClearWidth(new Mark(added,DisplayReader.Read(added))),"槽宽文字与槽轮廓间距不足。");
                Need(Valid(role,added),name+"排版后关联丢失。");
            }
            var u=Dir((slot.Start-slot.Center)*(1/slot.Radius));
            var ray=Dir(arcs.Plan.Bisector);
            var offset=new Point(u.Y,-u.X);
            Measure(Role.Radius,"分布半径",(pivot+Paper(slot.Start))*.5+offset*(slot.Width*m[12]/2+7),offset);
            Measure(Role.Width,"槽宽",pivot+ray*Math.Max(inner*.5,inner-15),ray*(-1));
            Measure(Role.Angle,"圆心角",pivot+ray*((slot.Radius+slot.Width/2)*m[12]+7),ray);
            return warnings;
        }
    }
}
