using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class KeywayMarks {
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J21 "+reason);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
        static IEdge[] Visible(IView v)=>((object[])v.GetVisibleEntities2(v.RootDrawingComponent.Component,
            (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().ToArray();
        internal static IEdge[] SectionPair(IView section,double x0,double cy,double cz,
            Func<double,Edge[],int[]> match,int i,int j,bool vertical=false,int expectedEdges=0){
            double[] XYZ(object vertex)=>(double[])((IVertex)vertex).GetPoint();
            Point Local(object vertex){
                var v=XYZ(vertex);
                Need(Near(v[vertical?0:1]*1000,cy),"剖面偏离剖切中心。");
                return new Point(v[vertical?1:0]*1000-x0,v[2]*1000-cz);
            }
            // Rebuild replaces the hatch edges, so reacquire them for every pair.
            var hatches=section.GetFaceHatches() as object[];
            Need(hatches!=null && hatches.Length==1 && section.GetFaceHatchCount()==1,"剖面应有一块连续材料。");
            var face=(IFace2)((IFaceHatch)hatches[0]).Face;
            Need(face!=null && face.GetLoopCount()==1 && ((ISurface)face.GetSurface()).IsPlane(),"剖面材料面异常。");
            var edges=((object[])face.GetEdges()).Cast<IEdge>().ToArray();
            Need((expectedEdges>0?edges.Length==expectedEdges:vertical?edges.Length==8 || edges.Length==6:edges.Length>=8 && edges.Length%4==0) && edges.All(e=>((ICurve)e.GetCurve()).IsLine() &&
                e.GetStartVertex()!=null && e.GetEndVertex()!=null),"剖面边界不完整。");
            var map=match(face.GetArea()*1e6,edges.Select(e=>new Edge(Local(e.GetStartVertex()),Local(e.GetEndVertex()))).ToArray());
            return new[]{edges[map[i]],edges[map[j]]};
        }
        internal static void Apply(IModelDoc2 doc,PlateViews views,IView section,KeywayProfile p,
            double x0,double cy,double cz,bool create){
            double[] XYZ(object vertex)=>(double[])((IVertex)vertex).GetPoint();
            IEdge[] Pair(int i,int j)=>SectionPair(section,x0,cy,cz,p.Match,i,j);
            var main=new ViewEnvelope(views.Main);
            var lips=Visible(views.Main);
            IEdge Lip(int sign){
                var matches=lips.Where(e=>{
                    if(!((ICurve)e.GetCurve()).IsLine() || e.GetStartVertex()==null || e.GetEndVertex()==null)return false;
                    var a=XYZ(e.GetStartVertex());var b=XYZ(e.GetEndVertex());
                    return Near(Math.Min(a[0],b[0])*1000,x0+p.Left) && Near(Math.Max(a[0],b[0])*1000,x0+p.Right) &&
                        new[]{a,b}.All(v=>Near(v[1]*1000,cy+sign*p.Width/2) && Near(v[2]*1000,cz+p.Floor+p.SideHeight));
                }).ToArray();
                Need(matches.Length==1,"主视图未找到唯一的槽口直边。");
                return matches[0];
            }
            SealMarks.Measure(doc,views,create,views.Main,new[]{Lip(-1),Lip(1)},p.Width,
                main.Right+16,(main.Top+main.Bottom)/2,false);
            var side=new ViewEnvelope(views.Side);
            var rims=Visible(views.Side).Where(e=>{
                var curve=(ICurve)e.GetCurve();
                if(!curve.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                var c=(double[])curve.CircleParams;
                return Near(Math.Abs(c[3]),1) && Near(c[6]*2000,p.Diameter) && Near(c[1]*1000,cy) &&
                    Near(c[2]*1000,cz) && (Near(c[0]*1000,x0) || Near(c[0]*1000,x0+p.Length));
            }).ToArray();
            Need(rims.Length==1,"侧视图端面圆边不唯一或被遮挡。");
            SealMarks.Measure(doc,views,create,views.Side,rims,p.Diameter,side.Right+3,side.Top-4,true);
            var box=new ViewEnvelope(section);
            var m=(double[])section.ModelToViewTransform.ArrayData;
            Need(Near(Math.Abs(m[0]),1) && Near(Math.Abs(m[7]),1),"剖面方向异常。");
            double X(double x)=>m[9]*1000+m[0]*(x0+x)*m[12];
            double crown=m[7]>0?box.Top:box.Bottom;
            double outward=crown+m[7]*10;
            SealMarks.Measure(doc,views,create,section,Pair(7,1),p.Length,X(p.Length/2),
                (m[7]>0?box.Bottom:box.Top)-m[7]*10,false,true);
            SealMarks.Measure(doc,views,create,section,Pair(7,5),p.Start,X(p.Start/2),outward,false,true);
            SealMarks.Measure(doc,views,create,section,Pair(5,3),p.Total,X((p.Start+p.End)/2),outward,false,true);
            SealMarks.Measure(doc,views,create,section,Pair(2,4),p.Depth,X(p.Length)+m[0]*10,
                crown-m[7]*p.Depth*m[12]/2,false);
            if(create)Apply(doc,views,section,p,x0,cy,cz,false);
        }
    }
}
