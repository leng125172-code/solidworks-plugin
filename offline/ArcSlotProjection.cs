using System;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Map the four actual visible arcs to the measured centre line. Indices
    // belong to the current drawing view, never to the temporary cut body.
    internal sealed class ArcSlotProjection {
        internal sealed class Chain {
            internal readonly int[] Pieces;
            internal readonly (int Index,bool Start) A,B;
            internal Chain(Edge expected,Edge[] segments){
                bool SameCircle(Edge e)=>Near(e.Center,expected.Center) &&
                    Math.Abs(Length(e.A-e.Center)-Length(expected.A-expected.Center))<1e-6;
                Pieces=Enumerable.Range(0,segments.Length).Where(i=>SameCircle(segments[i]))
                    .OrderBy(i=>Length(expected.Mid-segments[i].Mid)).ThenBy(i=>segments[i].Mid.Y)
                    .ThenBy(i=>segments[i].Mid.X).ToArray();
                Require(Pieces.Length>0 && expected.Same(SlotFragments.JoinTrimmed(Pieces.Select(i=>segments[i]).ToArray())));
                (int,bool) End(Point target){
                    var hits=Pieces.Where(i=>Near(segments[i].A,target) || Near(segments[i].B,target)).ToArray();
                    Require(hits.Length==1);
                    return (hits[0],Near(segments[hits[0]].A,target));
                }
                A=End(expected.A);B=End(expected.B);
            }
        }
        internal readonly Chain Inner,Outer,Start,End;
        internal readonly Point Bisector;
        internal readonly int PhaseAxis;
        static double Length(Point v)=>Math.Sqrt(v.Dot(v));
        static bool Near(Point a,Point b)=>Length(a-b)<1e-6;
        static Point Left(Point v)=>new Point(-v.Y,v.X);
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("S24 圆弧槽的投影弧、接点或方向与实体不符。");
        }
        internal ArcSlotProjection(ArcSlotProfile slot,Edge[] segments){
            Require(slot!=null && segments!=null && segments.Length>=4);
            var c=slot.Center;
            var u=(slot.Start-c)*(1/slot.Radius);
            var v=(slot.End-c)*(1/slot.Radius);
            double sweep=slot.Degrees*Math.PI/180,half=slot.Width/2;
            Bisector=u*Math.Cos(sweep/2)+Left(u)*Math.Sin(sweep/2);
            Edge Rail(double r)=>new Edge(c+u*r,c+v*r,c,sweep,c+Bisector*r);
            Inner=new Chain(Rail(slot.Radius-half),segments);
            Outer=new Chain(Rail(slot.Radius+half),segments);
            Start=new Chain(new Edge(slot.Start-u*half,slot.Start+u*half,slot.Start,Math.PI,slot.Start-Left(u)*half),segments);
            End=new Chain(new Edge(slot.End-v*half,slot.End+v*half,slot.End,Math.PI,slot.End+Left(v)*half),segments);
            var used=new[]{Inner,Outer,Start,End}.SelectMany(chain=>chain.Pieces).ToArray();
            Require(used.Length==segments.Length && used.Distinct().Count()==segments.Length);
            // One end ordinate fixes the phase in addition to the centre,
            // radius and included angle. Prefer the less radial projection.
            PhaseAxis=Math.Abs(u.Y)<1e-6?0:Math.Abs(u.X)<1e-6?1:Math.Abs(u.X)<Math.Abs(u.Y)?0:1;
        }
        // Front drawing reference points are model XY in metres, projected
        // onto z=0. An equal angle about a different point is insufficient.
        internal static bool AnglePoints(double[][] points,double[] start,double[] end,double[] circle){
            if(points==null || points.Length!=3 || circle==null || circle.Length!=7)return false;
            var model=new[]{start,end,circle};
            for(int i=0;i<3;i++){
                var p=points[i];var q=model[i];
                if(p==null || p.Length!=3 || !p.All(Point.Finite) ||
                    q==null || q.Length<3 || !q.All(Point.Finite) ||
                    Math.Abs(p[0]-q[0])>=1e-8 || Math.Abs(p[1]-q[1])>=1e-8 || Math.Abs(p[2])>=1e-8)return false;
            }
            return true;
        }
        // The two native witness points must actually span the trimmed
        // concentric rails, not their uncut continuation or a cap diameter.
        internal static bool WidthPoints(ArcSlotProfile slot,double[] origin,double[][] points){
            if(slot==null || !slot.CanMarkSector || origin==null || origin.Length<2 ||
                !Point.Finite(origin[0]) || !Point.Finite(origin[1]) || points==null ||
                points.Length!=3 || points.Any(p=>p==null || p.Length!=3 || !p.All(Point.Finite) ||
                    Math.Abs(p[2])>=1e-8) || points[2].Any(x=>Math.Abs(x)>=1e-8))return false;
            Point Delta(double[] p)=>new Point((p[0]-origin[0])*1000,(p[1]-origin[1])*1000)-slot.Center;
            var a=Delta(points[0]);var b=Delta(points[1]);
            var inner=slot.Radius-slot.Width/2;var outer=slot.Radius+slot.Width/2;
            if(!(inner>0 && Math.Abs(Length(a)-inner)<1e-5 && Math.Abs(Length(b)-outer)<1e-5 &&
                Length(a*(outer/inner)-b)<1e-5))return false;
            double Cross(Point x,Point y)=>x.X*y.Y-x.Y*y.X;
            return Cross(slot.Start-slot.Center,a)>=-1e-6 && Cross(a,slot.End-slot.Center)>=-1e-6;
        }
        internal static string RadiusKey(string label)=>"ArcSlotRadius|"+label;
        internal static bool RadiusText(string[] parts,double metres){
            if(parts==null || parts.Length==0 || parts.Length>2 || parts.Any(string.IsNullOrWhiteSpace))return false;
            if(parts.Length==2 && parts[0].Trim()!="R")return false;
            string text=string.Concat(parts).Trim();
            return text.StartsWith("R",StringComparison.Ordinal) && NominalText.Matches(text.Substring(1),metres);
        }
    }
}
