using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal sealed class DetailIndex {
        internal readonly string Label;
        readonly Point center;
        readonly double radius;
        internal DetailIndex(string label,Point center,double radius){
            if(string.IsNullOrWhiteSpace(label) || !Point.Finite(radius) || radius<=0)
                throw new InvalidDataException("J18 索引圆无效。");
            Label=label;
            this.center=center;
            this.radius=radius;
        }
        // A point rectangle gives exact distance to rotated text, even at the corners.
        internal bool Covers(Footprint text,double gap)=>
            text.Conflicts(new Footprint(center,0,0,0),radius+gap);
        internal Footprint Bounds=>new Footprint(center,2*radius,2*radius,0);
    }

    internal static class DetailLayout {
        // Leave space above the circle for a width and below for the label and scale.
        internal static Footprint Reserve(Point center,double diameter)=>
            new Footprint(center,Math.Max(34,diameter+8),diameter+28,0);

        internal static Point Place(double diameter,double w,double h,SheetZones zones,double gap,
                                    IReadOnlyList<Footprint> occupied){
            double pad=Math.Max(5,gap);
            if(!Point.Finite(diameter) || diameter<=0 || !Point.Finite(pad) || zones==null || !zones.Fits(w,h))
                throw new InvalidDataException("J18 无法核对局部视图尺寸和纸幅。");
            double[] Axis(bool x,double extent,double size){
                double start=pad+size/2,end=extent-start;
                if(end<start)return Array.Empty<double>();
                int count=Math.Min(200,(int)Math.Ceiling((end-start)/2));
                return zones.Centres(x,size,pad).Concat(Enumerable.Range(0,count+1)
                    .Select(i=>start+(end-start)*i/Math.Max(1,count))).Distinct().OrderBy(v=>v).ToArray();
            }
            var xs=Axis(true,w,Math.Max(34,diameter+8));
            foreach(double y in Axis(false,h,diameter+28))
                foreach(double x in xs){
                    var c=new Point(x,y);
                    var area=Reserve(c,diameter);
                    if(area.Inside(w,h,pad) && zones.Conflict(new[]{area},pad)==null &&
                        !occupied.Any(b=>area.Conflicts(b,pad)))return c;
                }
            throw new InvalidDataException("J18 局部放大图无可用空间，请调整视图或增大纸幅。");
        }

        internal static string NextLabel(IEnumerable<string> occupied){
            var used=new HashSet<string>(occupied.Select(v=>v.Trim()),StringComparer.OrdinalIgnoreCase);
            for(char c='A';c<='Z';c++)if(!used.Contains(c.ToString()))return c.ToString();
            throw new InvalidDataException("J18 局部视图索引已用尽。");
        }

        internal static int Match(ShaftDetail[] expected,Point local,double radius,double scale,double[] m){
            var hits=expected.Where(d=>Math.Abs(d.Local.X-local.X)<.001 && Math.Abs(d.Local.Y-local.Y)<.001 &&
                Math.Abs(d.Radius-radius)<.001 && scale>=d.Scale-1e-7).ToArray();
            if(hits.Length!=1 || !Point.Finite(scale) || m==null || m.Length<13 ||
                !m.Take(13).All(Point.Finite) || Math.Abs(m[12]-scale)>1e-7 ||
                Enumerable.Range(0,9).Any(i=>Math.Abs(m[i]-(i%4==0?1:0))>1e-7))
                throw new InvalidDataException("J18 局部视图范围、方向或比例与槽肩不符。");
            return hits[0].Index;
        }
    }
}
