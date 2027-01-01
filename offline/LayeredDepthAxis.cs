using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // A positive step along the model trace can move left or down on paper.
    // Placements are already in paper millimetres, so apply the view scale
    // only to the model origin and the depth coordinate.
    internal sealed class LayeredDepthAxis {
        internal readonly Point Along;
        internal readonly bool HorizontalDimension;
        readonly Point start,vertical;
        readonly double scale;
        internal LayeredDepthAxis(LayeredSections cut,double[] m,double[] origin,double scale,bool horizontal){
            LayeredCutCheck.Orientation(cut,m,horizontal,scale);
            var unit=(cut.End-cut.Start)*(1/cut.Length);
            Along=new Point(unit.X*m[0]+unit.Y*m[3],unit.X*m[1]+unit.Y*m[4]);
            vertical=new Point(m[6],m[7]);
            if(origin==null || origin.Length!=3 || !origin.All(Point.Finite) ||
                Math.Abs(Along.Dot(Along)-1)>1e-7 || Math.Abs(Along.Dot(vertical))>1e-7)
                throw new InvalidDataException("G67 剖面坐标轴与深度方向不一致。");
            HorizontalDimension=!horizontal;
            this.scale=scale;
            double x=origin[0]*1000+cut.Start.X,y=origin[1]*1000+cut.Start.Y,z=origin[2]*1000;
            start=new Point(m[9]*1000+scale*(x*m[0]+y*m[3]+z*m[6]),
                m[10]*1000+scale*(x*m[1]+y*m[4]+z*m[7]));
        }
        // SOLIDWORKS can extend a short dimension's own witness lines
        // through the digits. Compare the actual text with both projected
        // levels, even when the display list omits a witness segment.
        internal bool ClearsDepthLevels(Footprint text,double stock,double vertex,double gap){
            double Level(double value){
                var p=Paper(0,value);
                return HorizontalDimension?p.X:p.Y;
            }
            bool Clear(double value){
                var level=Level(value);
                return text.High(HorizontalDimension)+gap<level || text.Low(HorizontalDimension)-gap>level;
            }
            return Clear(stock) && Clear(vertex);
        }
        // Offer the first clear label position beyond the stock face, away
        // from the external arrowheads. Offsets are paper millimetres.
        internal Point[] WebLabels(double rail,double stock,bool bottom)=>
            new[]{10d,14,6}.Select(mm=>Paper(rail,stock+(bottom?-mm:mm)/scale)).ToArray();
        // A web between opposed pockets has no exterior witness. Do not
        // extend it to a fictitious face or through the opposite pocket.
        internal Point[] EdgeWebLabels(double rail,double a,double b,double thickness){
            bool bottom=Math.Abs(Math.Min(a,b))<1e-6;
            bool top=Math.Abs(Math.Max(a,b)-thickness)<1e-6;
            return bottom==top?Array.Empty<Point>():WebLabels(rail,bottom?0:thickness,bottom);
        }
        internal Point Paper(double offset,double level)=>start+Along*offset+vertical*(level*scale);
        // Hatch endpoints are local model millimetres, unlike placement lanes.
        internal Point EdgeMidpoint(Point[] ends){
            var mid=(ends[0]+ends[1])*.5;
            return Paper(mid.X*scale,mid.Y);
        }
    }
}
