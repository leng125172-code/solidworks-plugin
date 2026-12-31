using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // A candidate is one all-arc loop, never the set of circles from an
    // entire plate. The same cylinder may be split at a periodic seam.
    internal sealed class ArcSlotRoute {
        internal readonly struct Circle {
            internal readonly Point Center;
            internal readonly double Radius;
            internal Circle(Point center,double radius){Center=center;Radius=radius;}
            internal bool Same(Circle c)=>Near(Center,c.Center) && Math.Abs(Radius-c.Radius)<1e-6;
        }
        static bool Near(Point a,Point b)=>(a-b).Dot(a-b)<1e-12;
        readonly List<(bool Back,Circle[] Arcs)> mouths=new List<(bool,Circle[])>();
        internal bool HasMouth=>mouths.Count!=0;
        static Circle[] Distinct(Circle[] fragments){
            if(fragments.Length<4)return null;
            var arcs=new List<Circle>();
            foreach(var c in fragments){
                if(!Point.Finite(c.Radius) || c.Radius<=1e-6)return null;
                if(!arcs.Any(c.Same))arcs.Add(c);
                if(arcs.Count>4)return null;
            }
            if(arcs.Count!=4)return null;
            // Three axes: two concentric rail surfaces plus two distinct
            // cap centers. End radii may equal the inner rail radius.
            var counts=arcs.Select(a=>arcs.Count(b=>Near(a.Center,b.Center))).OrderBy(n=>n);
            return counts.SequenceEqual(new[]{1,1,2,2})?arcs.ToArray():null;
        }
        internal void Observe(bool back,Circle[] fragments){
            var arcs=Distinct(fragments);
            if(arcs!=null)mouths.Add((back,arcs));
        }
        internal static bool Candidate(Circle[] walls)=>Distinct(walls)!=null;

        // A through slot has two observed mouths but one removed solid. Cross-
        // check both cap centers and both rail radii on the correct stock face.
        internal ArcSlotProfile[] Match(IEnumerable<ArcSlotProfile> cuts){
            var profiles=cuts.OrderBy(p=>p.Center.X).ThenBy(p=>p.Center.Y)
                .ThenBy(p=>p.StartDegrees).ThenBy(p=>p.Radius).ThenBy(p=>p.Type).ToArray();
            var unmatched=mouths.ToList();
            foreach(var p in profiles){
                double half=p.Width/2;
                var expected=new[]{new Circle(p.Center,p.Radius-half),new Circle(p.Center,p.Radius+half),
                    new Circle(p.Start,half),new Circle(p.End,half)};
                foreach(bool back in new[]{false,true}){
                    if(back && p.Type==SlotProfile.Kind.FrontBlind || !back && p.Type==SlotProfile.Kind.RearBlind)continue;
                    var matches=unmatched.Where(m=>m.Back==back && expected.All(c=>m.Arcs.Count(c.Same)==1)).ToArray();
                    if(matches.Length!=1)throw new InvalidDataException("S23 圆弧槽的板面开口与切除体无法逐一对应。");
                    unmatched.Remove(matches[0]);
                }
            }
            if(profiles.Length==0 || unmatched.Count!=0)
                throw new InvalidDataException("S23 圆弧槽开口未找到完整的独立切除体。");
            return profiles;
        }
        internal static string Review(ArcSlotProfile[] profiles){
            string N(double n)=>n.ToString("0.######",CultureInfo.InvariantCulture);
            string Size(ArcSlotProfile p){
                string face=p.Type==SlotProfile.Kind.Through?"贯穿":
                    (p.Type==SlotProfile.Kind.FrontBlind?"正面":"背面")+"深 "+N(p.Depth)+"，余厚 "+N(p.Web);
                return "圆心 X"+N(p.Center.X)+" Y"+N(p.Center.Y)+"，分布 R"+N(p.Radius)+"，逆时针起角 "+
                    N(p.StartDegrees)+"°，圆心角 "+N(p.Degrees)+"°，槽宽 "+N(p.Width)+"，"+face;
            }
            return "S22 检出 "+profiles.Length+" 个圆弧槽，尚未生成关联尺寸，已停止出图。请按板左下角复核（mm）。\n"+
                string.Join("\n",profiles.Take(3).Select(Size))+
                (profiles.Length>3?"\n另有 "+(profiles.Length-3)+" 个圆弧槽需逐一复核。":"");
        }
    }
}
