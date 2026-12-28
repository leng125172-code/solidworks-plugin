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
            void Cut(int i,int j,double mm,double x){
                var pair=KeywayMarks.SectionPair(section,min[0]*1000,min[1]*1000+p.CutY,min[2]*1000,p.Match,i,j);
                SealMarks.Measure(doc,views,create,section,pair,mm,x,(box.Bottom+box.Top)/2,false);
            }
            int n=p.Sites.Length;
            Cut(0,2+4*n,p.Thickness,box.Left-17-8*((n-1)/2));
            // Each chain starts on stock and uses only visible rims on its own face.
            foreach(bool rear in p.Sites.Select(s=>s.Back).Distinct()){
                var sites=p.Sites.Where(s=>s.Back==rear).ToArray();
                var view=rear?views.Back:views.Main;
                var b=new ViewEnvelope(view);
                double k=view.ScaleDecimal;
                void Mark(Edge first,Edge last,double mm,bool horizontal,double x,double y){
                    var rim=new LayeredRims(view,min,p.EntryZ(rear));
                    SealMarks.Measure(doc,views,create,view,new[]{rim.Straight(first),rim.Straight(last)},mm,p.PaperX(rear,b.Left,b.Right,x),y,false,horizontal);
                }
                if(rear==p.Back){
                    Mark(left,right,p.Length,true,(b.Left+b.Right)/2,b.Bottom-16);
                    Mark(bottom,top,p.Width,false,b.Left-16-8*((n-1)/2),(b.Bottom+b.Top)/2);
                }
                for(int i=0;i<sites.Length;i++){
                    var s=sites[i];
                    bool low=i<(sites.Length+1)/2;
                    int rank=low?i:sites.Length-1-i;
                    double side=low?b.Left-8-8*rank:b.Right+8+8*rank;
                    bool wall=p.Kind=="WALL";
                    double start=i==0?0:sites[i-1].Right;
                    Mark(i==0?left:sites[i-1].X(true),s.X(false),s.Left-start,true,
                        b.Left+(s.Left+start)*k/2,b.Bottom-8);
                    Mark(bottom,s.Y(false),s.Bottom,false,side,b.Bottom+s.Bottom*k/2);
                    if(wall){
                        Mark(s.X(true),right,p.Length-s.Right,true,b.Right-(p.Length-s.Right)*k/2,b.Top+8);
                        Mark(s.Y(true),top,p.Width-s.Top,false,b.Right+8,b.Top-(p.Width-s.Top)*k/2);
                    }else{
                        Mark(s.X(false),s.X(true),s.SpanX,true,b.Left+(s.Left+s.SpanX/2)*k,b.Top+8);
                        Mark(s.Y(false),s.Y(true),s.SpanY,false,side,b.Bottom+(s.Bottom+s.SpanY/2)*k);
                    }
                }
            }
            for(int i=0;i<n;i++){
                bool low=i<(n+1)/2;
                int rank=low?i:n-1-i;
                var depth=p.SectionMark(i);
                Cut(depth.From,depth.To,depth.Value,low && n>1?box.Left-8-8*rank:box.Right+8+8*rank);
            }
            if(create)Apply(doc,views,section,p,min,false);
        }
    }
}
