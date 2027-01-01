using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // One closed, constant-width arc slot in stock-local XY millimetres.
    // Start to End follows the actual trimmed rails counterclockwise, even
    // across 0 degrees or for a sweep greater than 180 degrees.
    internal sealed class ArcSlotProfile {
        // A three-point angle cannot distinguish a reflex sector without
        // further evidence. Reject it before starting a working drawing.
        internal bool CanMarkSector=>Type==SlotProfile.Kind.Through && Degrees>0 && Degrees<180-1e-6;

        internal sealed class Wall {
            internal readonly Edge[] Lower,Upper;
            internal readonly double Area;
            internal Wall(Edge[] lower,Edge[] upper,double area){
                Lower=lower;Upper=upper;Area=area;
            }
        }
        internal readonly Point Center,Start,End;
        internal readonly double Radius,Width,StartDegrees,Degrees,Depth,Web,Area;
        internal readonly SlotProfile.Kind Type;
        // Retain indices into the original wall list. A seam can split one
        // physical rail or cap into multiple cylindrical faces.
        internal readonly int[] InnerWalls,OuterWalls,StartWalls,EndWalls;
        const double Tol=1e-6;
        static double Length(Point p)=>Math.Sqrt(p.Dot(p));
        static bool Near(Point a,Point b)=>Length(a-b)<Tol;
        static Point Left(Point p)=>new Point(-p.Y,p.X);
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("S20 圆弧槽的内外圆弧、端部相切、加工面或余厚不符。");
        }
        static bool Matches(double actual,double expected)=>Point.Finite(actual) && actual>0 &&
            Point.Finite(expected) && Math.Abs(actual-expected)<=Math.Max(1e-5,expected*1e-7);

        internal ArcSlotProfile(double thickness,double low,double high,double lowerArea,double upperArea,
                                double volume,Wall[] walls){
            Need(Point.Finite(thickness) && low>=0 && high<=thickness && high-low>Tol &&
                (low==0 || high==thickness) && walls!=null && walls.Length>=4);
            Depth=high-low;Web=thickness-Depth;
            Type=low==0 && high==thickness?SlotProfile.Kind.Through:
                low==0?SlotProfile.Kind.RearBlind:SlotProfile.Kind.FrontBlind;
            Need(Type==SlotProfile.Kind.Through || Web>Tol);

            var fragments=new Edge[walls.Length];
            for(int i=0;i<walls.Length;i++){
                var wall=walls[i];
                Need(wall!=null);
                var lower=SlotFragments.JoinTrimmed(wall.Lower);
                Need(lower.Same(SlotFragments.JoinTrimmed(wall.Upper)) &&
                    Matches(wall.Area,Depth*Length(lower.A-lower.Center)*lower.Sweep));
                fragments[i]=lower;
            }
            double R(Edge e)=>Length(e.A-e.Center);
            var groups=new List<int[]>();
            var arcs=new List<Edge>();
            var remaining=Enumerable.Range(0,walls.Length).ToList();
            while(remaining.Count>0){
                var first=fragments[remaining[0]];
                var ids=remaining.Where(i=>Near(first.Center,fragments[i].Center) &&
                    Math.Abs(R(first)-R(fragments[i]))<Tol).ToArray();
                Need(ids.Length>0 && groups.Count<4);
                groups.Add(ids);
                arcs.Add(SlotFragments.JoinTrimmed(ids.Select(i=>fragments[i]).ToArray()));
                foreach(int i in ids)remaining.Remove(i);
            }
            Need(arcs.Count==4);
            var rails=Enumerable.Range(0,4).Where(i=>arcs.Count(e=>Near(e.Center,arcs[i].Center))==2)
                .OrderBy(i=>R(arcs[i])).ToArray();
            Need(rails.Length==2);
            var inner=arcs[rails[0]];var outer=arcs[rails[1]];
            InnerWalls=groups[rails[0]];OuterWalls=groups[rails[1]];
            Center=outer.Center;
            Radius=(R(outer)+R(inner))/2;Width=R(outer)-R(inner);
            Need(Width>2*Tol && R(inner)>Tol);
            // Midpoints on both rails must agree in direction. This rejects
            // complementary arcs with the same pair of end radii.
            Point AtRadius(Point p,double r)=>Center+(p-Center)*(r/R(outer));
            Need(inner.Same(new Edge(AtRadius(outer.A,R(inner)),AtRadius(outer.B,R(inner)),
                Center,outer.Sweep,AtRadius(outer.Mid,R(inner)))));
            bool ccw=Left(outer.A-Center).Dot(outer.Mid-Center)>0;
            Start=AtRadius(ccw?outer.A:outer.B,Radius);
            End=AtRadius(ccw?outer.B:outer.A,Radius);
            Degrees=outer.Sweep*180/Math.PI;
            StartDegrees=(Math.Atan2(Start.Y-Center.Y,Start.X-Center.X)*180/Math.PI+360)%360;
            Need(outer.Sweep<=Math.PI || Length(End-Start)>Width+Tol);
            int[] Cap(Point c,int sign){
                var offset=(c-Center)*(Width/(2*Radius));
                var expected=new Edge(c-offset,c+offset,c,Math.PI,c+Left(offset)*sign);
                var ids=Enumerable.Range(0,4).Except(rails).Where(i=>expected.Same(arcs[i])).ToArray();
                Need(ids.Length==1);
                return groups[ids[0]];
            }
            StartWalls=Cap(Start,-1);
            EndWalls=Cap(End,1);
            Need(StartWalls!=EndWalls);
            Area=Radius*outer.Sweep*Width+Math.PI*Width*Width/4;
            Need(Matches(lowerArea,Area) && Matches(upperArea,Area) && Matches(volume,Depth*Area));
        }
    }
}
