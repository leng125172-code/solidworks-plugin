using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace SWOffline.Layout {
    [DataContract]
    internal sealed class ReservedArea {
        [DataMember] public string name;
        [DataMember] public double x,y,width,height;
        internal ReservedArea Copy()=>(ReservedArea)MemberwiseClone();
    }

    // Coordinates are in millimetres from the bottom left of the physical sheet.
    internal sealed class SheetZones {
        readonly double w,h,margin;
        readonly List<KeyValuePair<string,Footprint>> areas=new List<KeyValuePair<string,Footprint>>();
        internal readonly bool FourCorners;
        readonly List<ReservedArea> bounds=new List<ReservedArea>();
        internal SheetZones(double width,double height,double frame,IEnumerable<ReservedArea> regions,bool fourCorners=false){
            FourCorners=fourCorners;
            if(!Point.Finite(width)||!Point.Finite(height)||!Point.Finite(frame)||
                frame<0 || 2*frame>=Math.Min(width,height) || regions==null)
                throw new InvalidDataException("请检查纸幅、图框边距和禁放区列表");
            w=width; h=height; margin=frame;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var r in regions){
                if(r==null || string.IsNullOrWhiteSpace(r.name) || !names.Add(r.name.Trim()) ||
                   !(r.x>=0 && r.y>=0 && r.width>0 && r.height>0 &&
                     r.x+r.width<=w && r.y+r.height<=h)){
                    var error=new InvalidDataException("禁放区名称须唯一，宽高须为正且矩形不能超出纸幅");
                    error.Data["zoneRow"]=areas.Count;
                    throw error;
                }
                if(FourCorners)bounds.Add(r.Copy());
                areas.Add(new KeyValuePair<string,Footprint>(r.name.Trim(),
                    new Footprint(new Point(r.x+r.width/2,r.y+r.height/2),r.width,r.height,0)));
            }
        }
        // Candidate centres immediately before or after a protected edge.
        // The final 2D collision check still decides whether the position fits.
        internal double[] Centres(bool horizontal,double size,double gap){
            double extent=horizontal?w:h;
            double pad=size/2+gap+.1;
            double lo=margin+pad,hi=extent-lo;
            if(hi<lo)return Array.Empty<double>();
            var ends=new List<double>{lo,hi};
            foreach(var r in bounds){
                double start=horizontal?r.x:r.y;
                ends.Add(start-pad);
                ends.Add(start+(horizontal?r.width:r.height)+pad);
            }
            var sorted=ends.Where(x=>x>=lo && x<=hi).Distinct().OrderBy(x=>x).ToArray();
            return sorted.Zip(sorted.Skip(1),(a,b)=>(a+b)/2).Concat(sorted).Distinct().ToArray();
        }
        internal bool Fits(double width,double height)=>Math.Abs(w-width)<.1 && Math.Abs(h-height)<.1;
        // Evaluate full segments, including leaders whose endpoints both lie outside a protected block.
        internal string AnnotationConflict(IEnumerable<Footprint> text,IEnumerable<Footprint> lines,double gap,out bool line){
            var area=Conflict(text,gap);
            line=area==null;
            if(line)area=Conflict(lines,gap);
            line=line && area!=null;
            return area;
        }
        internal string Conflict(IEnumerable<Footprint> text,double gap){
            foreach(var t in text){
                if(margin>0 && !t.Inside(w,h,margin+gap))return "图框边距";
                foreach(var a in areas)if(t.Conflicts(a.Value,gap))return a.Key;
            }
            return null;
        }
    }
}
