using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal sealed class SealProfile {
        internal readonly struct Wall {
            internal readonly double Diameter,Low,High;
            internal Wall(double diameter,double low,double high){Diameter=diameter;Low=low;High=high;}
        }
        internal readonly double Bore,Inner,Outer,Stock,Thickness,Depth,Web;
        internal readonly bool Back;
        internal double Mouth=>Back?0:Thickness;
        internal double Floor=>Back?Depth:Web;
        internal double Area=>(Stock-Bore)*Thickness/2-(Outer-Inner)*Depth/2;
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("J10 "+message);
        }
        internal SealProfile(double thickness,double volume,Wall[] walls){
            Need(walls!=null && walls.Length==4 && Point.Finite(volume) && volume>0 && Point.Finite(thickness) && thickness>0,"环槽轴向范围不完整。");
            var a=walls.OrderBy(s=>s.Diameter).ToArray();
            Thickness=thickness;Bore=a[0].Diameter;Inner=a[1].Diameter;Outer=a[2].Diameter;Stock=a[3].Diameter;
            Need(Bore>1e-6 && Inner-Bore>1e-6 && Outer-Inner>1e-6 && Stock-Outer>1e-6 &&
                a.All(s=>s.High-s.Low>1e-6 && s.Low>=-1e-6 && s.High<=thickness+1e-6) &&
                Near(a[0].Low,0) && Near(a[0].High,thickness) && Near(a[3].Low,0) && Near(a[3].High,thickness) &&
                Near(a[1].Low,a[2].Low) && Near(a[1].High,a[2].High),"环槽内外壁、中心孔或外径不匹配。");
            Back=Near(a[1].Low,0);
            Depth=a[1].High-a[1].Low;
            Web=Thickness-Depth;
            Need(Web>1e-6 && (Back || Near(a[1].High,thickness)),"环槽未开口或槽底贯穿。");
            double expected=Math.PI/4*((Stock*Stock-Bore*Bore)*Thickness-(Outer*Outer-Inner*Inner)*Depth);
            Need(Point.Finite(expected) && Math.Abs(expected-volume)<=Math.Max(1e-5,expected*1e-7),"环槽体积与实体不一致。");
        }
        internal void Bind(string config,string record){
            var f=(record??"").Split('|');
            Need(!String.IsNullOrWhiteSpace(config) && f.Length==6 && f[0]=="V1" && f[1]==config &&
                f[2].Trim()==f[2] && f[2].Length>0 && f[3]=="SEAL" && f[4]==(Back?"-Z":"+Z") &&
                !record.Any(char.IsControl),"请核对 SWP_Seal 配置、版本、密封用途与加工面。");
            var sizes=f[5].Split(',');
            var dims=new[]{Stock,Bore,Thickness,Inner,Outer,Depth};
            Need(sizes.Length==dims.Length && sizes.Select((s,i)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double v) && Near(v,dims[i])).All(b=>b),"密封槽规格或毛坯与设计记录不一致。");
        }
        // Material polygon on each side of the axial hole, in local XZ.
        internal Point[] Rim(int sign){
            Need(sign==1 || sign==-1,"剖面方向错误。");
            Point P(double d,double z)=>new Point(sign*d/2,z);
            var far=Thickness-Mouth;
            return new[]{P(Bore,far),P(Stock,far),P(Stock,Mouth),P(Outer,Mouth),
                P(Outer,Floor),P(Inner,Floor),P(Inner,Mouth),P(Bore,Mouth)};
        }
        internal int[] Match(int sign,double area,WindowContour.Edge[] edges){
            var pts=Rim(sign);
            Need(edges!=null && edges.Length==8 && Math.Abs(area-Area)<Math.Max(1e-5,Area*1e-7),"密封槽剖面材料面积或边数错误。");
            return Enumerable.Range(0,8).Select(i=>{
                var target=new WindowContour.Edge(pts[i],pts[(i+1)%8]);
                var ids=Enumerable.Range(0,8).Where(j=>edges[j].Same(target)).ToArray();
                Need(ids.Length==1,"槽底、余厚或端面剖边不匹配。");
                return ids[0];
            }).ToArray();
        }
    }
}
