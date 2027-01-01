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
        readonly Edge[] reviewLines;
        Edge Segment(IEdge e)=>new Edge(XY(Pos(e.GetStartVertex())),XY(Pos(e.GetEndVertex())));
        IEdge[] Lines(Func<Edge,bool> test)=>lines.Where((e,i)=>test(reviewLines==null?Segment(e):reviewLines[i])).ToArray();
        Point XY(double[] p)=>new Point((p[0]-origin[0])*1000,(p[1]-origin[1])*1000);
        static double[] Pos(object vertex)=>(double[])((IVertex)vertex).GetPoint();
        static double Length(Point p)=>Math.Sqrt(p.Dot(p));
        internal LayeredRims(IView view,double[] min,double height,bool readOnly=false){
            origin=min;
            bool On(double[] p)=>Math.Abs((p[2]-min[2])*1000-height)<1e-5;
            var edges=((object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,
                (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>()
                .Select(e=>new {Entity=e,A=e.GetStartVertex(),B=e.GetEndVertex()})
                .Where(e=>e.A!=null && e.B!=null)
                .Select(e=>new {e.Entity,A=Pos(e.A),B=Pos(e.B)})
                .Where(e=>On(e.A) && On(e.B))
                .Select(e=>new {e.Entity,e.A,e.B,Curve=(ICurve)e.Entity.GetCurve()}).ToArray();
            var straight=edges.Where(e=>e.Curve.IsLine()).ToArray();
            lines=straight.Select(e=>e.Entity).ToArray();
            if(readOnly)reviewLines=straight.Select(e=>new Edge(XY(e.A),XY(e.B))).ToArray();
            curves=edges.Where(e=>{
                var c=e.Curve;
                if(!c.IsCircle())return false;
                var p=(double[])c.CircleParams;
                return On(p) && Math.Abs(Math.Abs(p[5])-1)<1e-8;
            }).Select(e=>e.Entity).ToArray();
        }

        // Retain the original per-coordinate tolerance of LayeredMarks.Find.
        // This lookup is only valid inside one read-only pass, on this plane.
        internal IEdge Locate(Edge line,bool rear){
            if(reviewLines==null)throw new InvalidOperationException();
            bool At(Point p,Point q)=>Math.Abs(p.X-q.X)<1e-5 && Math.Abs(p.Y-q.Y)<1e-5;
            var hits=Lines(e=>(At(e.A,line.A) && At(e.B,line.B)) || (At(e.A,line.B) && At(e.B,line.A)));
            if(hits.Length!=1)throw new InvalidDataException("G56 无法唯一找到"+(rear?"背面":"正面")+"槽板边。");
            return hits[0];
        }
        internal sealed class ArcRims {
            internal readonly ArcSlotProjection Plan;
            internal readonly IEdge[] Inner,Outer,Start,End;
            internal readonly IVertex InnerStart,OuterStart,OuterEnd,InnerEnd;

            internal ArcRims(ISldWorks app,ArcSlotProfile slot,IEdge[] source,Edge[] segments){
                Plan=new ArcSlotProjection(slot,segments);
                IEdge[] Chain(ArcSlotProjection.Chain chain)=>chain.Pieces.Select(i=>source[i]).ToArray();
                Inner=Chain(Plan.Inner);Outer=Chain(Plan.Outer);Start=Chain(Plan.Start);End=Chain(Plan.End);
                IVertex Vertex((int Index,bool Start) p)=>(IVertex)(p.Start?
                    source[p.Index].GetStartVertex():source[p.Index].GetEndVertex());
                IVertex Contact((int,bool) rail,(int,bool) cap){
                    var a=Vertex(rail);var b=Vertex(cap);
                    if(a==null || b==null || app.IsSame(a,b)!=1)
                        throw new InvalidDataException("S24 圆弧槽相切位置缺少唯一共享顶点。");
                    return a;
                }
                InnerStart=Contact(Plan.Inner.A,Plan.Start.A);
                OuterStart=Contact(Plan.Outer.A,Plan.Start.B);
                InnerEnd=Contact(Plan.Inner.B,Plan.End.A);
                OuterEnd=Contact(Plan.Outer.B,Plan.End.B);
            }
        }
        internal ArcRims ArcSlot(ISldWorks app,ArcSlotProfile slot){
            // Only the dedicated single-slot route can require full rim coverage.
            // Ordinary window/slot checks retain their stricter quarter-turn rules.
            var segments=curves.Select(e=>ArcSlotReader.Segment(e,Pos(e.GetStartVertex()),
                Pos(e.GetEndVertex()),(double[])((ICurve)e.GetCurve()).CircleParams,origin)).ToArray();
            return new ArcRims(app,slot,curves,segments);
        }
        internal IEdge[] Arc(Edge expected,bool tipOnly=false){
            var pieces=curves.Where(e=>{
                var p=(double[])((ICurve)e.GetCurve()).CircleParams;
                return Length(XY(p)-expected.Center)<1e-6 &&
                    Math.Abs(p[6]*1000-Length(expected.A-expected.Center))<1e-6;
            }).Select(e=>{
                var c=(ICurve)e.GetCurve();
                // Coordinates and depth must use the same bounded arc as the
                // removed solid. A full circle also contains the opposite tip.
                return new {Entity=e,Trim=ArcSlotReader.Segment(e,Pos(e.GetStartVertex()),
                    Pos(e.GetEndVertex()),(double[])c.CircleParams,origin)};
            }).ToArray();
            if(!expected.Same(SlotFragments.Join(pieces.Select(p=>p.Trim).ToArray(),expected.Sweep>Math.PI)))
                throw new InvalidDataException("G58 槽端可见弧与开口不符。");
            if(tipOnly){
                pieces=pieces.Where(p=>EdgeNotch.CarriesTip(p.Trim,expected.Mid)).ToArray();
                if(pieces.Length==0)throw new InvalidDataException("G58 开口槽最远切点不在可见端弧上。");
            }
            return pieces.OrderBy(p=>Length(p.Trim.Mid-expected.Mid)).ThenBy(p=>p.Trim.Mid.Y)
                .ThenBy(p=>p.Trim.Mid.X).Select(p=>p.Entity).ToArray();
        }
        internal IEdge Straight(Edge expected){
            var hits=Lines(expected.Same);
            if(hits.Length!=1)throw new InvalidDataException("J31 清角腔口直边或毛坯边缺失、重复。");
            return hits[0];
        }
        internal IEdge Datum(int axis,double at=0){
            // Interrupted edges can carry the overall width and height only
            // when they start at a verified corner on the actual stock line.
            var hits=Lines(e=>EdgeNotch.Corner(e,axis,at));
            if(hits.Length!=1)throw new InvalidDataException("G59 无法唯一确认毛坯角点处的基准边。");
            return hits[0];
        }
        internal IEdge Lip(LayeredLengths.Span span){
            var hits=Lines(span.Supports);
            if(hits.Length!=1)throw new InvalidDataException("G58 未找到唯一的开口相邻板边。");
            return hits[0];
        }
    }
}
