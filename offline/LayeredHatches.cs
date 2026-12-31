using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

namespace SWOffline.Layout {
    internal static class LayeredHatches {
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G65 剖视填充、平面或闭合边界无法读取。");
        }
        internal sealed class Rim {
            internal readonly IEdge Entity;
            internal readonly Point[] Ends;
            internal Rim(IEdge entity,Point a,Point b){Entity=entity;Ends=new[]{a,b};}
        }
        internal static Rim[] Verify(IView view,LayeredSections cut,double thickness,double[] origin){
            var rims=new List<Rim>();
            Point Vertex(object vertex)=>LayeredCutCheck.Local(cut,(double[])((IVertex)vertex).GetPoint(),origin);
            bool Same(Point a,Point b)=>(a-b).Dot(a-b)<1e-12;
            Point[] Loop(ILoop2 loop){
                var edges=loop.GetEdges() as object[];
                Need(edges!=null && edges.Length>=3);
                var links=edges.Cast<IEdge>().Select(e=>{
                    Need(((ICurve)e.GetCurve()).IsLine());
                    var start=e.GetStartVertex();var end=e.GetEndVertex();
                    Need(start!=null && end!=null);
                    var a=Vertex(start);var b=Vertex(end);
                    rims.Add(new Rim(e,a,b));
                    return new {A=a,B=b};
                }).ToList();
                var chain=new List<Point>{links[0].A};
                var next=links[0].B;
                links.RemoveAt(0);
                while(links.Count>0){
                    Need(!Same(next,chain[0]));
                    chain.Add(next);
                    var hits=links.Where(e=>Same(e.A,next) || Same(e.B,next)).ToArray();
                    Need(hits.Length==1);
                    var hit=hits[0];links.Remove(hit);
                    next=Same(hit.A,next)?hit.B:hit.A;
                }
                Need(Same(next,chain[0]));
                return chain.ToArray();
            }
            Face Read(object item){
                var face=((IFaceHatch)item).Face as IFace2;
                Need(face!=null && ((ISurface)face.GetSurface()).IsPlane());
                var loops=((object[])face.GetLoops()).Cast<ILoop2>().ToArray();
                Need(loops.Length==face.GetLoopCount() && loops.Count(l=>l.IsOuter())==1);
                return new Face(face.GetArea()*1e6,loops.OrderByDescending(l=>l.IsOuter()).Select(Loop).ToArray());
            }
            var hatches=view.GetFaceHatches() as object[];
            Need(hatches!=null && hatches.Length==cut.Faces && view.GetFaceHatchCount()==cut.Faces);
            LayeredHatchCheck.Check(cut,thickness,hatches.Select(Read).ToArray());
            return rims.ToArray();
        }
    }
}
