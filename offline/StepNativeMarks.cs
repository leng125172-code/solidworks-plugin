using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class StepNativeMarks {
        internal static int Apply(IModelDoc2 doc,PlateViews views,IView v,LayeredSections cut,int id,
            LayeredCutLayout layout,double[] origin,double thickness,bool create,SheetZones zones,double gap){
            bool shoulder=StepWitness.IsShoulder(cut,id);
            bool taper=StepWitness.IsTaper(cut,id);
            void Check(bool valid,string reason){
                if(!valid)throw new InvalidDataException($"{(shoulder?"H40":taper?"H39":"H38")} {v.Name} 第 {id+1} 孔 "+reason);
            }
            var axis=new LayeredDepthAxis(cut,(double[])v.ModelToViewTransform.ArrayData,origin,layout.Scale,layout.Horizontal);
            var owner=new ViewEnvelope(v);
            var others=ViewEnvelope.Others(views,v);
            var rims=LayeredHatches.Verify(v,cut,thickness,origin);
            StepWitness[] Read()=>StepWitness.Read(cut,id,thickness,rims.Select(r=>r.Ends).ToArray());
            int warnings=0;
            var expected=Read();
            int shoulders=(expected.Length-1)/2;
            foreach(var key in expected){
                var item=Read().Single(m=>m.Index==key.Index && m.Diameter==key.Diameter && m.Angular==key.Angular);
                var first=rims[item.First];var second=rims[item.Second];
                bool horizontal=item.Diameter?layout.Horizontal:!layout.Horizontal;
                Point Local(IVertex vertex)=>LayeredCutCheck.Local(cut,(double[])vertex.GetPoint(),origin);
                bool Edge(IEdge e,Point[] pair)=>((ICurve)e.GetCurve()).IsLine() &&
                    e.GetStartVertex() is IVertex a && e.GetEndVertex() is IVertex b &&
                    LayeredDepthMarks.SameEdge(Local(a),Local(b),pair);
                // Sloping edges are not parallel. Select the two true vertices
                // at the SAME stock face, never a minimum distance between lines.
                bool At(Point p,double sign)=>item.EndVertex(p,sign,thickness);
                bool Junction(Point p)=>item.DepthVertex.HasValue &&
                    Math.Abs(p.X-item.DepthVertex.Value.X)<1e-6 && Math.Abs(p.Y-item.DepthVertex.Value.Y)<1e-6;
                object Reference(LayeredHatches.Rim rim,double sign){
                    if(item.DepthVertex.HasValue && sign>0){
                        var end=(IVertex)(Junction(rim.Ends[0])?rim.Entity.GetStartVertex():rim.Entity.GetEndVertex());
                        Check(end!=null && Junction(Local(end)),"直段终点失效。");
                        return end;
                    }
                    if(!taper)return rim.Entity;
                    var vertex=(IVertex)(At(rim.Ends[0],sign)?rim.Entity.GetStartVertex():rim.Entity.GetEndVertex());
                    Check(vertex!=null && At(Local(vertex),sign),"锥孔端点失效。");
                    return vertex;
                }
                bool zoomed=false;
                void SelectOnSheet(){
                    // A failed append may leave an arbitrary partial selection.
                    // Start again in this section and recheck BOTH picks after each append.
                    doc.ClearSelection2(true);
                    Check(((IDrawingDoc)doc).ActivateView(v.Name),"[activate] 无法激活剖视图。");
                    doc.ClearSelection2(true);
                    var mgr=(ISelectionMgr)doc.SelectionManager;
                    string XY(Point p)=>FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###}");
                    string Attempt(bool reverse,double fraction){
                        doc.ClearSelection2(true);
                        var pair=reverse?new[]{second,first}:new[]{first,second};
                        var picks=new Point[2];
                        var vertices=new bool[2];
                        for(int k=0;k<2;k++){
                            var ends=pair[k].Ends;
                            var local=item.PickPoint(ends,k==1,taper,thickness,out vertices[k]);
                            if(!vertices[k] && fraction!=.5)local=StepWitness.Interior(ends,fraction);
                            picks[k]=local;
                            var target=axis.Paper(local.X*layout.Scale,local.Y);
                            string type=vertices[k]?"VERTEX":"EDGE";
                            string tag=$"[pick-{type}-{k+1}-{item.Index}]";
                            if(!doc.Extension.SelectByID2("",type,target.X*.001,target.Y*.001,0,k!=0,0,null,0))
                                return tag+"[miss "+XY(local)+"]";
                            string detail="";
                            bool Matches(int index){
                                var selected=mgr.GetSelectedObject6(index,-1);
                                int j=index-1;
                                detail=" want="+XY(picks[j]);
                                if(vertices[j]){
                                    if(!(selected is IVertex pick))return false;
                                    var point=Local(pick);
                                    var delta=point-picks[j];
                                    detail+=" got="+XY(point);
                                    return delta.Dot(delta)<1e-12;
                                }
                                if(!(selected is IEdge edge))return false;
                                if(Edge(edge,pair[j].Ends))return true;
                                if(edge.GetStartVertex() is IVertex a && edge.GetEndVertex() is IVertex b)
                                    detail+=" got="+XY(Local(a))+"/"+XY(Local(b));
                                return false;
                            }
                            string issue;
                            try{
                                issue=StepWitness.SelectionIssue(v.Name,k+1,
                                    ()=>mgr.GetSelectedObjectCount2(-1),
                                    i=>(mgr.GetSelectedObject6(i,-1) as IView)?.Name,
                                    i=>mgr.DeSelect2(i,-1),
                                    i=>(mgr.GetSelectedObjectsDrawingView2(i,-1) as IView)?.Name,
                                    Matches);
                            }catch(InvalidDataException e) when(e.Message.StartsWith("G64 ")){
                                // A projected model edge can lie outside the verified cut.
                                issue="off-cut";
                            }
                            if(issue!=null)return tag+"[verify "+issue+detail+"]";
                        }
                        return null;
                    }
                    string initial=null,last=null;
                    foreach(var attempt in StepWitness.EdgePicks(!shoulder && !taper)){
                        last=Attempt(attempt.Reverse,attempt.Fraction);
                        if(last==null)return;
                        if(initial==null)initial=last;
                    }
                    // At fit-to-page a short shoulder can be within the pick
                    // aperture of both walls. Only change the preview camera,
                    // and require the same verified cut edges at this zoom.
                    doc.ClearSelection2(true);
                    Point Target(LayeredHatches.Rim rim,bool isSecondTarget){
                        var p=item.PickPoint(rim.Ends,isSecondTarget,taper,thickness,out _);
                        return axis.Paper(p.X*layout.Scale,p.Y);
                    }
                    var firstPick=Target(first,false);
                    var secondPick=Target(second,true);
                    doc.ViewZoomTo2((Math.Min(firstPick.X,secondPick.X)-3)*.001,(Math.Min(firstPick.Y,secondPick.Y)-3)*.001,0,
                        (Math.Max(firstPick.X,secondPick.X)+3)*.001,(Math.Max(firstPick.Y,secondPick.Y)+3)*.001,0);
                    zoomed=true;
                    last=Attempt(false,.5);
                    if(last==null)return;
                    last="zoom "+last;
                    Check(false,$"[{(item.Diameter?"dia":"depth")}={item.Value}] "+initial+
                        (initial==last?"":" last="+last)+" 剖面选取或关联校验失败。");
                }
                bool Attached(IDisplayDimension d){
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    if(item.DepthVertex.HasValue){
                        if(refs==null || refs.Length!=2)return false;
                        var vertex=refs.OfType<IVertex>().FirstOrDefault();
                        var datum=refs.OfType<IEdge>().FirstOrDefault();
                        return vertex!=null && datum!=null && Junction(Local(vertex)) && Edge(datum,first.Ends);
                    }
                    if(taper){
                        if(refs==null || refs.Length!=2 || !(refs[0] is IVertex u) || !(refs[1] is IVertex w))return false;
                        var p=Local(u);var q=Local(w);
                        return At(p,-1) && At(q,1) || At(p,1) && At(q,-1);
                    }
                    return refs!=null && refs.Length==2 && refs[0] is IEdge a && refs[1] is IEdge b &&
                        ((Edge(a,first.Ends) && Edge(b,second.Ends)) || (Edge(b,first.Ends) && Edge(a,second.Ends)));
                }
                bool Correct(IDisplayDimension d){
                    if(d.IsHoleCallout() || d.GetOverride() || d.ShowParenthesis ||
                        ((IAnnotation)d.GetAnnotation()).IsDangling() ||
                        (item.Angular?d.Type2!=(int)swDimensionType_e.swAngularDimension:d.Type2!=(int)swDimensionType_e.swLinearDimension &&
                         d.Type2!=(int)(horizontal?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension)))
                        return false;
                    var dim=d.GetDimension2(0);
                    if(dim==null || !Point.Finite(dim.SystemValue))return false;
                    if(item.Angular){
                        double angle=dim.SystemValue*180/Math.PI;
                        return Math.Abs(angle-item.Value)<.0001 &&
                            StepWitness.AngleText(DisplayReader.Read(d).Text.Select(t=>t.Text).ToArray(),angle);
                    }
                    if(Math.Abs(dim.SystemValue*1000-item.Value)>1e-6)return false;
                    var parts=DisplayReader.Read(d).Text.Select(t=>t.Text).ToArray();
                    return item.Diameter?StepWitness.DiameterText(parts,dim.SystemValue,item.Through):
                        parts.Length==1 && NominalText.Matches(parts[0],dim.SystemValue);
                }
                bool throughLabel=item.Diameter && item.Through;
                var midpoint=axis.Paper(item.Center*layout.Scale,0);
                bool ClearLabel(Mark mark)=>!throughLabel || StepWitness.ClearDiameter(mark.Text,horizontal,
                    horizontal?midpoint.X:midpoint.Y,item.Value*layout.Scale,gap);
                var existing=PlateCoordinates.All(v).Where(Attached).ToArray();
                if(existing.Length==1 && Correct(existing[0])){
                    if(throughLabel)Check(ClearLabel(new Mark(existing[0],DisplayReader.Read(existing[0]))),
                        "贯穿孔直径文字与自身尺寸界线冲突，请将文字移至界线外。");
                    continue;
                }
                Check(create && existing.Length==0,"已有剖面深度或直径缺失、重复、被覆盖或引用不符。");
                double scale=layout.Scale;
                bool mixedDepth=cut.MixedAxialBores.Contains(id) && !item.Diameter && !item.Angular;
                var lanes=mixedDepth?LayeredDepthPlacement.Plan(cut,~id,shoulder?(item.Index==0?"land":"pilot"):LayeredDepthPlacement.StepRole(item.Index),scale):null;
                Check(!mixedDepth || lanes.Length>0,"组合板台肩深度标注无可用位置。");
                Point Position(double extra){
                    if(item.Angular){
                        // The included angles open towards the entry face.
                        double distance=18+8*item.Index+extra;
                        return axis.Paper(item.Center*scale,item.Rear?-distance/scale:thickness+distance/scale);
                    }
                    if(item.Diameter){
                        double offset=8+6*(taper || shoulder || item.Through?0:shoulders-1-item.Index)+extra;
                        bool low=taper || shoulder?item.BottomEnd:item.Rear!=item.Through;
                        return axis.Paper(item.Center*scale,low?-offset/scale:thickness+offset/scale);
                    }
                    double rail=mixedDepth?lanes[0]:DrillLayout.Rail(cut,id,item.Index+(shoulder?1:0),scale);
                    return axis.Paper(rail+(!mixedDepth && rail<0?-extra:extra),
                        item.Rear?item.Value/2:thickness-item.Value/2);
                }
                var pos=Position(0);
                var fixedMarks=views.All.SelectMany(view=>PlateCoordinates.All(view))
                    .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
                doc.ClearSelection2(true);
                try{
                    // Resolve both endpoints before changing the selection.
                    // Section edges belong to transient hatch geometry.
                    var firstRef=Reference(first,-1);
                    var secondRef=Reference(second,1);
                    if(!v.SelectEntity(firstRef,false) || !v.SelectEntity(secondRef,true))
                        SelectOnSheet();
                    var mark=(IDisplayDimension)(item.Angular?doc.AddDimension2(pos.X*.001,pos.Y*.001,0):
                        horizontal?doc.AddHorizontalDimension2(pos.X*.001,pos.Y*.001,0):
                        doc.AddVerticalDimension2(pos.X*.001,pos.Y*.001,0));
                    Check(mark!=null && Attached(mark),"新增尺寸未关联指定剖面实体。");
                    doc.ClearSelection2(true);
                    if(item.Diameter){
                        mark.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,"<MOD-DIAM>");
                        if(item.Through)mark.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
                    }
                    doc.ForceRebuild3(false);
                    Check(Attached(mark) && Correct(mark),"剖面尺寸、直径符号或贯穿状态不符，请检查模板精度。");
                    var endsOutside=throughLabel?StepWitness.OuterPositions(pos,horizontal,item.Value*scale):
                        item.Diameter || item.Angular || mixedDepth?null:
                        DrillLayout.EndLabels(cut,id,axis,DrillLayout.Rail(cut,id,item.Index+(shoulder?1:0),scale),thickness,scale,item.Rear);
                    if(!LayeredMarks.Arrange(doc,mark,fixedMarks,others,zones,gap,Position(1)-pos,
                        mixedDepth?lanes.Skip(1).Select(t=>t-lanes[0]).ToArray():new[]{2d,4,-2},owner,inside:ClearLabel,endLabels:endsOutside))warnings++;
                    Check(Attached(mark) && Correct(mark),"移动后尺寸或实体引用已变化。");
                }finally{
                    doc.ClearSelection2(true);
                    if(zoomed)doc.ViewZoomtofit2();
                }
                rims=LayeredHatches.Verify(v,cut,thickness,origin);
            }
            return warnings;
        }
    }
}
