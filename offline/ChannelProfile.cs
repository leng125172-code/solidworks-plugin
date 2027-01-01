using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Dimensions in model mm. The two mouths have equal status. Their order
    // cannot establish drilling direction, thread, fit or intended use.
    internal sealed class ChannelProfile {
        internal readonly struct XYZ {
            internal readonly double X,Y,Z;
            internal XYZ(double x,double y,double z){X=x;Y=y;Z=z;}
            internal double this[int i]=>i==0?X:i==1?Y:i==2?Z:throw new ArgumentOutOfRangeException();
            internal bool Valid=>Point.Finite(X) && Point.Finite(Y) && Point.Finite(Z);
        }
        internal readonly struct Mouth {
            internal readonly int Axis;
            internal readonly XYZ Center;
            internal readonly double Diameter;
            internal Mouth(int axis,XYZ center,double diameter){Axis=axis;Center=center;Diameter=diameter;}
        }
        internal sealed class Passage {
            internal readonly Mouth Low,High;
            internal int Axis=>Low.Axis;
            internal double Length=>High.Center[Axis]-Low.Center[Axis];
            internal double Diameter=>Low.Diameter;
            internal double Volume=>Math.PI*Diameter*Diameter*Length/4;
            internal string EndView=>new[]{"侧视","俯视","正视"}[Axis];
            internal Passage(Mouth a,Mouth b){Low=a;High=b;}
        }
        internal readonly Passage[] Channels;
        internal readonly XYZ? Intersection;
        internal readonly int SectionNormal;
        internal readonly double SectionOffset,RemovedVolume,SolidVolume;
        internal readonly XYZ Min,Max;
        // The section lies through the axes. Its solid regions are disjoint
        // rectangles in local coordinates (U,V), with origin at the box minimum.
        internal readonly struct Region {
            internal readonly double U0,V0,U1,V1;
            internal Region(double a,double b,double c,double d){U0=a;V0=b;U1=c;V1=d;}
            internal double Area=>(U1-U0)*(V1-V0);
        }
        internal readonly int U,V;
        internal readonly Region[] Regions;
        internal string Review(){
            var items=Channels.Select(p=>$"{"XYZ"[p.Axis]} 向 Ø{p.Diameter:0.######} 贯穿 {p.Length:0.######} mm（{p.EndView}）");
            string type=Intersection.HasValue?"正交相交通道":"单通道";
            return $"C33 {type}，"+String.Join("、",items)+
                $"。应沿 {"XYZ"[SectionNormal]} 轴从最小端偏移 {SectionOffset:0.######} mm 剖切。请确认入口面与通道连通性。";
        }
        static void Require(bool ok,string msg){
            if(!ok)throw new InvalidDataException("C31 "+msg);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<=.000001;
        static double Overlap(double r,double s){
            // Integrate 4 sqrt(r²-z²) sqrt(s²-z²) over the common height.
            // z=r sin(t) also handles equal radii without a singular endpoint.
            if(r>s)return Overlap(s,r);
            const int n=512;
            double dt=Math.PI/(2*n),total=0;
            for(int i=0;i<n;i++){
                double t=(i+.5)*dt,z=r*Math.Sin(t),a=r*Math.Cos(t);
                total+=a*a*Math.Sqrt(Math.Max(0,s*s-z*z));
            }
            return total*8*dt;
        }
        internal ChannelProfile(XYZ min,XYZ max,IEnumerable<Mouth> mouths,double solidVolume){
            Min=min;Max=max;SolidVolume=solidVolume;
            var axes=new[]{0,1,2};
            double Span(int i)=>max[i]-min[i];
            Require(min.Valid && max.Valid && axes.All(i=>Span(i)>0 && Point.Finite(Span(i))) &&
                mouths!=null && Point.Finite(solidVolume) && solidVolume>0,"缺少有效板面或实体体积。");
            var groups=mouths.GroupBy(m=>m.Axis).OrderBy(g=>g.Key).ToArray();
            Require(groups.Length==1 || groups.Length==2,"需要一条通道或两条正交通道。");
            Channels=groups.Select(g=>{
                int axis=g.Key;
                Require(axis>=0 && axis<3 && g.Count()==2,"同一方向缺少配对孔口或存在多组孔口。");
                var ordered=g.OrderBy(m=>m.Center[axis]).ToArray();
                var a=ordered[0];var b=ordered[1];
                Require(a.Center.Valid && b.Center.Valid && a.Diameter>0 && b.Diameter>0 &&
                    Near(a.Diameter,b.Diameter) && Near(a.Center[axis],min[axis]) && Near(b.Center[axis],max[axis]),
                    "孔口直径或端面不一致，请检查盲孔、锥孔和阶梯孔。");
                foreach(var k in axes.Where(k=>k!=axis)){
                    Require(Near(a.Center[k],b.Center[k]),"两端孔口不同轴。");
                    foreach(var m in ordered)
                        Require(m.Center[k]-m.Diameter/2>min[k] && m.Center[k]+m.Diameter/2<max[k],
                            "孔口与板边相切或越界。");
                }
                return new Passage(a,b);
            }).ToArray();
            var first=Channels[0];
            U=first.Axis;
            V=Channels.Length==2?Channels[1].Axis:(U==2?1:2);
            SectionNormal=3-U-V;
            SectionOffset=first.Low.Center[SectionNormal]-min[SectionNormal];
            RemovedVolume=first.Volume;
            if(Channels.Length==2){
                var second=Channels[1];
                Require(Near(first.Low.Center[SectionNormal],second.Low.Center[SectionNormal]),
                    "孔轴异面，不能按共面交叉孔处理。");
                double At(int i)=>i==U?second.Low.Center[i]:first.Low.Center[i];
                Intersection=new XYZ(At(0),At(1),At(2));
                RemovedVolume+=second.Volume-Overlap(first.Diameter/2,second.Diameter/2);
            }
            double actual=Span(0)*Span(1)*Span(2)-solidVolume;
            Require(Point.Finite(actual) && Point.Finite(RemovedVolume) && actual>0 &&
                Math.Abs(actual-RemovedVolume)<=Math.Min(RemovedVolume*.00001,.005),
                "实体体积与贯穿通道不符，需核对内部台阶、封堵及其他切除。");
            var regions=new List<Region>();
            double v=first.Low.Center[V]-min[V],r=first.Diameter/2;
            void Split(double a,double b){
                regions.Add(new Region(a,0,b,v-r));
                regions.Add(new Region(a,v+r,b,Span(V)));
            }
            if(Channels.Length==1)Split(0,Span(U));
            else{
                double u=Channels[1].Low.Center[U]-min[U],s=Channels[1].Diameter/2;
                Split(0,u-s);Split(u+s,Span(U));
            }
            Regions=regions.ToArray();
        }
    }
}
