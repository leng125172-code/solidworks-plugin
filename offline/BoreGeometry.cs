using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Coordinates and diameters in mm. In the unrotated front view +Z faces the viewer.
    internal sealed partial class BoreGeometry {
        internal enum Kind { Through, Blind, Counterbore, Countersink, Stepped, Taper, Shoulder }
        internal enum Side { Both, Front, Rear }
        // Only the initial, read-only pass may count a hole whose mouth is
        // entirely hidden. Never infer a hidden through hole or design basis.
        internal static bool HiddenRearOnly(BoreGeometry[] scheduled)=>
            scheduled!=null && scheduled.Length>0 && scheduled.All(b=>
                b.Size.Face==Side.Rear && (b.Size.Type==Kind.Blind || b.Size.Type==Kind.Shoulder) &&
                !String.IsNullOrWhiteSpace(b.Size.Basis) && b.Size.Depth>0 &&
                b.Size.Depth+b.Size.TipHeight<b.Size.Stock);
        internal readonly struct Wall {
            internal readonly double X,Y,D,Low,High;
            internal Wall(double x,double y,double diameter,double a,double b){
                X=x;Y=y;D=diameter;Low=Math.Min(a,b);High=Math.Max(a,b);
            }
        }
        internal readonly struct Spec {
            internal readonly Kind Type;
            internal readonly Side Face;
            internal readonly double Pilot,Outer,Depth,TipHeight,TipAngle,Stock,EntryAngle,ShoulderAngle;
            internal readonly HoleProfile.Section[] Steps;
            internal bool SectionOnly=>Type==Kind.Shoulder || Type==Kind.Taper || Type==Kind.Stepped;
            internal bool NeedsDefinition=>!SectionOnly;
            // Only a bound, measured plain blind hole may assert a flat bottom.
            internal bool FlatBottom=>Type==Kind.Blind && Purpose==HoleDesign.Use.Plain &&
                !String.IsNullOrWhiteSpace(Basis) && Face!=Side.Both && TipHeight==0 && TipAngle==0 &&
                Stock>Depth && Depth>0 && Pilot>0 && Outer==0;
            internal readonly HoleDesign.Entry EntryKind;
            internal bool Compound=>EntryKind!=HoleDesign.Entry.None;
            internal bool NeedsSection=>SectionOnly || TipHeight>0 ||
                (Type==Kind.Countersink && EntryKind!=HoleDesign.Entry.Chamfer);
            internal int SectionMarks=>Type==Kind.Shoulder?7:Type==Kind.Taper?2:Type==Kind.Stepped?2*Steps.Length-1:NeedsSection?1:0;
            internal bool HasDiameter(double d)=>d==Pilot || d==Outer || (Steps!=null && Steps.Any(w=>w.A==d));
            internal bool HasMouth=>Type==Kind.Shoulder || Type==Kind.Taper || Type==Kind.Stepped || Type==Kind.Counterbore || Type==Kind.Countersink;
            internal readonly HoleDesign.Use Purpose;
            // Included in Spec equality, never printed as part of the callout.
            internal readonly string Tolerance,Basis;
            internal readonly double Nominal,Pitch,ThreadDepth;
            internal readonly bool LeftHand;
            internal string HandSuffix=>LeftHand?"-LH":"";
            internal Spec(Spec size,HoleDesign.Record r):this(size.Type,size.Face,size.Pilot,size.Outer,size.Depth){
                Steps=size.Steps;
                EntryAngle=Math.Round(r.Site.Profile.EntryAngle,6);
                ShoulderAngle=Math.Round(r.Site.Profile.ShoulderAngle,6);
                TipHeight=size.TipHeight;Stock=r.Site.Profile.Thickness;
                TipAngle=Math.Round(r.Site.Profile.TipAngle,6);
                LeftHand=r.LeftHand;EntryKind=r.EntryKind;
                Basis=r.Basis;Purpose=r.Purpose;Tolerance=r.Tolerance;Nominal=r.Nominal;Pitch=r.Pitch;ThreadDepth=r.ThreadDepth;
            }
            internal double RemovedVolume(double thickness){
                if(Type==Kind.Shoulder)return Math.PI/12*(Pilot*Pilot*TipHeight+
                    Steps.Sum(s=>(s.A*s.A+s.A*s.B+s.B*s.B)*(s.End-s.Start)));
                if(Type==Kind.Taper)return Math.PI/12*thickness*(Outer*Outer+Outer*Pilot+Pilot*Pilot);
                if(Type==Kind.Stepped)return Math.PI/4*Steps.Sum(s=>s.A*s.A*(s.End-s.Start));
                var volume=Pilot*Pilot*(Type==Kind.Blind?Depth:thickness);
                volume+=Pilot*Pilot*TipHeight/3;
                if(Type==Kind.Counterbore)volume+=(Outer*Outer-Pilot*Pilot)*Depth;
                if(Type==Kind.Countersink)volume+=(Outer-Pilot)*(Outer+2*Pilot)*Depth/3;
                return Math.PI*volume/4;
            }
            internal Spec(Side face,HoleProfile p):this(Kind.Shoulder,face,p.Walls.Last().A,
                p.Walls[0].A,p.Depth,Math.Round(p.FullDepth-p.Depth,6)){
                Steps=p.Walls;
            }
            internal Spec(Side face,HoleProfile.Section[] steps):this(){
                Type=Kind.Stepped;Face=face;Steps=steps;
                Pilot=steps.Last().A;Outer=steps[0].A;Depth=steps[0].End;
            }
            internal Spec(Kind kind,Side side,double pilot,double outer,double depth,double tipHeight=0):this(){
                TipHeight=tipHeight;
                Type=kind;Face=side;Pilot=pilot;Outer=outer;Depth=depth;
            }
        }
        static string Num(double n)=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
        internal static bool BoundPin(Spec s)=>s.Purpose==HoleDesign.Use.Pin && !s.LeftHand && !s.Compound &&
            s.Outer==0 && s.Stock>0 && (s.Type==Kind.Through && s.Face==Side.Both && s.Depth==0 ||
                s.Type==Kind.Blind && (s.Face==Side.Front || s.Face==Side.Rear) && s.Depth>0 && s.Depth<s.Stock) &&
            HoleDesign.PinFit(s.Basis,s.Tolerance,s.Nominal,s.Pilot,s.Pitch,s.ThreadDepth);

        internal static string Supplement(Spec s){
            if(s.Purpose==HoleDesign.Use.Pin && !BoundPin(s))
                throw new InvalidDataException("H20 销孔设计依据、直径或配合信息不匹配。");
            if(s.Type==Kind.Countersink && s.Purpose==HoleDesign.Use.Plain && !HoleDesign.DesignBasis(s.Basis))
                throw new InvalidDataException("H20 孔口锥面缺少沉头设计依据。");
            if((s.Type==Kind.Countersink)!=(s.EntryAngle>0))
                throw new InvalidDataException("H20 锥形沉头缺少设计夹角或孔型不符。");
            if((s.TipHeight>0)!=(s.TipAngle>0))
                throw new InvalidDataException("H20 钻尖与设计清单不一致。");
            if(s.FlatBottom)return "平底";
            return (s.Purpose==HoleDesign.Use.Pin?"销孔配合"+s.Tolerance:"")+
                (s.TipAngle>0?"钻尖"+Num(s.TipAngle)+"°":"");
        }
        internal string TipReview(){
            if(Size.Type==Kind.Shoulder){
                var cone=Size.Steps[1];
                return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+
                    "，Ø"+Num(Size.Outer)+" 深 "+Num(cone.Start)+"，锥肩 "+
                    Num(Math.Round(360/Math.PI*Math.Atan2(cone.A-cone.B,2*(cone.End-cone.Start)),4))+
                    "° 至深 "+Num(cone.End)+"，Ø"+Num(Size.Pilot)+" 深 "+Num(Size.Depth)+
                    "，钻尖 "+Num(Size.TipAngle)+"°，总深 "+Num(Size.Depth+Size.TipHeight)+
                    "，余厚 "+Num(Size.Stock-Size.Depth-Size.TipHeight)+" mm";
            }
            if(Size.Type==Kind.Taper)
                return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+
                    "，贯穿锥孔，大端 Ø"+Num(Size.Outer)+"，小端 Ø"+Num(Size.Pilot)+
                    "，锥度 1:"+Num(Size.Depth/(Size.Outer-Size.Pilot));
            if(Size.Type==Kind.Stepped)
                return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+"，"+
                    String.Join("，",Size.Steps.Take(Size.Steps.Length-1).Select(s=>
                        "Ø"+Num(s.A)+" 深 "+Num(s.End)+"（余 "+Num(Size.Stock-s.End)+"）"))+"，Ø"+Num(Size.Pilot)+" 贯穿";
            if(Size.Compound && !BoundCompound(Size))
                throw new InvalidDataException("H20 组合螺纹孔设计依据或孔口参数不匹配。");
            if(Size.Compound)
                return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+
                    "，"+CompoundThread(Size)+"，"+(Size.EntryKind==HoleDesign.Entry.Chamfer?"孔口倒角 ":"")+
                    CompoundEntry(Size).Replace("<HOLE-SPOT>","保护沉孔 ").Replace("<MOD-DIAM>","Ø").Replace("<HOLE-DEPTH>"," 深 ")+
                    "，下段有效牙深 "+Num(Size.ThreadDepth)+" mm";
            if(Size.Type==Kind.Countersink){
                Supplement(Size);
                return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+
                    "，贯穿 Ø"+Num(Size.Pilot)+"，沉头 Ø"+Num(Size.Outer)+" × "+Num(Size.EntryAngle)+
                    "°，锥段深 "+Num(Size.Depth)+" mm";
            }
            var tap=Size.Purpose==HoleDesign.Use.Thread?(Size.LeftHand?"左旋螺纹有效深 ":"螺纹有效深 ")+Num(Size.ThreadDepth)+"，":"";
            var total=Size.Depth+Size.TipHeight;
            return (Size.Face==Side.Rear?"反面":"正面")+" X="+Num(X)+" Y="+Num(Y)+"，"+tap+
                "直壁深 "+Num(Size.Depth)+"，钻尖 "+Num(Size.TipAngle)+"°，总深 "+Num(total)+
                "，余厚 "+Num(Size.Stock-total)+" mm";
        }
        internal static IGrouping<Spec,BoreGeometry>[] NoteGroups(BoreGeometry[] all)=>
            all.Where(b=>!b.Size.SectionOnly)
                .GroupBy(b=>b.Size).ToArray();
        // A scheduled hole plate also has native mouth leaders for the
        // stepped, tapered and conical profiles measured in its sections.
        internal static IGrouping<Spec,BoreGeometry>[] PlateGroups(BoreGeometry[] all)=>
            all.GroupBy(b=>b.Size).ToArray();
        internal static string ProfileSuffix(Spec s){
            if(!s.SectionOnly || s.Purpose!=HoleDesign.Use.Plain || String.IsNullOrWhiteSpace(s.Basis) ||
               !(s.Outer>s.Pilot && s.Pilot>0 && s.Stock>0) || s.Face==Side.Both)
                throw new InvalidDataException("H46 复杂孔缺少加工面或逐孔设计依据。");
            if(s.Type==Kind.Taper){
                double ratio=s.Stock/(s.Outer-s.Pilot);
                if(!(s.Stock==s.Depth && ratio>0 && Math.Abs(ratio-Math.Round(ratio,6))<1e-8))
                    throw new InvalidDataException("H46 锥孔比例无法准确表达。");
                return "锥度 1:"+Num(ratio);
            }
            if(s.Steps==null || s.Steps.Length<3 || s.Steps[0].A!=s.Outer ||
               s.Steps.Last().A!=s.Pilot || s.Steps[0].Start!=0 || s.Steps[0].End<=0)
                throw new InvalidDataException("H46 孔口及台阶深度未核实。");
            if(s.Type==Kind.Stepped && s.Steps.Last().End==s.Stock)return "";
            if(s.Type==Kind.Shoulder && s.ShoulderAngle>0 && s.ShoulderAngle<180 &&
                s.TipAngle>0 && s.TipAngle<180 && s.TipHeight>0 && s.Depth+s.TipHeight<s.Stock)
                return " 锥肩"+Num(s.ShoulderAngle)+"° 钻尖"+Num(s.TipAngle)+"°";
            throw new InvalidDataException("H46 台肩角度、深度或贯穿状态无效。");
        }
        // Two groups can have identical visible text. Resolve the physical
        // attachment first, then validate the label against that group only.
        internal static HashSet<Spec> MatchNotes(IGrouping<Spec,BoreGeometry>[] groups,
                IEnumerable<(double x,double y,double z,double diameter,string text,string upper,string lower)> notes,
                double front,double back,bool complete)=>
            MatchNativeNotes(groups,notes.Select(n=>(n.x,n.y,n.z,n.diameter,n.text,n.upper,n.lower,default(CutCallout))),front,back,complete);
        internal static HashSet<Spec> MatchNativeNotes(IGrouping<Spec,BoreGeometry>[] groups,
                IEnumerable<(double x,double y,double z,double diameter,string text,string upper,string lower,CutCallout cut)> notes,
                double front,double back,bool complete){
            var matched=new HashSet<Spec>();
            var all=notes.ToArray();
            var used=new HashSet<int>();
            // Some 2021 cuts expose only the recess from the rear. Accept a
            // split callout only with a second native edge on the front face
            // of the very same scheduled through hole, independent of order.
            foreach(var group in groups.Where(g=>!g.Key.Compound && g.Key.Type==Kind.Counterbore &&
                g.Key.Face==Side.Rear && g.Count()==1)){
                var hole=group.Single();
                var spec=group.Key;
                var same=Enumerable.Range(0,all.Length).Where(i=>all[i].x==hole.X && all[i].y==hole.Y).ToArray();
                if(same.Length!=2 || front<=back)continue;
                var pilot=new Spec(Kind.Through,Side.Both,spec.Pilot,0,0);
                bool mouth=false,through=false;
                foreach(int i in same){
                    var a=all[i];
                    if(a.z==back && a.diameter==spec.Outer && a.cut.RearMouth(spec,a.text,a.upper,a.lower))mouth=true;
                    if(a.z==front && a.diameter==spec.Pilot &&
                       (a.cut.Matches(pilot,1,a.text,a.upper,a.lower) ||
                        LabelMatches(pilot,1,a.text,a.upper,a.lower)))through=true;
                }
                if(!mouth || !through)continue;
                if(!used.Add(same[0]) || !used.Add(same[1]))throw new InvalidDataException("B16 重复反面孔组。");
                matched.Add(spec);
            }
            for(int index=0;index<all.Length;index++){
                if(used.Contains(index))continue;
                var n=all[index];
                var hits=groups.Where(g=>n.z==(g.Key.Face==Side.Rear?back:front) &&
                    n.diameter==(g.Key.HasMouth?g.Key.Outer:g.Key.Pilot) &&
                    g.Any(b=>b.X==n.x && b.Y==n.y)).ToArray();
                if(hits.Length!=1)throw new InvalidDataException("B15 孔注未关联到唯一加工面的孔口。");
                var group=hits[0];
                if(!matched.Add(group.Key))throw new InvalidDataException("B16 同一孔组存在重复孔注。");
                if(group.Key.SectionOnly){
                    if(!n.cut.ProfileMouth(group.Key,group.Count(),n.text,n.upper,n.lower))
                        throw new InvalidDataException($"H46 X={n.x} Y={n.y} 复杂孔的关联孔径、孔段或设计要求不匹配。");
                    continue;
                }
                if(LabelMatches(group.Key,group.Count(),n.text,n.upper,n.lower) ||
                    n.cut.Matches(group.Key,group.Count(),n.text,n.upper,n.lower))continue;
                if(group.Key.Purpose==HoleDesign.Use.Plain && !PlainVariablesMatch(group.Key,group.Count(),n.upper,n.lower))
                    throw new InvalidDataException(group.Key.Type==Kind.Countersink?
                         $"H36 X={n.x} Y={n.y} 锥形沉头的孔径、大径或夹角未保留原生变量。":
                         $"H41 X={n.x} Y={n.y} 孔径、贯穿状态或深度未保留原生变量。");
                throw new InvalidDataException("B14 孔注与孔型或数量不匹配。");
            }
            if(complete && matched.Count!=groups.Length)throw new InvalidDataException("B14 缺少孔组标注。");
            return matched;
        }
        internal static string Expected(Spec s,int count){
            if(s.Type==Kind.Shoulder)throw new InvalidDataException("H40 锥底台肩须分段关联轴剖尺寸。");
            if(s.Type==Kind.Taper)throw new InvalidDataException("H39 锥孔必须关联轴剖面两端直径。");
            if(s.Type==Kind.Stepped)throw new InvalidDataException("H37 多级孔必须逐级关联剖面尺寸。");
            var fit=Supplement(s);
            var side=s.Face==Side.Rear?"反面":"";
            if(s.Compound){
                if(count<1 || !BoundCompound(s))throw new InvalidDataException("H51 螺纹孔入口设计与下段孔壁不一致。");
                return (count>1?count+"X":"")+side+CompoundThread(s)+CompoundEntry(s);
            }
            if(s.Purpose==HoleDesign.Use.Thread){
                if(BoundTap(s)){
                    string spec="M"+Num(s.Nominal)+(DefaultPitch(s)?"":"X"+Num(s.Pitch))+s.HandSuffix;
                    return (count>1?count+"X":"")+side+spec+(s.Type==Kind.Through?"":
                        "<HOLE-DEPTH>"+Num(s.ThreadDepth)+"底孔<MOD-DIAM>"+Num(s.Pilot)+"<HOLE-DEPTH>"+Num(s.Depth)+fit);
                }
                if(s.LeftHand)throw new InvalidDataException("H41 左旋螺纹缺少可验证的完整关联标注。");
                // Require the native callout to carry the actual thread. Never
                // replace a pilot diameter with a literal thread designation.
                return (count>1?count+"X":"")+side+"M"+Num(s.Nominal)+"X"+Num(s.Pitch)+"-"+s.Tolerance+
                    (s.Type==Kind.Through?"贯穿":"<HOLE-DEPTH>"+Num(s.ThreadDepth)+"<MOD-DIAM>"+Num(s.Pilot)+"<HOLE-DEPTH>"+Num(s.Depth))+fit;
            }
            var label=(count>1?count+"X":"")+(s.Type==Kind.Blind?side:"")+"<MOD-DIAM>"+Num(s.Pilot);
            if(s.Type==Kind.Blind)return label+"<HOLE-DEPTH>"+Num(s.Depth)+fit;
            label+="贯穿";
            if(s.Type==Kind.Counterbore)label+=side+"<HOLE-SPOT><MOD-DIAM>"+Num(s.Outer)+"<HOLE-DEPTH>"+Num(s.Depth);
            if(s.Type==Kind.Countersink)label+=side+"<HOLE-SINK><MOD-DIAM>"+Num(s.Outer)+"X"+Num(s.EntryAngle)+"°";
            return label+fit;
        }
        internal double X,Y;
        internal Spec Size;
        internal static double Mm(double m)=>Math.Round(m*1000,6);
        internal static BoreGeometry ForCallout(AxialProfiles h)=>ForCallout(h,false);
        internal static BoreGeometry ForCallout(AxialProfiles h,bool allowScheduledSection){
            var p=h.Profile;
            var face=p.Rear?Side.Rear:Side.Front;
            var first=p.Walls[0];
            Spec size;
            if(p.Type==HoleProfile.Shape.Straight && (p.TipAngle==0 || allowScheduledSection)){
                size=p.Through?new Spec(Kind.Through,Side.Both,first.A,0,0):
                    new Spec(Kind.Blind,face,first.A,0,Math.Round(p.Depth,6),Math.Round(p.FullDepth-p.Depth,6));
            }else if(allowScheduledSection && p.Type==HoleProfile.Shape.ConicalShoulder && !p.Through && p.TipAngle>0){
                size=new Spec(face,p);
            }else if(allowScheduledSection && p.Type==HoleProfile.Shape.Taper && p.Through){
                size=new Spec(Kind.Taper,face,first.B,first.A,p.Thickness);
            }else if(allowScheduledSection && p.Type==HoleProfile.Shape.Stepped && p.Through){
                size=new Spec(face,p.Walls);
            }else if(allowScheduledSection && p.Type==HoleProfile.Shape.Countersink && p.Through){
                size=new Spec(Kind.Countersink,face,p.Walls[1].A,first.A,Math.Round(first.End,6));
            }else if(p.Type==HoleProfile.Shape.Counterbore && p.Through){
                size=new Spec(Kind.Counterbore,face,p.Walls[1].A,first.A,Math.Round(first.End,6));
            }else{
                var shape=p.Type==HoleProfile.Shape.Countersink?"锥形沉头":
                    p.Type==HoleProfile.Shape.Taper?"锥孔":
                    p.Type==HoleProfile.Shape.ConicalShoulder?"锥底台肩":
                    p.Type==HoleProfile.Shape.Straight?"钻尖盲孔":"阶梯孔";
                throw new InvalidDataException($"H25 孔中心 X={h.X}，Y={h.Y} mm，{(p.Rear?"反面":"正面")}{shape}，"+
                    $"{p.Walls.Length} 段，{(p.Through?"贯穿":$"总深 {p.FullDepth:0.######} mm")}。尚未验证对应原生孔注，无法交付。");
            }
            return new BoreGeometry{X=h.X,Y=h.Y,Size=size};
        }
        internal static BoreGeometry[] Classify(double bottom,double top,IEnumerable<Wall> source){
            if(!(top>bottom))throw new InvalidDataException("B01 请核对板面方向。");
            return AxialProfiles.Classify(top,bottom,source.Select(w=>new AxialProfiles.Wall(
                new AxialProfiles.Ring(w.X,w.Y,w.Low,w.D),new AxialProfiles.Ring(w.X,w.Y,w.High,w.D))))
                .Select(ForCallout).ToArray();
        }
    }
}
