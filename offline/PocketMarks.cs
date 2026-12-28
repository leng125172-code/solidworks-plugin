using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class PocketMarks {
        internal static void Apply(IModelDoc2 doc,PlateViews views,IView section,PocketProfile p,double[] min,bool create){
            var box=new ViewEnvelope(section);
            var left=new Edge(new Point(0,0),new Point(0,p.Width));
            var right=new Edge(new Point(p.Length,0),new Point(p.Length,p.Width));
            var bottom=new Edge(new Point(0,0),new Point(p.Length,0));
            var top=new Edge(new Point(0,p.Width),new Point(p.Length,p.Width));
            int n=p.Sites.Length;
            bool vertical=p.Vertical;
            var m=(double[])section.ModelToViewTransform.ArrayData;
            void Cut(int i,int j,double mm,bool low,double distance){
                var pair=KeywayMarks.SectionPair(section,min[vertical?1:0]*1000,
                    min[vertical?0:1]*1000+p.CutAt,min[2]*1000,p.Match,i,j,vertical,4+4*n);
                bool before=low==(m[vertical?4:0]>0);
                double x=vertical?(box.Left+box.Right)/2:before?box.Left-distance:box.Right+distance;
                double y=!vertical?(box.Bottom+box.Top)/2:before?box.Bottom-distance:box.Top+distance;
                SealMarks.Measure(doc,views,create,section,pair,mm,x,y,false,vertical);
            }
            Cut(0,2+4*n,p.Thickness,true,17+8*((n-1)/2));
            // Use local sheet coordinates along/across the row. Back views
            // reverse only model X, even when the row runs along model Y.
            foreach(bool rear in p.Sites.Select(s=>s.Back).Distinct()){
                var sites=p.Sites.Where(s=>s.Back==rear).ToArray();
                var view=rear?views.Back:views.Main;
                var b=new ViewEnvelope(view);
                double k=view.ScaleDecimal;
                double run=p.Run*k,cross=(vertical?p.Length:p.Width)*k;
                Edge datum=vertical?bottom:left,baseEdge=vertical?left:bottom;
                void Mark(Edge first,Edge last,double mm,bool along,double u,double v){
                    var rim=new LayeredRims(view,min,p.EntryZ(rear));
                    var pt=p.Placement(rear,b.Left,b.Right,b.Bottom,u,v);
                    SealMarks.Measure(doc,views,create,view,new[]{rim.Straight(first),rim.Straight(last)},
                        mm,pt.X,pt.Y,false,along!=vertical);
                }
                if(rear==p.Back){
                    Mark(datum,vertical?top:right,p.Run,true,run/2,-16);
                    Mark(baseEdge,vertical?right:top,vertical?p.Length:p.Width,false,-16-8*((n-1)/2),cross/2);
                }
                for(int i=0;i<sites.Length;i++){
                    var s=sites[i];
                    bool low=i<(sites.Length+1)/2;
                    int rank=low?i:sites.Length-1-i;
                    double side=low?-8-8*rank:run+8+8*rank;
                    double start=i==0?0:p.End(sites[i-1]);
                    Mark(i==0?datum:p.RunEdge(sites[i-1],true),p.RunEdge(s,false),p.Start(s)-start,true,
                        (p.Start(s)+start)*k/2,-8);
                    Mark(baseEdge,p.AcrossEdge(s,false),p.Across(s),false,side,p.Across(s)*k/2);
                    if(p.Kind=="WALL"){
                        Mark(s.X(true),right,p.Length-s.Right,true,run-(p.Length-s.Right)*k/2,cross+8);
                        Mark(s.Y(true),top,p.Width-s.Top,false,run+8,cross-(p.Width-s.Top)*k/2);
                    }else{
                        Mark(p.RunEdge(s,false),p.RunEdge(s,true),p.End(s)-p.Start(s),true,
                            (p.Start(s)+p.End(s))*k/2,cross+8);
                        Mark(p.AcrossEdge(s,false),p.AcrossEdge(s,true),p.Span(s),false,side,
                            (p.Across(s)+p.Span(s)/2)*k);
                    }
                }
            }
            for(int i=0;i<n;i++){
                bool low=i<(n+1)/2;
                int rank=low?i:n-1-i;
                var depth=p.SectionMark(i);
                Cut(depth.From,depth.To,depth.Value,low && n>1,8+8*rank);
            }
            if(create)Apply(doc,views,section,p,min,false);
        }
    }
}
