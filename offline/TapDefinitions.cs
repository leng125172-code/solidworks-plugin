using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal sealed partial class BoreGeometry {
        // Only compare against a pitch already bound to this hole. No lookup
        // from drill diameter, nominal alone, a feature name, or a file name.
        static bool DefaultPitch(Spec s){
            switch(s.Nominal){
                case 2: return s.Pitch==.4;
                case 2.5: return s.Pitch==.45;
                case 3: return s.Pitch==.5;
                case 4: return s.Pitch==.7;
                case 5: return s.Pitch==.8;
                case 6: return s.Pitch==1;
                case 8: return s.Pitch==1.25;
                case 10: return s.Pitch==1.5;
                case 12: return s.Pitch==1.75;
                case 16: return s.Pitch==2;
                case 20: return s.Pitch==2.5;
                case 24: return s.Pitch==3;
                default: return false;
            }
        }

        // A countersink-shaped B-Rep alone cannot establish a chamfer.
        // Keep this separate from straight taps and their depth variables.
        internal static bool BoundCompound(Spec s)=>s.Purpose==HoleDesign.Use.Thread &&
            !String.IsNullOrWhiteSpace(s.Basis) && s.Basis!="-" && s.Tolerance=="6H" &&
            s.Face!=Side.Both && s.Outer>s.Nominal && s.Nominal>s.Pilot && s.Pilot>0 &&
            s.Pitch>0 && s.Pitch<s.Nominal && s.Stock>s.Depth && s.Depth>0 && s.ThreadDepth>0 &&
            Math.Abs(s.ThreadDepth+s.Depth-s.Stock)<1.0001e-6 &&
            (s.EntryKind==HoleDesign.Entry.Chamfer && s.Type==Kind.Countersink &&
                s.EntryAngle>0 && s.EntryAngle<180 &&
                Math.Abs(s.Depth-(s.Outer-s.Pilot)/(2*Math.Tan(s.EntryAngle*Math.PI/360)))<1.0001e-6 ||
             s.EntryKind==HoleDesign.Entry.Protective && s.Type==Kind.Counterbore && s.EntryAngle==0);

        internal static string CompoundThread(Spec s)=>
            "M"+Num(s.Nominal)+(DefaultPitch(s)?"":"X"+Num(s.Pitch))+s.HandSuffix;
        internal static string CompoundEntry(Spec s)=>s.EntryKind==HoleDesign.Entry.Chamfer?
            Num(s.Depth)+"X"+Num(s.EntryAngle/2)+"°":
            "<HOLE-SPOT><MOD-DIAM>"+Num(s.Outer)+"<HOLE-DEPTH>"+Num(s.Depth);

        // The lower wall of a cut entry is a through tap, not a blind tap
        // whose depth equals the available thread length. The thread must
        // still be driven by the owning Wizard, not inferred from Ø5.
        internal static bool CompoundPilotSource(Spec s,double drill,string top,string prefix,
                                                 string suffix,string below,string label){
            if(!BoundCompound(s) || drill!=s.Pilot ||
               Compact(top)!="<MOD-DIAM><hw-thrutapdrldia><hw-thru>" ||
               Compact(prefix)!="<hw-threaddesc>-6H<hw-thru>" || Compact(below)!="" ||
               Compact(suffix)!="")return false;
            string stem="<MOD-DIAM>"+Num(s.Pilot)+"贯穿M"+Num(s.Nominal);
            return NormalizeTap(Compact(label))==stem+(DefaultPitch(s)?"":"X"+Num(s.Pitch))+"-6H贯穿";
        }

        // Link a Wizard display dimension to dimensions on the *same* cut.
        // A shortened model name renders as literal text in SW 2021 SP5.1.
        internal static string CompoundExpression(Spec s,string tap,string mouth,
            (string name,double value,bool angular)[] cut){
            bool Valid(string name,int min)=>!String.IsNullOrWhiteSpace(name) &&
                name.IndexOfAny(new[]{'"','\r','\n','<','>'})<0 &&
                name.Split('@').Length>=min && name.Split('@').All(p=>!String.IsNullOrWhiteSpace(p));
            string Owner(string name)=>name.Substring(name.IndexOf('@')+1);
            bool cone=s.EntryKind==HoleDesign.Entry.Chamfer;
            if(!BoundCompound(s) || s.Face!=Side.Front || s.LeftHand ||
                !Valid(tap,2) || !Valid(mouth,2) || tap==mouth || Owner(tap)!=Owner(mouth) || cut==null ||
                cut.Length!=(cone?2:1) || cut.Any(d=>!Valid(d.name,3)) ||
                cut.Any(d=>Owner(d.name)!=Owner(cut[0].name) || d.name==tap || d.name==mouth) ||
                cut.Select(d=>d.name).Distinct().Count()!=cut.Length)return null;
            var depth=cut.Where(d=>!d.angular && Math.Abs(d.value-s.Depth*.001)<1e-9).ToArray();
            if(depth.Length!=1)return null;
            string Quote(string name)=>"\""+name+"\"";
            string live=Quote(depth[0].name);
            if(cone){
                var angle=cut.Where(d=>d.angular && Math.Abs(d.value-s.EntryAngle*Math.PI/360)<1e-9).ToArray();
                if(angle.Length!=1)return null;
                live+=" X "+Quote(angle[0].name);
            }else live=Quote(mouth)+"<HOLE-DEPTH>"+live;
            return Quote(tap)+"\r\n"+live;
        }

        // A lookup hint only. The complete expression, feature owners,
        // attachments and evaluated fragments are verified independently.
        internal static string CompoundPilotName(string linked){
            var rows=linked?.Replace("\r\n","\n").Split('\n');
            if(rows==null || rows.Length!=2 || rows[0].Length<5 ||
                !rows[0].StartsWith("\"",StringComparison.Ordinal) || !rows[0].EndsWith("\"",StringComparison.Ordinal) ||
                !rows[1].StartsWith("\"",StringComparison.Ordinal) || !rows[1].EndsWith("\"",StringComparison.Ordinal) ||
                !(rows[1].Contains("\" X \"") || rows[1].Contains("\"<HOLE-DEPTH>\"")))return null;
            var name=rows[0].Substring(1,rows[0].Length-2);
            return name.IndexOfAny(new[]{'"','\r','<','>'})<0 && name.Contains("@") &&
                name.Split('@').All(p=>!String.IsNullOrWhiteSpace(p))?name:null;
        }

        internal static bool CompoundLinked(Spec s,string expr,string linked,string[] fragments){
            if(String.IsNullOrEmpty(expr) || linked==null || linked.Replace("\r\n","\n")!=expr.Replace("\r\n","\n") ||
                fragments==null || fragments.Length<2 || fragments.Any(String.IsNullOrWhiteSpace))return false;
            string Norm(string label)=>NormalizeTap(Compact(label).Replace("×","X").Replace("x","X"));
            return Norm(fragments[0])==CompoundThread(s) &&
                Norm(String.Concat(fragments.Skip(1)))==CompoundEntry(s);
        }

        internal static bool BoundTap(Spec s)=>s.Purpose==HoleDesign.Use.Thread &&
            !String.IsNullOrWhiteSpace(s.Basis) && s.Tolerance=="6H" &&
            s.Nominal>s.Pilot && s.Pilot>0 && s.Pitch>0 && s.Pitch<s.Nominal &&
            s.ThreadDepth>0 && (s.Type==Kind.Through?s.ThreadDepth==s.Stock:
                s.Type==Kind.Blind && s.ThreadDepth<=s.Depth && s.Depth<s.Stock);

        // The descriptor must remain live. A descriptor which SOLIDWORKS
        // renders with an explicit coarse pitch cannot safely be shortened
        // using static text. Fail instead of hiding a stale value.
        internal static (string above,string center) PlateTapRows(Spec s,int count,
            string drill,string tap,string displayed,double? blindWizardDepth=null){
            // The stock may end before a blind Wizard does. Keep the live
            // thread descriptor only when both the source variables and the
            // displayed thread length agree with the verified owning feature.
            bool crossed=blindWizardDepth.HasValue;
            if(count<1 || !BoundTap(s) || crossed && (s.Type!=Kind.Through || s.Face!=Side.Both ||
                !Point.Finite(blindWizardDepth.Value) || blindWizardDepth.Value<s.Stock) ||
                Definition(s,drill,tap+Supplement(s),crossed)!=Rows.PilotFirst)
                throw new InvalidDataException("H41 缺少螺纹设计依据或关联变量。");
            var text=NormalizeTap(Compact(displayed).Replace("×","X").Replace("x","X"));
            var nominal="M"+Num(s.Nominal);
            var pitch="X"+Num(s.Pitch);
            var descriptor="<hw-threaddesc>";
            bool Renders(string size){
                string stem=size+"-6H";
                if(!text.StartsWith(stem,StringComparison.Ordinal))return false;
                string rest=text.Substring(stem.Length);
                if(crossed)return rest=="<HOLE-DEPTH>"+Num(blindWizardDepth.Value);
                return s.Type==Kind.Through?rest=="贯穿" || rest=="完全贯穿":
                    rest=="<HOLE-DEPTH>"+Num(s.ThreadDepth);
            }
            if(Renders(nominal)){
                if(!DefaultPitch(s))descriptor+=pitch;
            }else if(DefaultPitch(s) || !Renders(nominal+pitch)){
                throw new InvalidDataException("H41 螺纹规格与设计或模板不符，请核对螺距、旋向及等级。");
            }
            // Hand is bound to the named rim and covered by the schedule stamp.
            // Keep the live Wizard descriptor and append the verified qualifier once.
            descriptor+=s.HandSuffix;
            var prefix=(count>1?count+" x ":"")+(s.Face==Side.Rear?"反面 ":"");
            if(s.Type==Kind.Through)return ("",prefix+descriptor);
            return (prefix+descriptor+" <HOLE-DEPTH> <hw-threaddepth>",
                "底孔 "+drill+(Supplement(s).Length==0?"":" "+Supplement(s)));
        }

        internal static string NormalizeTap(string label){
            return System.Text.RegularExpressions.Regex.Replace(label.Replace("完全贯穿","贯穿"),
                @"(?<![0-9.])([0-9]+)\.([0-9]*?)0+(?![0-9.])",m=>m.Groups[1].Value+
                (m.Groups[2].Length==0?"":"."+m.Groups[2].Value));
        }
        internal static bool PlateTapMatches(Spec s,int count,string label,string upper,string lower){
            if(!BoundTap(s) || label!=Expected(s,count))return false;
            var prefix=(count>1?count+"X":"")+(s.Face==Side.Rear?"反面":"");
            var a=Compact(upper);
            var b=Compact(lower);
            var row=(s.Type==Kind.Through?b:a).Replace("×","X").Replace("x","X");
            var tail=s.HandSuffix+(s.Type==Kind.Through?"":"<HOLE-DEPTH><hw-threaddepth>");
            var descriptor=prefix+"<hw-threaddesc>";
            if(row!=descriptor+tail && (DefaultPitch(s) || row!=descriptor+"X"+Num(s.Pitch)+tail))
                return false;
            return s.Type==Kind.Through?a=="":b=="底孔<MOD-DIAM><hw-tapdrldia><HOLE-DEPTH><hw-tapdrldepth>"+Supplement(s);
        }

        // Strictly match the definition, not just the current rendered numbers.
        // A GB thread may precede its pilot, while ISO presents the pilot first.
        enum Rows { Invalid, Pin, Straight, Thread, ThreadFirst, PilotFirst }
        static string Compact(string s)=>(s??"").Replace(" ","").Replace("\t","");
        static Rows Definition(Spec s,string above,string below,bool blindSource=false){
            string a=Compact(above),b=Compact(below);
            if(s.Type!=Kind.Through && s.Type!=Kind.Blind)return Rows.Invalid;
            bool through=s.Type==Kind.Through && !blindSource;
            var suffix=Supplement(s);
            if(suffix.Length>0){
                if(!b.EndsWith(suffix,StringComparison.Ordinal))return Rows.Invalid;
                b=b.Substring(0,b.Length-suffix.Length);
            }
            if(s.Purpose==HoleDesign.Use.Plain || s.Purpose==HoleDesign.Use.Pin){
                string line="<MOD-DIAM><hw-diam>"+(through?"<hw-thru>":"<HOLE-DEPTH><hw-depth>");
                if(!(a==line && b=="" || a=="" && b==line))return Rows.Invalid;
                return s.Purpose==HoleDesign.Use.Pin?Rows.Pin:Rows.Straight;
            }
            if(s.Purpose!=HoleDesign.Use.Thread || String.IsNullOrEmpty(s.Tolerance))return Rows.Invalid;
            string pilot=through?"<MOD-DIAM><hw-thrutapdrldia><hw-thru>":
                "<MOD-DIAM><hw-tapdrldia><HOLE-DEPTH><hw-tapdrldepth>";
            bool Thread(string row){
                if(!String.IsNullOrWhiteSpace(s.Basis) && s.Pitch>0)
                    row=row.Replace("<hw-threaddesc>X"+Num(s.Pitch)+"-","<hw-threaddesc>-");
                string tail=through?"<hw-thru>":"<HOLE-DEPTH><hw-threaddepth>";
                return row=="<hw-threaddesc>-<hw-threadclass>"+tail ||
                    row=="<hw-threaddesc><hw-threadclass>"+tail ||
                    (s.Tolerance=="6H" && row=="<hw-threaddesc>-6H"+tail);
            }
            if(Thread(a) && (b==pilot || b=="底孔"+pilot))return Rows.ThreadFirst;
            if(Thread(b) && a==pilot)return Rows.PilotFirst;
            if(through && Thread(a) && b=="")return Rows.Thread;
            return Rows.Invalid;
        }
        // In 2021 the tap can live in the central dimension prefix.
        // Supply pitch only from the bound schedule when the descriptor
        // renders just the nominal size. Never derive it from the pilot.
        internal static string CenterTap(Spec s,string above,string prefix,string displayed){
            if(s.LeftHand || s.Purpose!=HoleDesign.Use.Thread || String.IsNullOrWhiteSpace(s.Basis) ||
               !(s.Pitch>0) || Definition(s,above,prefix+Supplement(s))!=Rows.PilotFirst)return null;
            var text=Compact(displayed);
            if(!text.StartsWith("M"+Num(s.Nominal)+"-",StringComparison.Ordinal))return null;
            return prefix.Replace("<hw-threaddesc>","<hw-threaddesc>X"+Num(s.Pitch));
        }
        internal static bool ValidDefinition(Spec s,string upper,string lower)=>
            Definition(s,upper,lower)!=Rows.Invalid;

        // Keep the Wizard variables in both rows. The drill point belongs to
        // the pilot, and must never be appended to the thread depth.
        internal static (string thread,string pilot) ThreadRows(Spec s,string above,string center,string displayed){
            if(s.LeftHand || s.Purpose!=HoleDesign.Use.Thread || string.IsNullOrWhiteSpace(s.Basis) || !(s.Pitch>0) ||
               Definition(s,above,center+Supplement(s))!=Rows.PilotFirst)
                throw new InvalidDataException("H41 螺纹或底孔缺少关联定义。");
            var thread=CenterTap(s,above,center,displayed)??center;
            var pilot="底孔 "+above+(Supplement(s).Length>0?" "+Supplement(s):"");
            if(Definition(s,thread,pilot)!=Rows.ThreadFirst)
                throw new InvalidDataException("H41 无法保留螺纹孔的关联变量。");
            return (thread,pilot);
        }

        internal static string LowerDefinition(string upper,string prefix,string below){
            if(prefix!=null && (prefix.Contains("<hw-threaddesc>") ||
                ((upper??"").Contains("<hw-threaddesc>") &&
                 (prefix.Contains("<hw-thrutapdrldia>") || prefix.Contains("<hw-tapdrldia>")))))
                return prefix+below;
            return below;
        }

        // BoreNotes writes the quantity to the upper row for multi-rim holes.
        // Other callouts can carry it separately in the dimension prefix.
        static bool MouthRows(int count,string upper,string lower,bool sink){
            var a=Compact(upper);
            const string pilot="<MOD-DIAM><hw-thruholedia><hw-thru>";
            if(a!=pilot && !(count>1 && (a==count+"x"+pilot || a==count+"X"+pilot || a==count+"×"+pilot)))
                return false;
            var b=Compact(lower);
            return sink ? b=="<HOLE-SINK><MOD-DIAM><hw-csdia>X<hw-csang>" :
                b=="<HOLE-SPOT><MOD-DIAM><hw-cbdia><HOLE-DEPTH><hw-cbdepth>";
        }
        internal static bool SinkDefinitions(string upper,string lower)=>MouthRows(1,upper,lower,true);
        static bool PlainVariablesMatch(Spec s,int count,string upper,string lower){
            if(s.Purpose!=HoleDesign.Use.Plain)return false;
            if(s.Type==Kind.Counterbore || s.Type==Kind.Countersink)
                return MouthRows(count,upper,lower,s.Type==Kind.Countersink);
            return ValidDefinition(s,upper,lower);
        }

        internal static string RearPilotRow(Spec s,HoleProfile measured){
            if(s.Type!=Kind.Counterbore || s.Face!=Side.Rear || s.Purpose!=HoleDesign.Use.Plain ||
               String.IsNullOrWhiteSpace(s.Basis) || measured==null || measured.Type!=HoleProfile.Shape.Counterbore ||
               !measured.Rear || !measured.Through || measured.Thickness!=s.Stock || measured.Walls.Length!=2 ||
               !(s.Stock>s.Depth && s.Depth>0 && s.Outer>s.Pilot && s.Pilot>0))
                throw new InvalidDataException("H47 反面沉孔缺少贯穿孔或加工依据。");
            var outer=measured.Walls[0];
            var pilot=measured.Walls[1];
            if(outer.Start!=0 || outer.End!=s.Depth || outer.A!=s.Outer || outer.B!=s.Outer ||
               pilot.Start!=s.Depth || pilot.End!=s.Stock || pilot.A!=s.Pilot || pilot.B!=s.Pilot)
                throw new InvalidDataException("H47 反面沉孔与贯穿孔的孔段不符。");
            return "<MOD-DIAM>"+Num(pilot.A)+" 贯穿";
        }

        // Printed precision can pad an exact diameter. Never round a wrong
        // size, remove a count, or strip a tolerance, thread or depth token.
        internal static string PlainThroughText(string text){
            var m=System.Text.RegularExpressions.Regex.Match(Compact(text),
                @"\A((?:[1-9][0-9]*[xX×])?<MOD-DIAM>)([0-9]+)(?:\.([0-9]+))?(?:完全)?贯穿\z");
            if(!m.Success)return text;
            string fraction=m.Groups[3].Value.TrimEnd('0');
            return m.Groups[1].Value.Replace("×","X").Replace("x","X")+m.Groups[2].Value+
                (fraction==""?"":"."+fraction)+"贯穿";
        }

        // Plain extruded cuts in 2021 expose a native diameter plus affixes.
        // A missing variable list by itself is never proof of an association.
        internal readonly struct CutCallout {
            readonly double diameter;
            readonly bool stockProfile,cone;
            readonly string prefix,suffix;
            internal CutCallout(double valueMm,string before,string after,bool stock=false,bool conical=false){
                cone=conical;
                stockProfile=stock;
                diameter=valueMm;prefix=Compact(before);suffix=Compact(after);
            }
            // A native conical cut supplies the driven mouth diameter only.
            // Keep that dimension and the through condition, and reject any
            // existing extra text before inserting the measured small end.
            internal bool TaperSource(Spec s,string upper,string lower)=>
                cone && !stockProfile && s.Type==Kind.Taper && diameter==s.Outer &&
                Compact(upper)=="" && Compact(lower)=="" && prefix=="<MOD-DIAM>" && suffix=="贯穿";
            // Checks the raw SW cut before editing the drawing. The native
            // sink symbol is an input observation only, never a chamfer label.
            internal bool CompoundSource(Spec s,string upper,string lower,string label){
                if(!BoundCompound(s) || stockProfile || diameter!=s.Outer ||
                   cone!=(s.EntryKind==HoleDesign.Entry.Chamfer) || Compact(lower)!="")return false;
                var top="<MOD-DIAM>"+Num(s.Pilot)+"贯穿";
                var before=(cone?"<HOLE-SINK>":"<HOLE-SPOT>")+"<MOD-DIAM>";
                var after=cone?"X"+Num(s.EntryAngle)+"°":"<HOLE-DEPTH>"+Num(s.Depth);
                string Norm(string value)=>NormalizeTap(Compact(value).Replace("×","X").Replace("x","X"));
                return Norm(upper)==top && prefix==before && Norm(suffix)==after &&
                    Norm(label)==top+before+Num(s.Outer)+after;
            }
            internal bool FlatSource(Spec s,string upper,string lower)=>
                !cone && !stockProfile && s.FlatBottom && diameter==s.Pilot &&
                Compact(upper)=="" && Compact(lower)=="" && prefix=="<MOD-DIAM>" &&
                suffix=="<HOLE-DEPTH>"+Num(s.Depth);
            internal bool ProfileMouth(Spec s,int count,string label,string upper,string lower){
                if(!s.SectionOnly || stockProfile || cone!=(s.Type==Kind.Taper) || count!=1 ||
                    diameter!=s.Outer)return false;
                string extra=Compact(ProfileSuffix(s));
                string side=s.Face==Side.Rear?"反面":"";
                string D(double d)=>"<MOD-DIAM>"+Num(d);
                string Z(double z)=>"<HOLE-DEPTH>"+Num(z);
                if(cone){
                    return Compact(upper)=="" && Compact(lower)==extra &&
                        prefix==side+"锥孔<MOD-DIAM>" && suffix=="/"+D(s.Pilot)+"贯穿" &&
                        label==prefix+Num(s.Outer)+suffix+extra;
                }
                if(!String.IsNullOrWhiteSpace(lower))return false;
                string before=side+"<HOLE-SPOT><MOD-DIAM>";
                string after=Z(s.Steps[0].End);
                string head=D(s.Pilot)+(s.Type==Kind.Shoulder?Z(s.Depth):"贯穿");
                if(s.Type==Kind.Stepped)
                    head+=String.Concat(s.Steps.Skip(1).Take(s.Steps.Length-2).Reverse().Select(w=>D(w.A)+Z(w.End)));
                string Flatten(string t)=>Compact(t).Replace("\r","").Replace("\n","");
                return Flatten(upper)==head && prefix==before && suffix==after+extra &&
                    Flatten(label)==head+before+Num(s.Outer)+after+extra;
            }
            internal bool RearMouth(Spec s,string label,string upper,string lower){
                return !stockProfile && !cone && s.Type==Kind.Counterbore && s.Face==Side.Rear &&
                    s.Purpose==HoleDesign.Use.Plain && !String.IsNullOrWhiteSpace(s.Basis) &&
                    s.Pilot>0 && s.Pilot<s.Outer && s.Depth>0 && s.Depth<s.Stock &&
                    diameter==s.Outer && Compact(upper)=="" && Compact(lower)=="" &&
                    prefix=="反面<MOD-DIAM>" && suffix=="<HOLE-DEPTH>"+Num(s.Depth) &&
                    label==prefix+Num(s.Outer)+suffix;
            }
            internal bool PinSource(Spec s,string upper,string lower){
                return !cone && s.Purpose==HoleDesign.Use.Pin && s.Type==Kind.Through && !s.NeedsSection &&
                    !String.IsNullOrWhiteSpace(s.Basis) && !String.IsNullOrWhiteSpace(s.Tolerance) &&
                    diameter>0 && diameter==s.Pilot && s.Nominal==diameter &&
                    Compact(upper)=="" && Compact(lower)=="" && prefix=="<MOD-DIAM>" && suffix=="贯穿";
            }
            // The two-cut drill keeps its native straight depth suffix.
            // Only the verified design angle is appended. The axial
            // section independently checks the wall, apex and remaining web.
            internal bool DrillCut(Spec s,int count,string upper,string lower,bool annotated){
                if(cone || stockProfile || s.Purpose!=HoleDesign.Use.Plain || s.Type!=Kind.Blind ||
                    !(s.TipHeight>0 && s.TipAngle>0 && s.Depth>0 && s.Stock>s.Depth+s.TipHeight) ||
                    String.IsNullOrWhiteSpace(s.Basis) || diameter!=s.Pilot || diameter<=0 || count<1 ||
                    Compact(upper)!="" || Compact(lower)!="")return false;
                string qty=count==1?"":count+"X";
                string side=annotated && s.Face==Side.Rear?"反面":"";
                return prefix.Replace("x","X").Replace("×","X")==qty+side+"<MOD-DIAM>" &&
                    suffix=="<HOLE-DEPTH>"+Num(s.Depth)+(annotated?Supplement(s):"");
            }
            internal bool Matches(Spec s,int count,string text,string upper,string lower){
                if(cone || s.Type==Kind.Countersink){
                    if(!cone || stockProfile || s.Type!=Kind.Countersink || count<1 ||
                       s.Purpose!=HoleDesign.Use.Plain || String.IsNullOrWhiteSpace(s.Basis) ||
                       !(s.Pilot>0 && s.Outer>s.Pilot && s.Depth>0 && s.Depth<s.Stock &&
                         s.EntryAngle>0 && s.EntryAngle<180) || diameter!=s.Outer ||
                       Compact(lower)!="" || text!=Expected(s,count))return false;
                    double measured=(s.Outer-s.Pilot)/(2*Math.Tan(s.EntryAngle*Math.PI/360));
                    string lead=count==1?"":count+"X";
                    return Math.Abs(measured-s.Depth)<1e-5 &&
                        Compact(upper).Replace("x","X").Replace("×","X")==lead+"<MOD-DIAM>"+Num(s.Pilot)+"贯穿" &&
                        prefix==(s.Face==Side.Rear?"反面":"")+"<HOLE-SINK><MOD-DIAM>" &&
                        suffix.Replace("×","X").Replace("x","X")=="X"+Num(s.EntryAngle)+"°";
                }
                if(s.Type==Kind.Blind && s.TipHeight>0)
                    return DrillCut(s,count,upper,lower,true) && text==Expected(s,count);
                if(s.FlatBottom){
                    string lead=count>1?count+"X":"";
                    return count>0 && !stockProfile && diameter==s.Pilot && Compact(upper)=="" &&
                        Compact(lower)==Supplement(s) && text==Expected(s,count) &&
                        prefix.Replace("x","X").Replace("×","X")==lead+(s.Face==Side.Rear?"反面":"")+"<MOD-DIAM>" &&
                        suffix=="<HOLE-DEPTH>"+Num(s.Depth);
                }
                if(s.Purpose==HoleDesign.Use.Pin){
                    if(count<1 || suffix!="贯穿"+Supplement(s) || text!=Expected(s,count))return false;
                    string pinQty=count==1?"":count+"X";
                    return Compact(upper)=="" && Compact(lower)=="" && s.Type==Kind.Through &&
                        !s.NeedsSection && !String.IsNullOrWhiteSpace(s.Basis) &&
                        !String.IsNullOrWhiteSpace(s.Tolerance) && diameter>0 && diameter==s.Pilot &&
                        s.Nominal==diameter && prefix.Replace("x","X").Replace("×","X")==pinQty+"<MOD-DIAM>";
                }
                if(s.Type==Kind.Through)text=PlainThroughText(text);
                if((stockProfile && s.Type!=Kind.Through) || count<1 || s.Purpose!=HoleDesign.Use.Plain || s.NeedsSection ||
                   diameter<=0 || diameter!=(s.HasMouth?s.Outer:s.Pilot) ||
                   !String.IsNullOrWhiteSpace(lower) || text!=Expected(s,count))return false;
                string qty=count==1?"":count+"X";
                string side=s.Face==Side.Rear?"反面":"";
                string depth="<HOLE-DEPTH>"+Num(s.Depth);
                string head=Compact(upper).Replace("x","X").Replace("×","X");
                string before=prefix.Replace("x","X").Replace("×","X");
                if(s.Type==Kind.Counterbore)
                    return head==qty+"<MOD-DIAM>"+Num(s.Pilot)+"贯穿" &&
                        before==side+"<HOLE-SPOT><MOD-DIAM>" && suffix==depth;
                if(head!="")return false;
                if(s.Type==Kind.Through)return before==qty+"<MOD-DIAM>" && (suffix=="贯穿" || suffix=="完全贯穿");
                return s.Type==Kind.Blind && before==qty+side+"<MOD-DIAM>" && suffix==depth;
            }
        }

        internal static bool LabelMatches(Spec s,int count,string label,string upper,string lower){
            if(count<1 || String.IsNullOrEmpty(label))return false;
            if(s.Purpose==HoleDesign.Use.Plain)
                return label==Expected(s,count) && PlainVariablesMatch(s,count,upper,lower);
            if(s.Purpose==HoleDesign.Use.Thread)label=NormalizeTap(label);
            // Never reuse a straight tap or sink on a cut entry. Only accept
            // an intact Wizard pair with live diameter and depth variables.
            if(s.Compound){
                if(!BoundCompound(s) || s.EntryKind!=HoleDesign.Entry.Protective ||
                   label!=Expected(s,count))return false;
                var head=(count>1?count+"X":"")+(s.Face==Side.Rear?"反面":"")+"<hw-threaddesc>";
                return Compact(upper).Replace("×","X").Replace("x","X")==head+s.HandSuffix &&
                    Compact(lower)=="<HOLE-SPOT><MOD-DIAM><hw-cbdia><HOLE-DEPTH><hw-cbdepth>";
            }
            if(PlateTapMatches(s,count,label,upper,lower))return true;
            // Legacy Wizard layouts do not verify hand. Never reuse one as a left-hand callout.
            if(s.LeftHand)return false;
            // Existing drawings may retain the full native Wizard layout.
            var order=Definition(s,upper,lower);
            if(order==Rows.Invalid)return false;
            if(order==Rows.Pin)return label==Expected(s,count);
            string prefix=(count>1?count+"X":"")+(s.Face==Side.Rear?"反面":"");
            string thread="M"+Num(s.Nominal)+"X"+Num(s.Pitch);
            string end=s.Type==Kind.Through?"贯穿":"<HOLE-DEPTH>"+Num(s.ThreadDepth);
            string pilot="<MOD-DIAM>"+Num(s.Pilot)+(s.Type==Kind.Through?"贯穿":"<HOLE-DEPTH>"+Num(s.Depth));
            if(order==Rows.ThreadFirst && Compact(lower).StartsWith("底孔",StringComparison.Ordinal))
                pilot="底孔"+pilot;
            bool Match(string separator){
                string tap=thread+separator+s.Tolerance+end;
                return label==prefix+(order==Rows.Thread?tap:order==Rows.ThreadFirst?tap+pilot:pilot+tap)+Supplement(s);
            }
            return Match("-") || (Compact(order==Rows.PilotFirst?lower:upper).StartsWith(
                "<hw-threaddesc><hw-threadclass>",StringComparison.Ordinal) && Match(""));
        }
    }
}
