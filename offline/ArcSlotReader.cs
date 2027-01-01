using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Read only a single removed solid from the temporary stock difference.
    // All SW coordinates and stock bounds arrive in metres.
    internal static class ArcSlotReader {
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("S21 圆弧槽切除体不完整、触及板边或含有非直立圆柱面。");
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        static double[] Pos(object vertex){
            var p=(vertex as IVertex)?.GetPoint() as double[];
            Need(p!=null && p.Length>=3 && p.Take(3).All(Point.Finite));
            return p;
        }
        static ArcSlotRoute.Circle Circle(double[] data,double[] min){
            Need(data!=null && data.Length>=7 && data.Take(7).All(Point.Finite));
            return new ArcSlotRoute.Circle(new Point((data[0]-min[0])*1000,(data[1]-min[1])*1000),data[6]*1000);
        }
        // Use the same trimmed-edge test on temporary solid rims and on
        // drawing entities. The edge API uses metres; all tolerances here are mm.
        internal static Edge Segment(IEdge edge,double[] a,double[] b,double[] circle,double[] min){
            Need(circle!=null && circle.Length>=7 && circle.Take(7).All(Point.Finite) &&
                WindowContour.AxialCylinder(circle) && Near((a[2]-circle[2])*1000,0) && Near((b[2]-a[2])*1000,0));
            Point XY(double[] p)=>new Point((p[0]-min[0])*1000,(p[1]-min[1])*1000);
            return SlotFragments.BoundedArc(XY(a),XY(b),XY(circle),circle[6]*1000,q=>{
                double x=q.X*.001+min[0],y=q.Y*.001+min[1],z=circle[2];
                var hit=edge.GetClosestPointOn(x,y,z) as double[];
                Need(hit!=null && hit.Length>=3 && hit.Take(3).All(Point.Finite));
                double dx=hit[0]-x,dy=hit[1]-y,dz=hit[2]-z;
                return Math.Sqrt(dx*dx+dy*dy+dz*dz)*1000;
            });
        }
        internal static void Observe(ArcSlotRoute route,bool back,ICurve[] arcs,double[] min){
            route.Observe(back,arcs.Select(c=>Circle((double[])c.CircleParams,min)).ToArray());
        }
        // Run only after a trimmed arc mouth was seen on the model. This pass
        // precedes LayeredBoreReader, whose coaxial-hole constraints reject
        // the four cylindrical walls of an arc slot as a malformed bore.
        internal static ArcSlotProfile[] ReadCuts(ArcSlotRoute route,IBody2[] solids,double[] min,double[] size){
            var slots=new List<ArcSlotProfile>();
            foreach(var cut in solids){
                var surfaces=((object[])cut.GetFaces()).Cast<IFace2>().Select(f=>(ISurface)f.GetSurface()).ToArray();
                var walls=surfaces.Where(s=>s.IsCylinder()).Select(s=>Circle((double[])s.CylinderParams,min)).ToArray();
                if(ArcSlotRoute.Candidate(walls))slots.Add(Read(cut,min,size));
            }
            return route.Match(slots);
        }
        internal static ArcSlotProfile Read(IBody2 cut,double[] min,double[] size){
            Need(cut!=null && cut.IsTemporaryBody() && min!=null && min.Length==3 &&
                min.All(Point.Finite) && size!=null && size.Length==3 &&
                size.All(x=>Point.Finite(x) && x>0));
            var lo=LayeredReader.Bounds(cut,-1);var hi=LayeredReader.Bounds(cut,1);
            for(int k=0;k<2;k++)
                Need((lo[k]-min[k])*1000>1e-6 && (min[k]+size[k]-hi[k])*1000>1e-6);
            double Z(double[] p)=>(p[2]-min[2])*1000;
            Point XY(double[] p)=>new Point((p[0]-min[0])*1000,(p[1]-min[1])*1000);
            double thickness=size[2]*1000;
            double low=Near(Z(lo),0)?0:Z(lo),high=Near(Z(hi),thickness)?thickness:Z(hi);
            double? lowerArea=null,upperArea=null;
            var raw=cut.GetFaces() as object[];
            Need(raw!=null && raw.Length>=6 && high-low>1e-6);
            var walls=new List<ArcSlotProfile.Wall>();
            foreach(var item in raw){
                var face=item as IFace2;
                Need(face!=null && face.GetLoopCount()==1);
                var surface=face.GetSurface() as ISurface;
                var edges=face.GetEdges() as object[];
                Need(surface!=null && edges!=null && edges.Length>=4);
                if(surface.IsPlane()){
                    var normal=face.Normal as double[];
                    Need(normal!=null && normal.Length>=3 && Near(Math.Abs(normal[2]),1));
                    double z=Z(Pos(((IEdge)edges[0]).GetStartVertex()));
                    if(Near(z,low)){
                        Need(!lowerArea.HasValue);
                        lowerArea=face.GetArea()*1e6;
                    }else{
                        Need(Near(z,high) && !upperArea.HasValue);
                        upperArea=face.GetArea()*1e6;
                    }
                    continue;
                }
                Need(surface.IsCylinder());
                var cylinder=surface.CylinderParams as double[];
                Need(cylinder!=null && cylinder.Length>=7 && WindowContour.AxialCylinder(cylinder));
                var bottom=new List<Edge>();var top=new List<Edge>();
                int vertical=0;
                foreach(IEdge edge in edges){
                    var curve=edge.GetCurve() as ICurve;
                    var a=Pos(edge.GetStartVertex());var b=Pos(edge.GetEndVertex());
                    Need(curve!=null);
                    if(curve.IsLine()){
                        Need(Near(XY(a).X,XY(b).X) && Near(XY(a).Y,XY(b).Y) &&
                             Near(Math.Min(Z(a),Z(b)),low) && Near(Math.Max(Z(a),Z(b)),high));
                        vertical++;
                        continue;
                    }
                    Need(curve.IsCircle());
                    var circle=curve.CircleParams as double[];
                    Need(circle!=null && circle.Length>=7 && Near(Math.Abs(circle[5]),1) &&
                        Near(XY(circle).X,XY(cylinder).X) && Near(XY(circle).Y,XY(cylinder).Y) &&
                        Near(circle[6]*1000,cylinder[6]*1000) && Near(Z(a),Z(b)) &&
                        (Near(Z(a),low)||Near(Z(a),high)));
                    (Near(Z(a),low)?bottom:top).Add(Segment(edge,a,b,circle,min));
                }
                Need(vertical==2);
                walls.Add(new ArcSlotProfile.Wall(bottom.ToArray(),top.ToArray(),face.GetArea()*1e6));
            }
            var mass=cut.GetMassProperties(1) as double[];
            Need(lowerArea.HasValue && upperArea.HasValue && mass!=null && mass.Length>=4);
            return new ArcSlotProfile(thickness,low,high,lowerArea.Value,upperArea.Value,mass[3]*1e9,walls.ToArray());
        }
    }
}
