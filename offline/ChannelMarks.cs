using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class ChannelMarks {
        static void Require(bool ok,string reason){
            if(!ok)throw new InvalidDataException("C44 "+reason);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<.00001;
        static IEdge[] Edges(IView view)=>((object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,
            (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().ToArray();
        static double[] Vertex(IEdge e,bool end)=>(double[])((IVertex)(end?e.GetEndVertex():e.GetStartVertex())).GetPoint();
        internal static bool Same(IEdge a,IEdge b){
            var ca=(ICurve)a.GetCurve();var cb=(ICurve)b.GetCurve();
            bool Matches(double[] u,double[] v)=>Enumerable.Range(0,3).All(i=>Near(u[i]*1000,v[i]*1000));
            if(ca.IsCircle() && cb.IsCircle()){
                var u=(double[])ca.CircleParams;var v=(double[])cb.CircleParams;
                return a.GetStartVertex()==null && b.GetStartVertex()==null && Matches(u,v) &&
                    Near(u[6]*2000,v[6]*2000) && Near(Math.Abs(u[3]*v[3]+u[4]*v[4]+u[5]*v[5]),1);
            }
            if(!ca.IsLine() || !cb.IsLine())return false;
            return new[]{false,true}.Any(end=>Matches(Vertex(a,false),Vertex(b,end)) &&
                Matches(Vertex(a,true),Vertex(b,!end)));
        }
        static void Dimension(List<Placement> fresh,IModelDoc2 doc,IView view,IEdge[] edges,double mm,double x,double y,bool horizontal,bool create,string suffix=null){
            bool diameter=suffix!=null;
            bool Attached(IDisplayDimension d){
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=ann.GetAttachedEntities3() as object[];
                return !ann.IsDangling() && refs!=null && refs.Length==edges.Length &&
                    edges.All(e=>refs.OfType<IEdge>().Any(r=>Same(e,r)));
            }
            bool Matches(IDisplayDimension d){
                return Attached(d) && !d.GetOverride() && !d.ShowParenthesis && !d.IsHoleCallout() &&
                    Near(d.GetDimension2(0).SystemValue*1000,mm) &&
                    (diameter?d.Type2==(int)swDimensionType_e.swDiameterDimension &&
                        (d.GetText((int)swDimensionTextParts_e.swDimensionTextSuffix)??"").Trim()==suffix:
                        d.Type2==(int)swDimensionType_e.swLinearDimension ||
                        d.Type2==(int)(horizontal?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension));
            }
            var old=PlateCoordinates.All(view);
            var linked=old.Where(Attached).ToArray();
            if(linked.Length==1 && Matches(linked[0]))return;
            Require(create && linked.Length==0,"通道尺寸缺失、重复、覆盖或引用不符 "+view.Name);
            doc.ClearSelection2(true);
            try{
                for(int i=0;i<edges.Length;i++)Require(view.SelectEntity(edges[i],i>0),"不能选择通道标注实体。");
                var added=(IDisplayDimension)(diameter?doc.AddDiameterDimension2(x*.001,y*.001,0):
                    horizontal?doc.AddHorizontalDimension2(x*.001,y*.001,0):doc.AddVerticalDimension2(x*.001,y*.001,0));
                Require(added!=null,"创建尺寸失败。");
                if(diameter && suffix.Length>0){
                    added.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," "+suffix);
                    // Keep the through/entry suffix clear of the sloping shaft.
                    added.SetBrokenLeader2(false,(int)swDisplayDimensionLeaderText_e.swBrokenLeaderHorizontalText);
                }
                doc.ForceRebuild3(false);
                Require(Matches(added),"新尺寸数值或实体关联不符。");
                fresh.Add(new Placement{Anchor=(IAnnotation)added.GetAnnotation(),View=view,Diameter=diameter,Horizontal=horizontal});
            }finally{doc.ClearSelection2(true);}
        }
        static IEdge Boundary(IEdge[] edges,int along,int fixedAxis,double fixedValue,ChannelProfile p,double? face=null){
            int normal=3-along-fixedAxis;
            var result=edges.FirstOrDefault(e=>{
                if(!((ICurve)e.GetCurve()).IsLine())return false;
                var a=Vertex(e,false);var b=Vertex(e,true);
                return (!face.HasValue || Near(a[normal]*1000,face.Value) && Near(b[normal]*1000,face.Value)) &&
                    Near(a[fixedAxis]*1000,fixedValue) && Near(b[fixedAxis]*1000,fixedValue) &&
                    Near(Math.Abs(a[along]-b[along])*1000,p.Max[along]-p.Min[along]);
            });
            Require(result!=null,"无法关联基准边。");return result;
        }
        internal static List<Placement> Add(IModelDoc2 doc,IView main,IView side,IView top,ChannelProfile p,bool create,string record){
            var fresh=new List<Placement>();
            ChannelProfile.Mouth[] entries=null;
            if(record!=null)ChannelDesign.Verify(p,main.ReferencedConfiguration,record,out entries);
            var box=new ViewEnvelope(main);
            var edges=Edges(main);
            double? front=entries==null?(double?)null:p.Max.Z;
            Dimension(fresh,doc,main,new[]{Boundary(edges,0,1,p.Max.Y,p,front)},p.Max.X-p.Min.X,(box.Left+box.Right)/2,box.Top+17,true,create);
            Dimension(fresh,doc,main,new[]{Boundary(edges,1,0,p.Min.X,p,front)},p.Max.Y-p.Min.Y,box.Left-13,(box.Bottom+box.Top)/2,false,create);
            var end=new ViewEnvelope(side);
            Dimension(fresh,doc,side,new[]{Boundary(Edges(side),2,1,p.Max.Y,p,entries?[0].Center.X)},p.Max.Z-p.Min.Z,(end.Left+end.Right)/2,end.Top+13,true,create);
            foreach(var pass in p.Channels){
                var view=pass.Axis==0?side:top;
                var outline=new ViewEnvelope(view);
                var visible=Edges(view);
                var mouths=entries==null?new[]{pass.Low,pass.High}:new[]{entries[pass.Axis]};
                double? entry=entries?[pass.Axis].Center[pass.Axis];
                var rims=visible.Where(e=>{
                    var c=(ICurve)e.GetCurve();
                    if(!c.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                    var data=(double[])c.CircleParams;
                    return Near(Math.Abs(data[pass.Axis+3]),1) && Near(data[6]*2000,pass.Diameter) &&
                        mouths.Any(mouth=>Enumerable.Range(0,3).All(i=>Near(data[i]*1000,mouth.Center[i])));
                }).ToArray();
                Require(rims.Length>0 && (entries==null || rims.Length==1),
                    "XYZ"[pass.Axis]+" 向通道无法唯一匹配入口圆边，请核对端面视图和设计记录。");
                var rim=rims[0];
                // A horizontal callout extends to the left of the insertion
                // point. Route the side leader past the thickness rail and
                // section arrows before it rises above the stock.
                bool sideCallout=pass.Axis==0 && record!=null;
                Dimension(fresh,doc,view,new[]{rim},pass.Diameter,outline.Right+(sideCallout?30:7),outline.Top+(sideCallout?21:24),true,create,record==null?"":"贯穿 "+record.Split('|')[5+pass.Axis].Substring(0,2)+"端");
                int u=pass.Axis==0?2:0,v=pass.Axis==0?1:2;
                var m=mouths[0].Center;
                var mid=ChannelSheet.LocationText(p,mouths[0],(double[])view.ModelToViewTransform.ArrayData,view.ScaleDecimal);
                Dimension(fresh,doc,view,new[]{Boundary(visible,v,u,p.Min[u],p,entry),rim},m[u]-p.Min[u],
                    mid.X,outline.Bottom-11,true,create);
                // Equal values in independent directions need distinct references.
                Dimension(fresh,doc,view,new[]{Boundary(visible,u,v,p.Min[v],p,entry),rim},m[v]-p.Min[v],
                    outline.Left-10,mid.Y,false,create);
            }
            return fresh;
        }

        internal sealed class Placement {
            internal IAnnotation Anchor;
            internal IView View;
            internal bool Diameter,Horizontal;

            // Sheet millimetres. Swing a diameter leader clear of the thickness
            // dimension first. Move a linear dimension perpendicular to its span to keep text centred.
            internal IEnumerable<Point> Options(double[] origin,ViewEnvelope owner){
                if(Diameter){
                    yield return new Point(owner.Right+15,owner.Top+8);
                    yield return new Point(owner.Right+21,owner.Top-10);
                    yield return new Point(owner.Right+14,owner.Top+23);
                    yield return new Point(owner.Right+7,owner.Top+6);
                    yield return new Point(owner.Right+21,(owner.Top+owner.Bottom)/2+10);
                }else{
                    var start=new Point(origin[0]*1000,origin[1]*1000);
                    var axis=Horizontal?new Point(0,1):new Point(1,0);
                    foreach(double d in new[]{-6d,6,-10,10})yield return start+axis*d;
                }
            }
        }

        // All moves are confined to new dimensions of this draft. A partial
        // improvement may help another pair but must never persist on failure.
        internal static void Arrange(IModelDoc2 doc,List<Placement> fresh,SheetZones zones,double gap,
                                     Dictionary<string,string> expected){
            if(fresh.Count==0)return;
            SheetReview Read()=>SheetReview.Read((IDrawingDoc)doc,zones,gap,expected);
            bool PairOnly(SheetReview r)=>r.Findings.Count==r.TextPairs+r.LinePairs;
            var initial=Read();
            if(initial.Findings.Count==0 || !PairOnly(initial))return;
            var current=initial;
            int budget=12;
            var undo=new Stack<Action>();
            bool resolved=false;
            try{
                foreach(var item in fresh.OrderByDescending(m=>m.Diameter)){
                    var ann=item.Anchor;
                    if(!current.Targets.Any(pair=>pair.Any(a=>ReferenceEquals(a,ann))))continue;
                    var origin=(double[])ann.GetPosition();
                    var owner=new ViewEnvelope(item.View);
                    bool AtOrigin(){
                        var p=(double[])ann.GetPosition();
                        return Near(p[0]*1000,origin[0]*1000) && Near(p[1]*1000,origin[1]*1000);
                    }
                    void Restore(){
                        // Some native dimensions reject a move while retaining
                        // the original anchor. No write is needed in that case.
                        if(AtOrigin())return;
                        Require(ann.SetPosition2(origin[0],origin[1],origin[2]),"无法恢复新增通道尺寸，请放弃副本。");
                        doc.ForceRebuild3(false);
                        Require(AtOrigin(),"新增通道尺寸位置恢复不符，请放弃副本。");
                    }
                    undo.Push(Restore);
                    bool improved=false;
                    foreach(var pos in item.Options(origin,owner)){
                        if(budget--<=0)return;
                        if(!ann.SetPosition2(pos.X*.001,pos.Y*.001,origin[2]))continue;
                        doc.ForceRebuild3(false);
                        var next=Read();
                        if(next.Count!=initial.Count || next.ViewCount!=initial.ViewCount || !PairOnly(next) ||
                            next.Findings.Count>=current.Findings.Count || next.Findings.Except(current.Findings).Any() ||
                            next.Targets.Any(pair=>pair.Any(a=>ReferenceEquals(a,ann))))continue;
                        var d=(IDisplayDimension)ann.GetSpecificAnnotation();
                        if(owner.TextHit(new Mark(d,DisplayReader.Read(d)),gap))continue;
                        current=next;
                        improved=true;
                        if(current.Findings.Count==0){resolved=true;return;}
                        break;
                    }
                    if(!improved)undo.Pop().Invoke();
                }
            }finally{
                if(!resolved)while(undo.Count!=0)undo.Pop().Invoke();
            }
        }
    }
}
