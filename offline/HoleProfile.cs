using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;

namespace SWOffline.Layout {
    // One coaxial chain, depth measured from the front face in mm.
    // This describes geometry only. A pin fit or a thread needs explicit design data.
    internal sealed class HoleProfile {
        internal enum Shape { Straight,Counterbore,Countersink,ConicalShoulder,Stepped,Taper }
        internal readonly struct Section {
            internal readonly double Start,End,A,B;
            internal Section(double start,double end,double a,double b){
                Start=start;End=end;A=a;B=b;
            }
        }
        internal readonly Shape Type;
        internal readonly bool Through,Rear;
        internal readonly double Thickness,FullDepth;
        internal double Remaining=>Thickness-FullDepth;
        internal readonly double Depth,TipAngle,EntryAngle,ShoulderAngle,Taper;
        internal readonly Section[] Walls;
        static void Require(bool valid){
            if(!valid)throw new InvalidDataException("H01 请复核孔壁、加工方向和剖面。");
        }
        static double Angle(Section s)=>360/Math.PI*Math.Atan2(s.A-s.B,2*(s.End-s.Start));
        internal HoleProfile(double thickness,IEnumerable<Section> input){
            var chain=input.OrderBy(s=>s.Start).ToArray();
            Require(Point.Finite(thickness) && thickness>0 && chain.Length>0);
            for(int i=0;i<chain.Length;i++){
                var s=chain[i];
                Require(new[]{s.Start,s.End,s.A,s.B}.All(Point.Finite) && s.Start>=0 && s.End>s.Start &&
                    s.End<=thickness && s.A>=0 && s.B>=0 && Math.Max(s.A,s.B)>0);
                if(i>0)Require(s.Start==chain[i-1].End && s.A>0 && chain[i-1].B>0);
            }
            var first=chain.First();var last=chain.Last();
            bool front=first.Start==0 && first.A>0,back=last.End==thickness && last.B>0;
            Require(front || back);
            Through=front && back;
            Rear=!front || (Through && last.B>first.A);
            if(Rear)chain=chain.Reverse().Select(s=>new Section(thickness-s.End,thickness-s.Start,s.B,s.A)).ToArray();
            Thickness=thickness;FullDepth=chain.Last().End;
            if(chain.Last().B==0){
                Require(chain.Length>=2 && chain.Last().End<thickness && chain.Last().A==chain[chain.Length-2].B);
                TipAngle=Angle(chain.Last());
                chain=chain.Take(chain.Length-1).ToArray();
            }
            Walls=chain;
            Depth=chain.Last().End;
            first=chain[0];
            if(first.A!=first.B){
                Require(first.A>first.B && TipAngle==0 && Through);
                if(chain.Length==1){
                    Type=Shape.Taper;Taper=(first.A-first.B)/thickness;
                }else{
                    Require(chain.Length==2 && first.B==chain[1].A && chain[1].A==chain[1].B);
                    Type=Shape.Countersink;EntryAngle=Angle(first);
                }
                return;
            }
            if(chain.Length==3 && chain[1].A>chain[1].B){
                Require(first.B==chain[1].A && chain[1].B==chain[2].A && chain[2].A==chain[2].B);
                Type=Shape.ConicalShoulder;
                ShoulderAngle=Angle(chain[1]);
                return;
            }
            for(int i=0;i<chain.Length;i++){
                Require(chain[i].A==chain[i].B);
                if(i>0)Require(chain[i-1].B>chain[i].A);
            }
            Type=chain.Length==1?Shape.Straight:chain.Length==2?Shape.Counterbore:Shape.Stepped;
        }
    }
}
