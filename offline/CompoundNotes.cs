using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    // A cut entry and a Wizard thread have different owners. Only their
    // native dimensions supply values. Never reconstitute them from text.
    internal static partial class CompoundNotes {
        const int Hidden=(int)swAnnotationVisibilityState_e.swAnnotationHidden;
        const int Above=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
        const int Prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
        const int Suffix=(int)swDimensionTextParts_e.swDimensionTextSuffix;
        internal sealed partial class Pair {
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
            var notes=(view.GetNotes() as object[]??Array.Empty<object>()).OfType<INote>().ToArray();
            var groups=ReadGroups(notes);
            var linkedPilots=groups.Select(g=>CompoundPilotName(g.Linked)).ToArray();
            Require(linkedPilots.All(n=>n!=null),"尺寸引用已改变");
            Require(!notes.Any(n=>CompoundPilotName(n.PropertyLinkedText)!=null),"旧合注缺少分隔线");
            if(linkedPilots.Length>0){
                // Do not rely solely on the ordinary display dimension walk
                // for hidden sources. Restrict enumeration to this view.
                var found=new List<IDisplayDimension>();
                for(var a=view.GetFirstAnnotation3() as IAnnotation;a!=null;a=a.GetNext3() as IAnnotation){
                    if(a.Visible!=Hidden || a.GetType()!=(int)swAnnotationType_e.swDisplayDimension)continue;
                    if(a.GetSpecificAnnotation() is IDisplayDimension d && d.IsHoleCallout())found.Add(d);
                }
                var known=new HashSet<string>(hidden.Select(d=>d.GetNameForSelection()),StringComparer.Ordinal);
                Require(found.Select(d=>d.GetNameForSelection()).Distinct(StringComparer.Ordinal).Count()==found.Count,
                    "重复引用");
                hidden=hidden.Concat(found.Where(d=>!known.Contains(d.GetNameForSelection()))).ToArray();
                Require(linkedPilots.All(name=>hidden.Count(d=>d.GetNameForSelection()==name &&
                    Before(d)=="<hw-threaddesc>")==1),"合注缺失或重复");
            }
            if(!hidden.Any(d=>Before(d)=="<hw-threaddesc>"))return Array.Empty<Pair>();
            var result=new List<Pair>();
            foreach(var pilot in hidden.Where(d=>Before(d)=="<hw-threaddesc>")){
                var linked=groups.Where(g=>CompoundPilotName(g.Linked)==pilot.GetNameForSelection()).ToArray();
                Require(linked.Length==1,"合注缺失或重复");
                var target=Edge((IAnnotation)linked[0].Note.GetAnnotation());
                var mouths=hidden.Where(d=>Same(Edge(Ann(d)),target)).ToArray();
                Require(mouths.Length==1,"外圆引用不唯一");
                linked[0].Pilot=pilot;linked[0].Mouth=mouths[0];
                result.Add(linked[0]);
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
        const int Underline=(int)swLeaderStyle_e.swUNDERLINED;
        internal static void Check(Pair pair,BoreGeometry bore){
            var a=(IAnnotation)pair.Note.GetAnnotation();
            var m=pair.Mouth;var d=pair.Pilot;
            Require(a.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible,"合注不可见");
            Require(a.GetLeaderCount()==1,"合注引线数量不符");
            var style=a.GetLeaderStyle();
            Require(style==Underline,"合注引线样式未设置");
            Require(Same(Edge(a),Edge(Ann(m))),"引线未指向外圆");
            Require(pair.Note.IncludeDimPrefixSuffixTolerance,"合注尺寸格式不符");
            Require(new[]{d,m}.All(t=>t.IsHoleCallout() && !t.ShowParenthesis && !t.GetOverride() &&
                Ann(t).Visible==Hidden && Top(t)=="" && Bottom(t)=="") &&
                Before(d)=="<hw-threaddesc>" && After(d)=="" && Mm(d.GetDimension2(0).SystemValue)==bore.Size.Pilot &&
                Mm(m.GetDimension2(0).SystemValue)==bore.Size.Outer,"源尺寸被改写");
            if(bore.Size.EntryKind==HoleDesign.Entry.Protective)
                Require(Before(m)=="<HOLE-SPOT><MOD-DIAM>" && After(m)=="","保护沉孔前后缀不匹配");
            var expr=Expression(pair,bore);
            var cut=(IAnnotation)pair.Cut.GetAnnotation();
            Require(cut.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible && !cut.IsDangling() &&
                cut.GetLeaderCount()==0 && pair.Cut.IncludeDimPrefixSuffixTolerance,"下行有独立引线");
            var shot=pair.Read();
            Require(pair.Linked?.Replace("\r\n","\n")==expr.Replace("\r\n","\n"),"尺寸引用已改变");
            Require(shot.Issues.Count==0 && CompoundLinked(bore.Size,expr,pair.Linked,
                shot.Text.Select(f=>f.Text).ToArray()),"显示值与模型引用不符");
            CheckShelf(shot,pair.Cut.GetExtent() as double[]);
        }
        static void CheckShelf(DisplayReader.Snapshot shot,double[] extent){
            Require(CalloutSearch.TryShelf(shot.Lines,out var left,out var right),"水平线与引线未相接");
            Require(extent?.Length==6 && extent[3]>extent[0] && extent[0]*1000>=left.X-.3 &&
                extent[3]*1000<=right.X+.3,"水平线短于下行");
            var rows=shot.Text.Select(t=>(Origin:new Point(t.RawPosition[0]*1000,t.RawPosition[1]*1000),
                Height:t.RawHeight*1000)).ToArray();
            Require(rows.Length>=2,"显示值与模型引用不符");
            if(!CalloutSearch.NativeRows(left,right,rows,extent[1]*1000,extent[4]*1000)){
                // Offsets in micrometres only. No document identifiers or text.
                int index=Enumerable.Range(1,rows.Length-1).FirstOrDefault(i=>
                    !CalloutSearch.NativeRows(left,right,new[]{rows[0],rows[i]},extent[1]*1000,extent[4]*1000));
                var a=rows[0];var b=rows[Math.Max(1,index)];
                var values=new[]{right.X-left.X,a.Origin.X-left.X,a.Origin.Y-left.Y,a.Height,
                    b.Origin.X-left.X,b.Origin.Y-left.Y,b.Height,extent[1]*1000-left.Y,extent[4]*1000-left.Y};
                string offsets=String.Join(",",values.Select(v=>Math.Round(v*1000).ToString(
                    System.Globalization.CultureInfo.InvariantCulture)));
                throw new InvalidDataException("H53 组合螺纹孔水平线未分隔上下两行，请核对上下行位置。行距("+offsets+")");
            }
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
            var rows=expr.Replace("\r\n","\n").Split('\n');
            Require(rows.Length==2,"尺寸引用已改变");
            doc.ClearSelection2(true);
            try{
                var mouth=Edge(Ann(pair.Mouth));
                if(lift){
                    // Bind the exact edge, drawing view and sheet-space pick
                    // together. A screen hit can return a concentric pilot.
                    var request=rims.UpperPick(bore,new Point(x*1000,y*1000));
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
                pair.Note=doc.InsertNote(rows[0]) as INote;
            }finally{doc.ClearSelection2(true);}
            Require(pair.Note!=null,"无法合并原生引用");
            pair.Note.IncludeDimPrefixSuffixTolerance=true;
            var annotation=(IAnnotation)pair.Note.GetAnnotation();
            // The shelf must belong to the linked note so that moving it
            // cannot strand a separate line on the drawing.
            Require(annotation.SetLeader3(Underline,(int)swLeaderSide_e.swLS_SMART,
                true,false,false,false)==0,"合注引线样式未设置");
            Require(annotation.SetPosition2(x,y,0),"合注无法定位");
            Ann(pair.Pilot).Visible=Hidden;
            Ann(pair.Mouth).Visible=Hidden;
            doc.ForceRebuild3(false);
            BindEntry(doc,view,pair,rows,rims,bore,lift ? new Point(x*1000,y*1000) : (Point?)null);
            Check(pair,bore);
            return pair;
        }
    }
}
