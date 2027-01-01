using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Model XY, clockwise from top left. Keep the original arc with each
    // radius so even repeated values can be dimensioned independently.
    internal sealed class WindowCorners {
        internal readonly double Left,Right,Bottom,Top,Area;
        internal readonly double[] Radii=new double[4];
        internal readonly Edge[] Arcs=new Edge[4];
        internal readonly bool Uniform;
        const double Tol=1e-6;

        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("W14 矩形窗四边、切点或逐角半径不明确，请核对轮廓。");
        }
        // A blind pocket may cross the seam of one or more cylindrical faces.
        // Each input wall has already passed both rim and swept area checks.
        internal static Edge[] JoinWalls(Edge[] walls){
            Require(walls!=null);
            var edges=walls.Where(e=>e.Sweep==0).ToList();
            Require(edges.Count==4);
            var arcs=walls.Where(e=>e.Sweep!=0).ToList();
            double Radius(Edge e){
                var d=e.A-e.Center;
                return Math.Sqrt(d.Dot(d));
            }
            while(arcs.Count>0){
                Require(edges.Count<8);
                var first=arcs[0];
                bool SameCircle(Edge e){
                    var d=e.Center-first.Center;
                    return d.Dot(d)<Tol*Tol && Math.Abs(Radius(e)-Radius(first))<Tol;
                }
                var pieces=arcs.Where(SameCircle).ToArray();
                Require(pieces.Length>0 && pieces.All(e=>e.Sweep>0 && e.Sweep<=Math.PI/2+1e-7));
                var corner=SlotFragments.Join(pieces);
                Require(Math.Abs(corner.Sweep-Math.PI/2)<1e-7 &&
                    Math.Abs(pieces.Sum(e=>e.Sweep)-corner.Sweep)<1e-7);
                edges.Add(corner);
                arcs.RemoveAll(SameCircle);
            }
            var boundary=edges.ToArray();
            // Four isolated quarter-circles are insufficient without tangent rails.
            _=new WindowCorners(boundary);
            return boundary;
        }
        internal WindowCorners(Edge[] edges){
            Require(edges!=null && edges.Length==8);
            var lines=edges.Where(e=>e.Sweep==0).ToArray();
            var arcs=edges.Where(e=>e.Sweep!=0).ToArray();
            Require(lines.Length==4 && arcs.All(e=>Math.Abs(e.Sweep-Math.PI/2)<1e-7));
            var horizontal=lines.Where(e=>Math.Abs(e.A.Y-e.B.Y)<=Tol && Math.Abs(e.A.X-e.B.X)>Tol)
                .OrderBy(e=>e.A.Y).ToArray();
            var vertical=lines.Where(e=>Math.Abs(e.A.X-e.B.X)<=Tol && Math.Abs(e.A.Y-e.B.Y)>Tol)
                .OrderBy(e=>e.A.X).ToArray();
            Require(horizontal.Length==2 && vertical.Length==2);
            Left=vertical[0].A.X;Right=vertical[1].A.X;
            Bottom=horizontal[0].A.Y;Top=horizontal[1].A.Y;
            double width=Right-Left,height=Top-Bottom;
            Require(width>Tol && height>Tol && Point.Finite(width*height));

            // Each corner must join the nearest ends of its two trim lines.
            // Inferring quadrants by centre would fail for a large fillet.
            var used=new bool[4];
            for(int i=0;i<4;i++){
                int sx=i==0 || i==3?-1:1,sy=i<2?1:-1;
                var h=horizontal[sy>0?1:0];
                var v=vertical[sx>0?1:0];
                var a=sx*(h.A.X-h.B.X)>0?h.A:h.B;
                var b=sy*(v.A.Y-v.B.Y)>0?v.A:v.B;
                double r=sx*(b.X-a.X);
                Require(r>Tol && r<Math.Min(width,height) && Math.Abs(sy*(a.Y-b.Y)-r)<=Tol);
                var center=new Point(a.X,b.Y);
                var mid=center+new Point(sx,sy)*(r/Math.Sqrt(2));
                var expected=new Edge(a,b,center,Math.PI/2,mid);
                Require(arcs.Count(expected.Same)==1);
                int index=Array.FindIndex(arcs,expected.Same);
                Require(!used[index]);
                used[index]=true;
                Arcs[i]=arcs[index];
                Radii[i]=r;
            }
            Uniform=Radii.Max()-Radii.Min()<=Tol;
            Area=width*height-(1-Math.PI/4)*Radii.Sum(r=>r*r);
            Require(Point.Finite(Area) && Area>0);
        }
    }
}
