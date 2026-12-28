using System;
using System.IO;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class ReliefMarks {
        internal static void Apply(ISldWorks app,IModelDoc2 doc,PlateViews views,IView cut,ReliefProfile p,
            double[] min,SheetZones zones,double gap,bool create){
            var view=views.Main;
            var b=new ViewEnvelope(view);
            var a=new Point(0,0);var right=new Point(p.Length,0);
            var top=new Point(0,p.Width);var far=new Point(p.Length,p.Width);
            var leftEdge=new Edge(a,top);var bottomEdge=new Edge(a,right);
            LayeredRims Rims()=>new LayeredRims(view,min,p.Thickness);
            void Mark(Edge first,Edge last,double mm,bool horizontal,double x,double y){
                var rim=Rims();
                SealMarks.Measure(doc,views,create,view,new[]{rim.Straight(first),rim.Straight(last)},mm,x,y,false,horizontal);
            }
            double cx=(b.Left+b.Right)/2,cy=(b.Bottom+b.Top)/2,k=view.ScaleDecimal;
            Mark(leftEdge,new Edge(right,far),p.Length,true,cx,b.Bottom-16);
            Mark(bottomEdge,new Edge(top,far),p.Width,false,b.Left-16,cy);
            Mark(leftEdge,p.Rims[0],p.Left,true,b.Left+p.Left*k/2,b.Bottom-8);
            Mark(bottomEdge,p.Rims[2],p.Bottom,false,b.Left-8,b.Bottom+p.Bottom*k/2);
            Mark(p.Rims[0],p.Rims[1],p.SpanX,true,b.Left+(p.Left+p.SpanX/2)*k,b.Top+8);
            Mark(p.Rims[2],p.Rims[3],p.SpanY,false,b.Right+8,b.Bottom+(p.Bottom+p.SpanY/2)*k);
            var box=new ViewEnvelope(cut);
            IEdge[] Pair(int i,int j)=>KeywayMarks.SectionPair(cut,min[0]*1000,min[1]*1000+p.Bottom+p.SpanY/2,
                min[2]*1000,p.Match,i,j);
            SealMarks.Measure(doc,views,create,cut,Pair(0,6),p.Thickness,box.Left-10,(box.Bottom+box.Top)/2,false);
            SealMarks.Measure(doc,views,create,cut,Pair(2,4),p.Depth,box.Right+10,(box.Bottom+box.Top)/2,false);
            if(!LayeredNativeRadius.Apply(app,doc,views,new LayeredRadius(p),Rims(),min,create,zones,gap))
                throw new InvalidDataException("J31 四角半径标注无法安全放入腔内，请调整比例。");
            if(create)Apply(app,doc,views,cut,p,min,zones,gap,false);
        }
    }
}
