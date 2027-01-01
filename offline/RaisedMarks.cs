using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class RaisedMarks {
        static bool Near(double x,double y)=>Math.Abs(x-y)<1e-5;
        internal static void Apply(IModelDoc2 doc,PlateViews views,IView cut,RaisedProfile p,double[] min,bool create){
            var main=views.Main;
            var b=new ViewEnvelope(main);
            var box=new ViewEnvelope(cut);
            var m=(double[])cut.ModelToViewTransform.ArrayData;
            if(!Near(Math.Abs(m[4]),1) || !Near(Math.Abs(m[6]),1))
                throw new InvalidDataException("J41 请核对凸起剖面的宽度与高度方向。");
            double Y(double y)=>m[10]*1000+m[4]*(min[1]*1000+y)*m[12];
            double Z(double z)=>m[9]*1000+m[6]*(min[2]*1000+z)*m[12];
            double land=p.Low?p.End:0;
            var rim=new LayeredRims(main,min,p.Thickness);
            IEdge End(double x)=>rim.Straight(new Edge(new Point(x,land),new Point(x,p.Low || p.Boss?p.Width:p.Start)));
            SealMarks.Measure(doc,views,create,main,new[]{End(0),End(p.Length)},p.Length,
                (b.Left+b.Right)/2,b.Bottom-15,false,true);
            if(p.Boss){
                IEdge Circle(){
                    var hits=((object[])main.GetVisibleEntities2(main.RootDrawingComponent.Component,
                        (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().Where(e=>{
                        var curve=(ICurve)e.GetCurve();
                        if(!curve.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                        var c=(double[])curve.CircleParams;
                        return Near(Math.Abs(c[5]),1) && Near(c[6]*2000,p.Span) && Near((c[0]-min[0])*1000,p.X) &&
                            Near((c[1]-min[1])*1000,p.Y) && Near((c[2]-min[2])*1000,p.Height);
                    }).ToArray();
                    if(hits.Length!=1)throw new InvalidDataException("J41 请核对凸台顶圆。");
                    return hits[0];
                }
                void Locate(int axis,double value,double x,double y){
                    var datum=new LayeredRims(main,min,p.Thickness).Datum(axis);
                    SealMarks.Measure(doc,views,create,main,new[]{datum,Circle()},value,x,y,false,axis==0);
                }
                Locate(0,p.X,b.Left+p.X*main.ScaleDecimal/2,b.Bottom-7);
                Locate(1,p.Y,b.Left-8,b.Bottom+p.Y*main.ScaleDecimal/2);
                SealMarks.Measure(doc,views,create,main,new[]{Circle()},p.Span,b.Right+5,b.Top+6,true);
            }
            void Measure(int i,int j,double value,double x,double y,bool horizontal){
                var pair=KeywayMarks.SectionPair(cut,min[1]*1000,min[0]*1000+p.CutX,min[2]*1000,p.Match,i,j,true);
                Point Paper(int k){
                    var yz=p.SectionMidpoint(k==0?i:j);
                    return new Point(Z(yz.Y),Y(yz.X));
                }
                bool Select(object[] refs)=>SectionWitnessSelection.Select(doc,cut,refs,Paper,
                    (k,actual)=>actual is IEdge edge && ChannelMarks.Same(pair[k],edge));
                SealMarks.Measure(doc,views,create,cut,pair,value,x,y,false,horizontal,Select);
            }
            // YZ polygon walks from the stock minimum along the underside.
            int last=p.Step?5:7,baseEdge=p.Low?2:last-1,roof=p.Step && !p.Low?2:4;
            Measure(1,last,p.Width,Z(0)-m[6]*8,Y(p.Width/2),false);
            Measure(0,baseEdge,p.Thickness,Z(p.Thickness/2),p.Low?box.Top+8:box.Bottom-8,true);
            Measure(baseEdge,roof,p.Rise,Z(p.Thickness+p.Rise/2),p.Low?box.Bottom-8:box.Top+8,true);
            if(!p.Boss){
                double x=Z(p.Height)+m[6]*8;
                Measure(roof-1,roof+1,p.Span,x,Y(p.Start+p.Span/2),false);
                if(!p.Step)Measure(5,7,p.Start,x,Y(p.Start/2),false);
            }
            if(create)Apply(doc,views,cut,p,min,false);
        }
    }
}
