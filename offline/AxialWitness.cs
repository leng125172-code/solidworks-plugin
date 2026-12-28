using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Resolve a reference only after the complete material boundary passed
    // LayeredHatchCheck. The pilot junction and apex use different stock faces.
    internal sealed class AxialWitness {
        internal readonly int VertexRim,StockRim;
        internal readonly Point Vertex;
        internal readonly double Stock;
        internal readonly bool Sink;
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
        internal bool At(Point p)=>Near(p.X,Vertex.X) && Near(p.Y,Vertex.Y);

        internal AxialWitness(LayeredSections cut,int id,double thickness,Point[][] rims){
            void Need(bool ok){
                if(!ok)throw new InvalidDataException($"H35 第 {id+1} 孔的轴剖顶点或板面边不唯一。");
            }
            var slopes=cut.Voids.Where(b=>b.Site==~id && !Near(b.Left,b.TopLeft)).ToArray();
            if(StepWitness.IsShoulder(cut,id))
                slopes=slopes.Where(b=>Near(b.Left,b.Right) || Near(b.TopLeft,b.TopRight)).ToArray();
            Need(slopes.Length==1);
            var band=slopes[0];
            bool front=band.TopLeft<band.Left;
            Sink=!Near(band.Left,band.Right) && !Near(band.TopLeft,band.TopRight);
            // Pick the junction closer to a free end, on the same side as the stock edge.
            bool right=band.Left+band.Right>cut.Length;
            double x=front?(right?band.Right:band.Left):(right?band.TopRight:band.TopLeft);
            double z=front?band.Low:band.High;
            Vertex=new Point(x,z);
            Stock=front==Sink?thickness:0;
            Need(z>1e-5 && z<thickness-1e-5);
            var indices=Enumerable.Range(0,rims.Length).ToArray();
            var tips=indices.Where(i=>rims[i].Any(At)).ToArray();
            Need(tips.Length==2 && tips.All(i=>rims[i].Count(At)==1));
            double mouth=front?(right?band.TopRight:band.TopLeft):(right?band.Right:band.Left);
            if(Sink){
                Need(tips.Any(i=>rims[i].Any(p=>Near(p.X,x) && Near(p.Y,thickness-Stock))) &&
                    tips.Any(i=>rims[i].Any(p=>Near(p.X,mouth) && Near(p.Y,Stock))));
            }else{
                Need(tips.Any(i=>rims[i].Any(p=>p.X<x-1e-5)) &&
                    tips.Any(i=>rims[i].Any(p=>p.X>x+1e-5)));
            }
            var stock=indices.Where(i=>rims[i].All(p=>Near(p.Y,Stock)) && (Sink?
                rims[i].Any(p=>Near(p.X,mouth)) && rims[i].Any(p=>right?p.X>mouth+1e-5:p.X<mouth-1e-5):
                rims[i].Min(p=>p.X)<x-1e-5 && rims[i].Max(p=>p.X)>x+1e-5)).ToArray();
            Need(stock.Length==1);
            VertexRim=tips[0];StockRim=stock[0];
        }
    }
}
