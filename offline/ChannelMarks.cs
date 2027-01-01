using System;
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
        static void Dimension(IModelDoc2 doc,IView view,IEdge[] edges,double mm,double x,double y,bool horizontal,bool create,string suffix=null){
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
                if(diameter && suffix.Length>0)added.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," "+suffix);
                doc.ForceRebuild3(false);
                Require(Matches(added),"新尺寸数值或实体关联不符。");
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
        internal static void Add(IModelDoc2 doc,IView main,IView side,IView top,ChannelProfile p,bool create,string record){
            ChannelProfile.Mouth[] entries=null;
            if(record!=null)ChannelDesign.Verify(p,main.ReferencedConfiguration,record,out entries);
            var box=new ViewEnvelope(main);
            var edges=Edges(main);
            double? front=entries==null?(double?)null:p.Max.Z;
            Dimension(doc,main,new[]{Boundary(edges,0,1,p.Max.Y,p,front)},p.Max.X-p.Min.X,(box.Left+box.Right)/2,box.Top+17,true,create);
            Dimension(doc,main,new[]{Boundary(edges,1,0,p.Min.X,p,front)},p.Max.Y-p.Min.Y,box.Left-13,(box.Bottom+box.Top)/2,false,create);
            var end=new ViewEnvelope(side);
            Dimension(doc,side,new[]{Boundary(Edges(side),2,1,p.Max.Y,p,entries?[0].Center.X)},p.Max.Z-p.Min.Z,(end.Left+end.Right)/2,end.Top+13,true,create);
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
                Dimension(doc,view,new[]{rim},pass.Diameter,outline.Right+7,outline.Top+24,true,create,record==null?"":"贯穿 "+record.Split('|')[5+pass.Axis].Substring(0,2)+"端");
                int u=pass.Axis==0?2:0,v=pass.Axis==0?1:2;
                var m=mouths[0].Center;
                Dimension(doc,view,new[]{Boundary(visible,v,u,p.Min[u],p,entry),rim},m[u]-p.Min[u],
                    (outline.Left+outline.Right)/2,outline.Bottom-11,true,create);
                // Equal values in independent directions need distinct references.
                Dimension(doc,view,new[]{Boundary(visible,u,v,p.Min[v],p,entry),rim},m[v]-p.Min[v],
                    outline.Left-10,(outline.Bottom+outline.Top)/2,false,create);
            }
        }
    }
}
