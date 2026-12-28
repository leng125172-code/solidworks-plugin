using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class UndercutMarks {
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("G43 "+reason);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
        static IEdge[] Visible(IView view)=>((object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,
            (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().ToArray();
        internal static IEdge Edge(IEdge[] edges,double x,double y,double z,double a,double b,double c){
            bool At(object v,double i,double j,double k){
                var q=(double[])((IVertex)v).GetPoint();
                return Near(q[0]*1000,i) && Near(q[1]*1000,j) && Near(q[2]*1000,k);
            }
            var found=edges.Where(e=>((ICurve)e.GetCurve()).IsLine() &&
                ((At(e.GetStartVertex(),x,y,z) && At(e.GetEndVertex(),a,b,c)) ||
                 (At(e.GetEndVertex(),x,y,z) && At(e.GetStartVertex(),a,b,c)))).ToArray();
            Need(found.Length==1,"未能唯一定位槽边，请检查遮挡和视图方向。");
            return found[0];
        }

        internal static void Apply(IModelDoc2 doc,PlateViews views,UndercutProfile p,bool create){
            void Mark(IView view,double value,double x,double y,char direction,params IEdge[] edges){
                bool angle=direction=='A';
                bool Matches(IDisplayDimension d){
                    var ann=(IAnnotation)d.GetAnnotation();
                    var refs=ann.GetAttachedEntities3() as object[];
                    return !ann.IsDangling() && !d.IsHoleCallout() && !d.GetOverride() && !d.ShowParenthesis && refs!=null && refs.Length==edges.Length &&
                        edges.All(e=>refs.OfType<IEdge>().Any(r=>ChannelMarks.Same(e,r))) &&
                        (angle?d.Type2==(int)swDimensionType_e.swAngularDimension:
                            d.Type2==(int)swDimensionType_e.swLinearDimension ||
                            d.Type2==(int)(direction=='H'?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension)) &&
                        (!angle || create || StepWitness.AngleText(DisplayReader.Read(d).Text.Select(t=>t.Text).ToArray(),value)) &&
                        Near(d.GetDimension2(0).SystemValue*(angle?180/Math.PI:1000),value);
                }
                var old=PlateCoordinates.All(view);
                int matches=old.Count(Matches);
                if(matches==1)return;
                Need(create && matches==0,"请检查重复、缺失或失去关联的尺寸。");
                Need(!old.Any(d=>{
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    return refs!=null && refs.Length==edges.Length &&
                        edges.All(e=>refs.OfType<IEdge>().Any(r=>ChannelMarks.Same(e,r)));
                }),"已有标注引用同一组边，请核对数值和类型。");
                doc.ClearSelection2(true);
                try{
                    for(int i=0;i<edges.Length;i++)Need(view.SelectEntity(edges[i],i!=0),"选择实体失败。");
                    x*=.001;y*=.001;
                    var added=(IDisplayDimension)(angle?doc.AddDimension2(x,y,0):
                        direction=='H'?doc.AddHorizontalDimension2(x,y,0):doc.AddVerticalDimension2(x,y,0));
                    Need(added!=null && Matches(added),"创建的尺寸数值、类型或关联不符合端面。");
                }finally{doc.ClearSelection2(true);}
            }
            var front=views.Main;var side=views.Side;
            var box=new ViewEnvelope(front);var end=new ViewEnvelope(side);
            var visible=Visible(front);var endEdges=Visible(side);
            var m=(double[])side.ModelToViewTransform.ArrayData;
            double endX=m[2]>0?p.X1:p.X0;
            double lo=p.Center-p.Opening/2,hi=p.Center+p.Opening/2;
            double bottom=p.Center-p.Bottom/2,floor=p.Z1-p.Depth;
            IEdge Rail(double y)=>Edge(visible,p.X0,y,p.Z1,p.X1,y,p.Z1);
            IEdge End(double y,double z,double b,double c)=>Edge(endEdges,endX,y,z,endX,b,c);
            var lip=End(p.Y0,p.Z1,lo,p.Z1);
            var baseEdge=End(bottom,floor,p.Center+p.Bottom/2,floor);
            double mid=(box.Left+box.Right)/2,cy=(box.Bottom+box.Top)/2;
            Mark(front,p.X1-p.X0,mid,box.Top+13,'H',Rail(p.Y1));
            Mark(front,p.Y1-p.Y0,box.Left-24,cy,'V',Rail(p.Y0),Rail(p.Y1));
            Mark(front,lo-p.Y0,box.Left-11,box.Bottom+(lo-p.Y0)*front.ScaleDecimal/2,'V',Rail(p.Y0),Rail(lo));
            Mark(front,p.Opening,box.Right+12,box.Bottom+(p.Center-p.Y0)*front.ScaleDecimal,'V',Rail(lo),Rail(hi));
            double sx=(end.Left+end.Right)/2;
            Mark(side,p.Z1-p.Z0,sx,end.Top+13,'H',End(p.Y1,p.Z0,p.Y1,p.Z1));
            Mark(side,p.Depth,sx,end.Bottom-13,'H',lip,baseEdge);
            if(p.Tee){
                Mark(side,p.NeckDepth,sx,end.Bottom-26,'H',lip,End(bottom,p.Z1-p.NeckDepth,lo,p.Z1-p.NeckDepth));
                Mark(side,p.Bottom,end.Right+12,end.Bottom+(p.Center-p.Y0)*side.ScaleDecimal,'V',baseEdge);
            }else{
                // Place the angle inside the acute sector between floor and flank.
                double rad=p.Angle*Math.PI/360;
                double ax=m[9]*1000+floor*m[6]*side.ScaleDecimal;
                double ay=m[10]*1000+bottom*side.ScaleDecimal;
                Mark(side,p.Angle,ax+Math.Sign(m[6])*13*Math.Sin(rad),ay+13*Math.Cos(rad),'A',
                    baseEdge,End(bottom,floor,lo,p.Z1));
            }
        }
    }
}
