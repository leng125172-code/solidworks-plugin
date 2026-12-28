using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Caller supplies the engineer-confirmed datum and location edges in an
    // unrotated front or rear view. Work on a disposable copy only.
    internal static class PlateCoordinates {
        public static List<IDisplayDimension> All(IView view){
            var items=new List<IDisplayDimension>();
            for(IDisplayDimension d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5())items.Add(d);
            return items;
        }
        public static List<IDisplayDimension> Axis(IView view,int axis){
            var result=new List<IDisplayDimension>();
            foreach(var d in All(view)){
                if(d.Type2!=1 && d.Type2!=7 && d.Type2!=8)continue;
                var shot=DisplayReader.Read(d);
                if(shot.Text.Count!=1 || shot.Issues.Count!=0 || ((IAnnotation)d.GetAnnotation()).IsDangling())
                    throw new InvalidOperationException("Review unsupported ordinate");
                double a=shot.Text[0].RawAngle;
                if(Math.Abs(Math.Sin(a)*Math.Cos(a))>1e-5)
                    throw new InvalidOperationException("Review oblique ordinate");
                if((Math.Abs(Math.Cos(a))<.5?0:1)==axis)result.Add(d);
            }
            return result.OrderBy(d=>d.GetDimension2(0).SystemValue).ToList();
        }
        public static bool MatchesAxis(ISldWorks app,IView view,int axis,IEdge datum,IEnumerable<IEdge> holes,IEdge[] datumEdges,IEdge[] farEdges)=>
            Fill(app,null,view,axis,datum,holes,0,0,0,checkOnly:true,datumEdges:datumEdges,farEdges:farEdges)=="present";
        public static string Fill(ISldWorks app,IModelDoc2 doc,IView view,int axis,IEdge datum,
            IEnumerable<IEdge> holes,double x,double y,double limit,double gap=.75,bool checkOnly=false,IEdge[] datumEdges=null,IEdge[] farEdges=null,bool explainExisting=false,bool reversed=false,bool strictEdges=false,LayeredSlotCenter[] centers=null,bool extendExisting=false){
            var origin=((double[])((IVertex)datum.GetStartVertex()).GetPoint())[axis];
            var ordered=holes.Select(e=>{
                var curve=(ICurve)e.GetCurve();
                double at=curve.IsLine()?((double[])((IVertex)e.GetStartVertex()).GetPoint())[axis]:((double[])curve.CircleParams)[axis];
                return new {Edge=e,Offset=at-origin,Center=(LayeredSlotCenter)null};
            })
                .Concat((centers??Array.Empty<LayeredSlotCenter>()).Select(c=>
                    new {Edge=(IEdge)null,Offset=c.Offset(axis),Center=c}))
                .OrderBy(p=>p.Offset).ToList();
            if(ordered.Count==0 || ordered.Any(p=>!Point.Finite(p.Offset) || p.Offset<=0))return "review";
            // A full linear dimension can reference either one spanning edge
            // or the two limits. Equal numeric values alone do not prove coverage.
            if(farEdges!=null){
                var far=farEdges[axis];
                var span=((double[])((IVertex)far.GetStartVertex()).GetPoint())[axis]-origin;
                if(ordered.Last().Offset>=span-1e-8)return "review";
                int found=0;
                foreach(var d in All(view)){
                    if(d.Type2==1 || d.Type2==7 || d.Type2==8 || d.IsHoleCallout())continue;
                    var ann=(IAnnotation)d.GetAnnotation();
                    var refs=ann.GetAttachedEntities3() as object[];
                    var edges=refs?.OfType<IEdge>().ToArray();
                    bool Has(IEdge e)=>edges.Any(r=>app.IsSame(r,e)==1);
                    bool equal=Math.Abs(d.GetDimension2(0).SystemValue-span)<1e-8;
                    if(edges==null || edges.Length==0 || edges.Length!=refs.Length){
                        if(equal)return "review";
                        continue;
                    }
                    bool full=edges.Length==1 && (Has(datumEdges[1-axis]) || Has(farEdges[1-axis])) ||
                        edges.Length==2 && Has(datum) && Has(far);
                    if(!full)continue;
                    if(!equal || ann.IsDangling() || d.GetOverride() || ++found>1)return "review";
                }
                if(found==0)ordered.Add(new {Edge=far,Offset=span,Center=(LayeredSlotCenter)null});
            }
            var unique=ordered.Where((p,i)=>i==0 || p.Offset-ordered[i-1].Offset>1e-9).ToList();
            var expected=new[]{0.0}.Concat(unique.Select(p=>p.Offset)).ToArray();
            bool Matches(List<IDisplayDimension> rows,double[] targets){
                if(rows.Count!=targets.Length)return false;
                for(int i=0;i<rows.Count;i++){
                    if(rows[i].GetOverride() || !(Math.Abs(rows[i].GetDimension2(0).SystemValue-targets[i])<1e-8))return false;
                    var entities=((IAnnotation)rows[i].GetAnnotation()).GetAttachedEntities3() as object[];
                    if(entities==null)return false;
                    var attached=entities.OfType<IEdge>().ToArray();
                    if(!attached.Any(e=>app.IsSame(e,datum)==1))return false;
                    if(i==0)continue;
                    var candidates=ordered.Where(p=>Math.Abs(p.Offset-targets[i])<1e-9).ToArray();
                    if(candidates.Any(p=>p.Center!=null?p.Center.Attached(entities):
                        attached.Any(e=>app.IsSame(e,p.Edge)==1)))continue;
                    if(candidates.Any(p=>p.Center!=null))return false;
                    if(strictEdges || candidates.Any(p=>((ICurve)p.Edge.GetCurve()).IsLine()))return false;
                    // With automatic centre marks SW 2021 references an external
                    // sketch segment. Its two reference points straddle the hole centre.
                    var types=((IAnnotation)rows[i].GetAnnotation()).GetAttachedEntityTypes() as int[];
                    var refs=rows[i].GetDimension2(0).ReferencePoints as object[];
                    if(types==null || !types.Contains((int)swSelectType_e.swSelEXTSKETCHSEGS) ||
                       !entities.OfType<ISketchSegment>().Any() || refs==null || refs.Length<2 ||
                       !(refs[0] is IMathPoint p0) || !(refs[1] is IMathPoint p1))return false;
                    var a=(double[])p0.ArrayData;
                    var b=(double[])p1.ArrayData;
                    var math=(IMathUtility)app.GetMathUtility();
                    if(!candidates.Any(p=>{
                        var center=((double[])((ICurve)p.Edge.GetCurve()).CircleParams).Take(3).ToArray();
                        var projected=(IMathPoint)((IMathPoint)math.CreatePoint(center)).MultiplyTransform(view.ModelToViewTransform);
                        var c=(double[])projected.ArrayData;
                        return Math.Abs((a[0]+b[0])/2-c[0])<1e-7 && Math.Abs((a[1]+b[1])/2-c[1])<1e-7;
                    }))return false;
                }
                return true;
            }
            bool SelectTarget(int index){
                var target=unique[index-1];
                return target.Center!=null?target.Center.Select():view.SelectEntity(target.Edge,true);
            }
            var existing=Axis(view,axis);
            if(existing.Count>0){
                if(Matches(existing,expected) && OrdinateSubset.Missing(expected,
                    existing.Select(d=>d.GetDimension2(0).SystemValue).ToArray())?.Length==0)return "present";
                if(!explainExisting)return "review";
                var direction=axis==0?"X":"Y";
                // Report a strict subset only when every remaining item still
                // references the confirmed datum and its own model feature.
                if(existing.Count<expected.Length){
                    var values=existing.Select(d=>d.GetDimension2(0).SystemValue).ToArray();
                    var indices=OrdinateSubset.Missing(expected,values);
                    if(indices!=null && indices.Length>0 && Matches(existing,
                        expected.Where((t,i)=>!indices.Contains(i)).ToArray())){
                        // EditOrdinate inherits the existing zero, direction and text rail.
                        // Do not use Spread here: all original labels must stay put.
                        if(extendExisting && !checkOnly && doc!=null){
                            var old=existing.Select(d=>d.GetNameForSelection()).ToArray();
                            if(old.Any(string.IsNullOrWhiteSpace) || old.Distinct().Count()!=old.Length)return "review";
                            doc.ClearSelection2(true);
                            try{
                                if(!((IAnnotation)existing[0].GetAnnotation()).Select3(false,null))return "review";
                                foreach(int index in indices)
                                    if(!SelectTarget(index))return "review";
                                if(((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)!=indices.Length+1)
                                    return "review";
                                doc.EditOrdinate();
                            }finally{doc.SetPickMode();doc.ClearSelection2(true);}
                            doc.ForceRebuild3(false);
                            var updated=Axis(view,axis);
                            if(!Matches(updated,expected) ||
                                !old.SequenceEqual(updated.Where((d,i)=>!indices.Contains(i)).Select(d=>d.GetNameForSelection())))
                                return "discard";
                            return "created";
                        }
                        var missing=indices.Select(i=>expected[i]).ToArray();
                        var labels=missing.Take(5).Select(n=>(n*1000).ToString("0.######",System.Globalization.CultureInfo.InvariantCulture));
                        var list=string.Join("、",labels)+(missing.Length>5?"…":"");
                        throw new System.IO.InvalidDataException(
                            $"C01 视图 {view.Name} 的 {direction} 组缺少 {missing.Length} 项坐标，距基准 {list} mm。请核对原组并补齐后重试。");
                    }
                }
                throw new System.IO.InvalidDataException(
                    $"C02 视图 {view.Name} 的 {direction} 组与模型不匹配，请核对基准、重复值、替代值和几何关联。");
            }
            if(checkOnly || OrdinateSubset.Missing(expected,new[]{0d})==null)return "review";
            doc.ClearSelection2(true);
            try {
                if(!view.SelectEntity(datum,false))return "review";
                foreach(var p in unique)
                    if(!(p.Center!=null?p.Center.Select():view.SelectEntity(p.Edge,true)))return "review";
                if(doc.Extension.AddOrdinateDimension(axis==0?3:2,x,y,0)!=0)return "discard";
            } finally {doc.SetPickMode();doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            var created=Axis(view,axis);
            if(!Matches(created,expected))return "discard";
            string result=OrdinateLayout.Spread(doc,created,axis,limit,gap,reversed);
            return result=="adjusted" || result=="unchanged"?"created":"discard";
        }
    }
}
