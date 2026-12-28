using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // An independent, straight extrusion. Do not classify a local pocket or
    // a group of features from a single end silhouette.
    internal static class UndercutReader {
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G41 请核对双端槽的端面、直边、加工方向和附加特征。");
        }
        internal static UndercutProfile Read(IBody2 body){
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            if((faces.Length!=10 && faces.Length!=14) ||
                faces.Any(f=>!((ISurface)f.GetSurface()).IsPlane()))return null;
            var ends=faces.Where(f=>Math.Abs(((double[])f.Normal)[0])>.99999999).ToArray();
            if(ends.Length!=2 || ends.Any(f=>f.GetLoopCount()!=1))return null;
            int count=faces.Length-2;
            if(ends.Any(f=>((object[])f.GetEdges()).Length!=count))return null;
            double Limit(int sign){
                double x=0,y=0,z=0;
                Need(body.GetExtremePoint(sign,0,0,out x,out y,out z));
                return x*1000;
            }
            double x0=Limit(-1),x1=Limit(1);
            Point[] Contour(int sign,double at){
                var face=ends.FirstOrDefault(f=>((double[])f.Normal)[0]*sign>0);
                Need(face!=null);
                var loop=(ILoop2)((object[])face.GetLoops())[0];
                Need(loop.IsOuter());
                var edges=((object[])loop.GetEdges()).Cast<IEdge>().ToArray();
                Point End(object item){
                    Need(item is IVertex);
                    var pt=(double[])((IVertex)item).GetPoint();
                    Need(Math.Abs(pt[0]*1000-at)<1e-5);
                    return new Point(pt[1]*1000,pt[2]*1000);
                }
                Need(edges.Length==count && edges.All(e=>((ICurve)e.GetCurve()).IsLine()));
                var segments=edges.Select(e=>new[]{End(e.GetStartVertex()),End(e.GetEndVertex())}).ToList();
                var result=new Point[count];
                var current=segments[0][0];
                bool Same(Point a,Point b)=>Math.Abs(a.X-b.X)<1e-5 && Math.Abs(a.Y-b.Y)<1e-5;
                for(int i=0;i<count;i++){
                    result[i]=current;
                    var next=segments.Where(s=>s.Any(pt=>Same(current,pt))).ToArray();
                    Need(next.Length==(i==0?2:1));
                    var chosen=next[0];
                    current=Same(current,chosen[0])?chosen[1]:chosen[0];
                    segments.Remove(chosen);
                }
                Need(Same(current,result[0]));
                return result;
            }
            foreach(var wall in faces.Except(ends)){
                Need(Math.Abs(((double[])wall.Normal)[0])<1e-8 && wall.GetLoopCount()==1);
                var edges=((object[])wall.GetEdges()).Cast<IEdge>().ToArray();
                Need(edges.Length==4 && edges.All(e=>((ICurve)e.GetCurve()).IsLine()));
                Need(edges.Count(e=>{
                    var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                    var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                    return Math.Abs(Math.Abs(a[0]-b[0])*1000-(x1-x0))<1e-5 &&
                        Math.Abs(a[1]-b[1])<1e-8 && Math.Abs(a[2]-b[2])<1e-8;
                })==2);
            }
            var mass=(double[])body.GetMassProperties(1);
            Need(mass!=null && mass.Length>=4);
            return new UndercutProfile(x0,x1,Contour(-1,x0),Contour(1,x1),mass[3]*1e9);
        }
    }
}
