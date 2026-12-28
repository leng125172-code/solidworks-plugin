using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Keep the actual trimmed edges for association, even when the STEP seam
    // splits one semicircle. Only the loaded view's entry plane is eligible.
    internal sealed class LayeredRims {
        readonly double[] origin;
        readonly IEdge[] curves,lines;
        Point XY(double[] p)=>new Point((p[0]-origin[0])*1000,(p[1]-origin[1])*1000);
        static double[] Pos(object vertex)=>(double[])((IVertex)vertex).GetPoint();
        static double Length(Point p)=>Math.Sqrt(p.Dot(p));
        internal LayeredRims(IView view,double[] min,double height){
            origin=min;
            bool On(double[] p)=>Math.Abs((p[2]-min[2])*1000-height)<1e-5;
            var edges=((object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,
                (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>()
                .Where(e=>e.GetStartVertex()!=null && e.GetEndVertex()!=null &&
                    On(Pos(e.GetStartVertex())) && On(Pos(e.GetEndVertex()))).ToArray();
            lines=edges.Where(e=>((ICurve)e.GetCurve()).IsLine()).ToArray();
            curves=edges.Where(e=>{
                var c=(ICurve)e.GetCurve();
                if(!c.IsCircle())return false;
                var p=(double[])c.CircleParams;
                return On(p) && Math.Abs(Math.Abs(p[5])-1)<1e-8;
            }).ToArray();
        }
        internal IEdge[] Arc(Edge expected){
            var pieces=curves.Where(e=>{
                var p=(double[])((ICurve)e.GetCurve()).CircleParams;
                return Length(XY(p)-expected.Center)<1e-6 &&
                    Math.Abs(p[6]*1000-Length(expected.A-expected.Center))<1e-6;
            }).Select(e=>{
                var c=(ICurve)e.GetCurve();
                var t=e.GetCurveParams3();
                var mid=XY((double[])c.Evaluate2((t.UMinValue+t.UMaxValue)/2,0));
                return new {Entity=e,Trim=new Edge(XY(Pos(e.GetStartVertex())),XY(Pos(e.GetEndVertex())),
                    XY((double[])c.CircleParams),0,mid)};
            }).ToArray();
            if(!expected.Same(SlotFragments.Join(pieces.Select(p=>p.Trim).ToArray())))
                throw new InvalidDataException("G58 槽端可见弧与开口不符。");
            return pieces.OrderBy(p=>Length(p.Trim.Mid-expected.Mid)).ThenBy(p=>p.Trim.Mid.Y)
                .ThenBy(p=>p.Trim.Mid.X).Select(p=>p.Entity).ToArray();
        }
        internal IEdge Right(double width,double top){
            var hits=lines.Where(e=>{
                var a=XY(Pos(e.GetStartVertex()));var b=XY(Pos(e.GetEndVertex()));
                return Math.Abs(a.X-width)<1e-6 && Math.Abs(b.X-width)<1e-6 &&
                    Math.Abs(Math.Min(a.Y,b.Y)-top)<1e-6 && Math.Max(a.Y,b.Y)>top+1e-6;
            }).ToArray();
            if(hits.Length!=1)throw new InvalidDataException("G58 未找到唯一的开口上侧板边。");
            return hits[0];
        }
    }
}
