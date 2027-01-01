using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class SealMarks {
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J15 "+reason);
        }
        internal static void Measure(IModelDoc2 doc,PlateViews views,bool create,IView view,IEdge[] target,double value,double x,double y,bool diameter,bool horizontal=false,
            Func<object[],bool> selectSection=null){
            bool Same(IDisplayDimension d){
                var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                return refs!=null && refs.Length==target.Length &&
                    target.All(e=>refs.OfType<IEdge>().Any(r=>ChannelMarks.Same(e,r)));
            }
            string error=$"{view.Name} 尺寸 {value:0.###} 的类型、数值或引用不符。";
            var old=PlateCoordinates.All(view).Where(Same).ToArray();
            if(diameter){
                var peers=views.All.SelectMany(v=>PlateCoordinates.All(v))
                    .Where(d=>d.IsHoleCallout() || d.Type2==(int)swDimensionType_e.swDiameterDimension)
                    .Where(d=>Math.Abs(d.GetDimension2(0).SystemValue*1000-value)<1e-6).ToArray();
                Need(peers.Length==old.Length,"存在同径但引用或视图不同的标注，请先核对。");
            }
            if(old.Length==0 && create){
                doc.ClearSelection2(true);
                try{
                    if(selectSection!=null)Need(selectSection(target),error);
                    else for(int j=0;j<target.Length;j++)Need(view.SelectEntity(target[j],j>0),error);
                    var added=(IDisplayDimension)(diameter?doc.AddDiameterDimension2(x*.001,y*.001,0):
                        horizontal?doc.AddHorizontalDimension2(x*.001,y*.001,0):doc.AddVerticalDimension2(x*.001,y*.001,0));
                    Need(added!=null && Same(added),error);
                    doc.ForceRebuild3(false);
                }finally{doc.ClearSelection2(true);}
                return;
            }
            Need(old.Length==1,error);
            var mark=old[0];
            Need(!mark.GetOverride() && !mark.ShowParenthesis && !mark.IsHoleCallout() && !((IAnnotation)mark.GetAnnotation()).IsDangling() &&
                (diameter?mark.Type2==(int)swDimensionType_e.swDiameterDimension:
                mark.Type2==(int)(horizontal?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension) || mark.Type2==(int)swDimensionType_e.swLinearDimension)
                && Math.Abs(mark.GetDimension2(0).SystemValue*1000-value)<1e-6,error);
        }
        internal static void Apply(IModelDoc2 doc,PlateViews views,IView section,SealProfile p,
            double cx,double cy,double z0,bool create){
            Point Local(object vertex){
                var v=(double[])((IVertex)vertex).GetPoint();
                Need(Math.Abs(v[1]*1000-cy)<1e-5,"剖切面没有通过轴心。");
                return new Point(v[0]*1000-cx,v[2]*1000-z0);
            }
            IEdge[] Material(int sign){
                var hatches=section.GetFaceHatches() as object[];
                Need(hatches!=null && hatches.Length==2 && section.GetFaceHatchCount()==2,"剖面缺少两块材料。");
                IEdge[] found=null;
                foreach(IFaceHatch hatch in hatches){
                    var face=(IFace2)hatch.Face;
                    Need(face!=null && face.GetLoopCount()==1 && ((ISurface)face.GetSurface()).IsPlane(),"材料面不完整。");
                    var native=((object[])face.GetEdges()).Cast<IEdge>().ToArray();
                    Need(native.Length==8 && native.All(e=>((ICurve)e.GetCurve()).IsLine() &&
                        e.GetStartVertex()!=null && e.GetEndVertex()!=null),"剖面边界不完整。");
                    var edges=native.Select(e=>new Edge(Local(e.GetStartVertex()),Local(e.GetEndVertex()))).ToArray();
                    if(sign*edges[0].A.X<=0)continue;
                    Need(found==null,"重复剖面区域。");
                    found=p.Match(sign,face.GetArea()*1e6,edges).Select(i=>native[i]).ToArray();
                }
                Need(found!=null,"未找到指定侧的材料面。");
                return found;
            }
            var end=p.Back?views.Back:views.Main;
            var b=new ViewEnvelope(end);
            var diameters=new[]{p.Stock,p.Bore,p.Inner,p.Outer};
            for(int i=0;i<4;i++){
                var edges=((object[])end.GetVisibleEntities2(end.RootDrawingComponent.Component,
                    (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().Where(e=>{
                    var curve=(ICurve)e.GetCurve();
                    if(!curve.IsCircle() || e.GetStartVertex()!=null)return false;
                    var c=(double[])curve.CircleParams;
                    return Math.Abs(c[0]*1000-cx)<1e-6 && Math.Abs(c[1]*1000-cy)<1e-6 &&
                        Math.Abs(c[2]*1000-z0-p.Mouth)<1e-6 && Math.Abs(c[6]*2000-diameters[i])<1e-6;
                }).ToArray();
                Need(edges.Length==1,"端面圆边不唯一或被遮挡。");
                Measure(doc,views,create,end,edges,diameters[i],i%2==0?b.Left-6:b.Right+6,i<2?b.Top+4:b.Bottom-4,true);
            }
            var box=new ViewEnvelope(section);
            var left=Material(-1);
            Measure(doc,views,create,section,new[]{left[0],left[2]},p.Thickness,box.Left-10,(box.Bottom+box.Top)/2,false);
            var right=Material(1);
            Measure(doc,views,create,section,new[]{right[2],right[4]},p.Depth,box.Right+10,(box.Bottom+box.Top)/2,false);
            if(create)Apply(doc,views,section,p,cx,cy,z0,false);
        }
    }
}
