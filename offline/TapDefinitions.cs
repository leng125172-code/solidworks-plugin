using System;

namespace SWOffline.Layout {
    internal sealed partial class BoreGeometry {
        // Strictly match the definition, not just the current rendered numbers.
        // A GB thread may precede its pilot, while ISO presents the pilot first.
        enum Rows { Invalid, Pin, Straight, Thread, ThreadFirst, PilotFirst }
        static string Compact(string s)=>(s??"").Replace(" ","").Replace("\t","");
        static Rows Definition(Spec s,string above,string below){
            string a=Compact(above),b=Compact(below);
            bool through=s.Type==Kind.Through;
            if(!through && s.Type!=Kind.Blind)return Rows.Invalid;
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
                string tail=through?"<hw-thru>":"<HOLE-DEPTH><hw-threaddepth>";
                return row=="<hw-threaddesc>-<hw-threadclass>"+tail ||
                    row=="<hw-threaddesc><hw-threadclass>"+tail ||
                    (s.Tolerance=="6H" && row=="<hw-threaddesc>-6H"+tail);
            }
            if(Thread(a) && b==pilot)return Rows.ThreadFirst;
            if(Thread(b) && a==pilot)return Rows.PilotFirst;
            if(through && Thread(a) && b=="")return Rows.Thread;
            return Rows.Invalid;
        }
        internal static bool ValidDefinition(Spec s,string upper,string lower)=>
            Definition(s,upper,lower)!=Rows.Invalid;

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

        internal static bool LabelMatches(Spec s,int count,string label,string upper,string lower){
            if(count<1 || String.IsNullOrEmpty(label))return false;
            if(s.Purpose==HoleDesign.Use.Plain)
                return label==Expected(s,count) && PlainVariablesMatch(s,count,upper,lower);
            var order=Definition(s,upper,lower);
            if(order==Rows.Invalid)return false;
            if(order==Rows.Pin)return label==Expected(s,count);
            string prefix=(count>1?count+"X":"")+(s.Face==Side.Rear?"反面":"");
            string thread="M"+Num(s.Nominal)+"X"+Num(s.Pitch);
            string end=s.Type==Kind.Through?"贯穿":"<HOLE-DEPTH>"+Num(s.ThreadDepth);
            string pilot="<MOD-DIAM>"+Num(s.Pilot)+(s.Type==Kind.Through?"贯穿":"<HOLE-DEPTH>"+Num(s.Depth));
            bool Match(string separator){
                string tap=thread+separator+s.Tolerance+end;
                return label==prefix+(order==Rows.Thread?tap:order==Rows.ThreadFirst?tap+pilot:pilot+tap)+Supplement(s);
            }
            return Match("-") || (Compact(order==Rows.PilotFirst?lower:upper).StartsWith(
                "<hw-threaddesc><hw-threadclass>",StringComparison.Ordinal) && Match(""));
        }
    }
}
