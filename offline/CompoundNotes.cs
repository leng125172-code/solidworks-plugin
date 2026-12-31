using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    // A cut entry and a Wizard thread have different owners. Only their
    // native dimensions supply values. Never reconstitute them from text.
    internal static class CompoundNotes {
        const int Hidden=(int)swAnnotationVisibilityState_e.swAnnotationHidden;
        const int Above=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
        const int Prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
        const int Suffix=(int)swDimensionTextParts_e.swDimensionTextSuffix;
        internal sealed class Pair {
            internal INote Note;
            internal IDisplayDimension Pilot,Mouth;
            internal string Key=>"Compound-"+Pilot.GetNameForSelection();
        }
        static IAnnotation Ann(IDisplayDimension d)=>(IAnnotation)d.GetAnnotation();
        static string Text(IDisplayDimension d,swDimensionTextParts_e p)=>d.GetText((int)p)??"";
        static string Top(IDisplayDimension d)=>Text(d,swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
        static string Bottom(IDisplayDimension d)=>Text(d,swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
        static string Before(IDisplayDimension d)=>Text(d,swDimensionTextParts_e.swDimensionTextPrefixDefinition);
        static string After(IDisplayDimension d)=>Text(d,swDimensionTextParts_e.swDimensionTextSuffixDefinition);
        static void Require(bool ok,string why){
            if(!ok)throw new InvalidDataException("H53 组合螺纹孔"+why+"，请核对入口及螺纹关联。");
        }
        static IEdge Edge(IAnnotation a){
            var refs=a.GetAttachedEntities3() as object[];
            Require(!a.IsDangling() && refs?.Length==1 && refs[0] is IEdge,"关联缺失");
            var e=(IEdge)refs[0];
            Require(((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()==null,"未关联整圆");
            return e;
        }
        static double[] Circle(IEdge e)=>(double[])((ICurve)e.GetCurve()).CircleParams;
        static bool Same(IEdge a,IEdge b){
            var x=Circle(a);var y=Circle(b);
            return Mm(x[0])==Mm(y[0]) && Mm(x[1])==Mm(y[1]) && Mm(x[2])==Mm(y[2]) &&
                Mm(x[6]*2)==Mm(y[6]*2) && Math.Abs(Math.Abs(x[5])-1)<1e-8 && Math.Abs(Math.Abs(y[5])-1)<1e-8;
        }
        internal static HashSet<string> Sources(Pair[] pairs){
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in pairs)
                Require(ids.Add(p.Pilot.GetNameForSelection()) && ids.Add(p.Mouth.GetNameForSelection()),"重复引用");
            return ids;
        }
        // Reconstruct from native links and circle attachments after reopen.
        // Do not treat a hidden dimension by itself as a completed callout.
        internal static Pair[] Pairs(IView view,IEnumerable<IDisplayDimension> dimensions=null){
            var hidden=(dimensions??PlateCoordinates.All(view)).Where(d=>d.IsHoleCallout() && Ann(d).Visible==Hidden).ToArray();
            if(!hidden.Any(d=>Before(d)=="<hw-threaddesc>"))return Array.Empty<Pair>();
            var notes=(view.GetNotes() as object[]??Array.Empty<object>()).OfType<INote>().ToArray();
            var result=new List<Pair>();
            foreach(var pilot in hidden.Where(d=>Before(d)=="<hw-threaddesc>")){
                string first="\""+pilot.GetNameForSelection()+"\"\n";
                var linked=notes.Where(n=>(n.PropertyLinkedText??"").Replace("\r\n","\n").StartsWith(first,StringComparison.Ordinal)).ToArray();
                Require(linked.Length==1,"合注缺失或重复");
                var target=Edge((IAnnotation)linked[0].GetAnnotation());
                var mouths=hidden.Where(d=>Same(Edge(Ann(d)),target)).ToArray();
                Require(mouths.Length==1,"外圆引用不唯一");
                result.Add(new Pair{Note=linked[0],Pilot=pilot,Mouth=mouths[0]});
            }
            var pairs=result.ToArray();
            Sources(pairs); // A hidden source cannot belong to two visible pairs.
            return pairs;
        }
        static IFeature Owner(IEdge rim,bool cone){
            var walls=((object[])rim.GetTwoAdjacentFaces2()).Cast<IFace2>()
                .Where(f=>cone?((ISurface)f.GetSurface()).IsCone():((ISurface)f.GetSurface()).IsCylinder()).ToArray();
            Require(walls.Length==1,"孔壁不唯一");
            var owner=walls[0].GetFeature() as IFeature;
            Require(owner!=null,"孔壁没有所属特征");
            return owner;
        }
        static string KindOf(IFeature f)=>f.GetTypeName2()=="ICE"?f.GetTypeName():f.GetTypeName2();
        static bool PilotRim(IEdge e,BoreGeometry bore,double z){
            var c=Circle(e);
            return Mm(c[0])==bore.X && Mm(c[1])==bore.Y && Mm(c[6]*2)==bore.Size.Pilot &&
                Math.Abs(Mm(c[2])-(z-bore.Size.Depth))<1.0001e-6 && Math.Abs(Math.Abs(c[5])-1)<1e-8;
        }
        static string Expression(Pair p,BoreGeometry bore){
            var s=bore.Size;
            var rim=Edge(Ann(p.Mouth));
            var pilot=Edge(Ann(p.Pilot));
            var z=Mm(Circle(rim)[2]);
            Require(BoreNotes.IsOpening(rim,bore,z) && PilotRim(pilot,bore,z) &&
                KindOf(Owner(pilot,false))=="HoleWzd","下段没有对应向导");
            var owner=Owner(rim,s.EntryKind==HoleDesign.Entry.Chamfer);
            Require(KindOf(owner)=="Cut" || KindOf(owner)=="CutExtrude","切除特征不匹配");
            var dims=new List<(string name,double value,bool angular)>();
            for(var d=owner.GetFirstDisplayDimension() as IDisplayDimension;d!=null;
                d=owner.GetNextDisplayDimension(d) as IDisplayDimension){
                var dim=d.GetDimension2(0);
                Require(dim!=null && dims.Count<2,"切除尺寸不唯一");
                dims.Add((dim.FullName,dim.SystemValue,d.Type2==(int)swDimensionType_e.swAngularDimension));
            }
            var expr=CompoundExpression(s,p.Pilot.GetNameForSelection(),p.Mouth.GetNameForSelection(),dims.ToArray());
            Require(expr!=null,"切除深度或角度不匹配");
            return expr;
        }
        internal static bool At(Pair pair,BoreGeometry bore,double z)=>BoreNotes.IsOpening(Edge(Ann(pair.Mouth)),bore,z);
        // Drawing selections can include a view in addition to the note
        // and the edge. Resolve a unique selected edge in this view rather
        // than assuming that it occupies the part document's second slot.
        static void Attach(IModelDoc2 doc,IView view,IAnnotation note,IEdge mouth,BoreGeometry bore,double z){
            doc.ClearSelection2(true);
            try{
                Require(note.Select3(false,null),"合注无法选中");
                Require(view.SelectEntity(mouth,true),"合注无法增选外圆");
                var selection=(ISelectionMgr)doc.SelectionManager;
                IEdge target=null;
                int count=selection.GetSelectedObjectCount2(-1);
                for(int i=1;i<=count;i++){
                    if(!(selection.GetSelectedObject6(i,-1) is IEdge edge))continue;
                    Require(target==null && (selection.GetSelectedObjectsDrawingView2(i,-1) as IView)?.Name==view.Name,
                        "引线所选视图不符");
                    Require(BoreNotes.IsOpening(edge,bore,z) && Same(edge,mouth),"引线所选圆边与入口不符");
                    target=edge;
                }
                Require(target!=null,"合注没有选中外圆");
                // SetAttachedEntities requires SAFEARRAY(IDispatch), not a
                // SAFEARRAY(VARIANT). Re-read the actual link after rebuild.
                Require(note.SetAttachedEntities(new[]{new DispatchWrapper(target)}),"合注未能绑定外圆");
            }finally{doc.ClearSelection2(true);}
        }
        internal static void Check(Pair pair,BoreGeometry bore){
            var a=(IAnnotation)pair.Note.GetAnnotation();
            var m=pair.Mouth;var d=pair.Pilot;
            Require(a.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible,"合注不可见");
            Require(a.GetLeaderCount()==1,"合注引线数量不符");
            Require(Same(Edge(a),Edge(Ann(m))),"引线未指向外圆");
            Require(pair.Note.IncludeDimPrefixSuffixTolerance,"合注尺寸格式不符");
            Require(new[]{d,m}.All(t=>t.IsHoleCallout() && !t.ShowParenthesis && !t.GetOverride() &&
                Ann(t).Visible==Hidden && Top(t)=="" && Bottom(t)=="") &&
                Before(d)=="<hw-threaddesc>" && After(d)=="" && Mm(d.GetDimension2(0).SystemValue)==bore.Size.Pilot &&
                Mm(m.GetDimension2(0).SystemValue)==bore.Size.Outer,"源尺寸被改写");
            if(bore.Size.EntryKind==HoleDesign.Entry.Protective)
                Require(Before(m)=="<HOLE-SPOT><MOD-DIAM>" && After(m)=="","保护沉孔前后缀不匹配");
            var expr=Expression(pair,bore);
            var data=a.GetDisplayData() as IDisplayData;
            Require(pair.Note.PropertyLinkedText?.Replace("\r\n","\n")==expr.Replace("\r\n","\n"),"尺寸引用已改变");
            Require(data!=null && CompoundLinked(bore.Size,expr,pair.Note.PropertyLinkedText,
                Enumerable.Range(0,data.GetTextCount()).Select(i=>data.GetTextAtIndex(i)).ToArray()),"显示值与模型引用不符");
        }
        internal static Pair Create(IModelDoc2 doc,IView view,BoreGeometry bore,double x,double y,
                                    PlateRims rims,bool lift,CompoundPlacement.Trace trace){
            var spec=bore.Size;
            Require(CalloutSearch.FrontCompound(spec) && !spec.LeftHand,"加工面或旋向未核实");
            IBody2 Body()=>((object[])((IPartDoc)view.ReferencedDocument).GetBodies2(0,false)).Cast<IBody2>().Single();
            var z=BoreNotes.FaceZ(Body(),spec);
            IDisplayDimension Source(bool outer){
                bool Match(IEdge e)=>outer?BoreNotes.IsOpening(e,bore,z):
                    ((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()==null && PilotRim(e,bore,z);
                var edges=((object[])Body().GetEdges()).Cast<IEdge>().Where(Match).ToArray();
                Require(edges.Length==1,"找不到唯一圆边");
                IDisplayDimension d;
                doc.ClearSelection2(true);
                try{
                    Require(view.SelectEntity(edges[0],false),"无法选择圆边");
                    d=((IDrawingDoc)doc).AddHoleCallout2(x,y,0) as IDisplayDimension;
                }finally{doc.ClearSelection2(true);}
                Require(d!=null,"无法生成源尺寸");
                doc.ForceRebuild3(false);
                var e2=Edge(Ann(d));
                var label=BoreNotes.Label(d);
                Require(Match(e2) && !d.ShowParenthesis && (outer?
                    BoreNotes.ReadCut(d,e2,Top(d),Bottom(d)).CompoundSource(spec,Top(d),Bottom(d),label):
                    CompoundPilotSource(spec,Mm(d.GetDimension2(0).SystemValue),Top(d),Before(d),After(d),Bottom(d),label)),
                    outer?"入口定义未核实":"下段向导定义未核实");
                return d;
            }
            var pair=new Pair{Mouth=Source(true),Pilot=Source(false)};
            pair.Pilot.SetText(Above,"");
            pair.Pilot.SetText(Prefix,"<hw-threaddesc>");
            pair.Mouth.SetText(Above,"");
            if(spec.EntryKind==HoleDesign.Entry.Protective)pair.Mouth.SetText(Suffix,"");
            doc.ForceRebuild3(false);
            var expr=Expression(pair,bore);
            doc.ClearSelection2(true);
            try{
                var mouth=Edge(Ann(pair.Mouth));
                if(lift){
                    // Bind the exact edge, drawing view and model-space pick
                    // together. A screen hit can return a concentric pilot.
                    var request=rims.UpperPick(bore,new Point(x*1000,y*1000),z);
                    Require(request!=null,"引线缺少外圆目标");
                    var selection=(ISelectionMgr)doc.SelectionManager;
                    var data=(SelectData)selection.CreateSelectData();
                    data.View=(View)view;
                    data.X=request[0];data.Y=request[1];data.Z=request[2];
                    Require(((IEntity)mouth).Select4(false,data) && selection.GetSelectedObjectCount2(-1)==1,
                        "无法选择引线圆边");
                    var picked=selection.GetSelectedObject6(1,-1) as IEdge;
                    Require(picked!=null && BoreNotes.IsOpening(picked,bore,z) && Same(picked,mouth),
                        "引线所选圆边与入口不符");
                    Require((selection.GetSelectedObjectsDrawingView2(1,-1) as IView)?.Name==view.Name,
                        "引线所选视图不符");
                    trace.Pick=PlateRims.PickMatches(request,selection.GetSelectionPoint2(1,-1) as double[])?4:3;
                }else Require(view.SelectEntity(mouth,false),"无法选择引线圆边");
                if(lift){
                    // Establish the note position before SW computes its initial
                    // edge attachment. Use the current drawing's hole style.
                    var font=doc.Extension.GetUserPreferenceTextFormat(
                        (int)swUserPreferenceTextFormat_e.swDetailingDimensionTextFormat,
                        (int)swUserPreferenceOption_e.swDetailingHoleDimension);
                    Require(font!=null && font.CharHeight>0,"无法核实合注字高");
                    pair.Note=((IDrawingDoc)doc).CreateText2(expr,x,y,0,font.CharHeight,0) as INote;
                }else pair.Note=doc.InsertNote(expr) as INote;
            }finally{doc.ClearSelection2(true);}
            Require(pair.Note!=null,"无法合并原生引用");
            pair.Note.IncludeDimPrefixSuffixTolerance=true;
            var annotation=(IAnnotation)pair.Note.GetAnnotation();
            if(!lift)annotation.SetPosition2(x,y,0);
            else if(annotation.GetLeaderCount()==0){
                // CreateText2 can produce a leaderless note even with a selected
                // edge. Only attach a new note to its own verified source edge.
                var target=Edge(Ann(pair.Mouth));
                Require(BoreNotes.IsOpening(target,bore,z),"引线所选圆边与入口不符");
                Require(annotation.SetLeader3((int)swLeaderStyle_e.swBENT,(int)swLeaderSide_e.swLS_SMART,
                    true,false,false,false)>=0,"合注引线样式未设置");
                Attach(doc,view,annotation,target,bore,z);
            }
            Ann(pair.Pilot).Visible=Hidden;
            Ann(pair.Mouth).Visible=Hidden;
            doc.ForceRebuild3(false);
            Check(pair,bore);
            return pair;
        }
    }
}
