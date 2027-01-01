using System;
using System.Globalization;
using System.Linq;

namespace SWOffline.Layout {
    internal static class NominalText {
        // Distinct from vertex-to-stock drill references: no rounding is
        // permitted for a web measured between two verified section edges.
        internal static string SectionEdgeKey(string label)=>"SectionEdgePair|"+label;
        internal static bool ExactSectionNumber(string[] parts,double metres){
            if(parts==null || parts.Length!=1 || string.IsNullOrWhiteSpace(parts[0]) || metres<=0)return false;
            string s=parts[0].Trim().Replace(',','.');
            if(s[0]=='.' || s[s.Length-1]=='.' || s.Any(c=>c!='.' && (c<'0' || c>'9')))return false;
            return Matches(s,metres);
        }
        internal static bool EdgeFinish(string[] parts,double metres,bool radial){
            if(!radial)return ExactSectionNumber(parts,metres);
            if(parts==null || parts.Length<1 || parts.Length>2 || parts.Any(string.IsNullOrWhiteSpace))return false;
            if(parts.Length==2 && parts[0].Trim()!="R")return false;
            var text=string.Concat(parts).Trim();
            return text.StartsWith("R",StringComparison.Ordinal) && ExactSectionNumber(new[]{text.Substring(1)},metres);
        }
        // Shaft and groove stock dimensions cannot carry a through-hole suffix.
        internal static bool PlainStock(string[] parts,double metres,bool diameter){
            if(parts==null || parts.Length<1 || parts.Length>2 || parts.Any(string.IsNullOrWhiteSpace) ||
                parts.Count(t=>t.Any(char.IsDigit))!=1 || metres<=0)return false;
            if(!diameter)return parts.Length==1 && Matches(parts[0],metres);
            var text=string.Concat(parts).Trim();
            foreach(string symbol in new[]{"<MOD-DIAM>","Ø","⌀"})
                if(text.StartsWith(symbol,StringComparison.Ordinal))return Matches(text.Substring(symbol.Length),metres);
            return false;
        }
        // Only a verified apex-to-stock reference may use the sheet's display
        // rounding. The model value remains independently checked at full precision.
        internal static bool DrillReference(string[] fragments,double metres,int digits,bool nativeParentheses=false){
            if(digits<0 || digits>8 || !Point.Finite(metres) || metres<=0)return false;
            double printed=Math.Round(metres*1000,digits,MidpointRounding.AwayFromZero);
            if(!Point.Finite(printed) || printed<=0)return false;
            if(Matches(fragments,printed*.001,true))return true;
            // SW 2021 sometimes draws the parentheses separately. Accept the
            // bare span only for a verified reference with its native flag set.
            return nativeParentheses && fragments?.Length==1 &&
                fragments[0]?.Trim().Replace(',','.')==printed.ToString("F"+digits,CultureInfo.InvariantCulture);
        }
        // Reference widths can have the suffix inside or outside the
        // parentheses. Never join separate numeric fragments into a new value.
        internal static bool Through(string[] fragments,double metres,bool reference){
            if(fragments==null || fragments.Length==0 || fragments.Length>4 ||
                fragments.Any(string.IsNullOrWhiteSpace) ||
                fragments.Count(s=>s.Any(char.IsDigit))!=1)return false;
            if(!reference)return string.Concat(fragments).TrimEnd().EndsWith("贯穿",StringComparison.Ordinal)
                && Matches(fragments,metres);
            var label=string.Concat(fragments).Trim();
            if(!label.StartsWith("(",StringComparison.Ordinal))return false;
            if(label.EndsWith("贯穿",StringComparison.Ordinal)){
                label=label.Substring(0,label.Length-2).TrimEnd();
                return label.EndsWith(")",StringComparison.Ordinal) && Matches(label.Substring(1,label.Length-2),metres);
            }
            if(!label.EndsWith(")",StringComparison.Ordinal))return false;
            var body=label.Substring(1,label.Length-2).TrimEnd();
            return body.EndsWith("贯穿",StringComparison.Ordinal) && Matches(body.Substring(0,body.Length-2),metres);
        }
        // The supported plate workflow uses millimetres. Never accept a
        // thousands separator, exponent or trailing unit as a nominal number.
        internal static bool Matches(string[] fragments,double metres,bool reference){
            if(!reference)return Matches(fragments,metres);
            if(fragments==null || fragments.Length<1 || fragments.Length>3)return false;
            int first=0,last=fragments.Length-1;
            if(fragments[first]?.Trim()=="(")first++;
            if(fragments[last]?.Trim()==")")last--;
            if(first!=last || string.IsNullOrWhiteSpace(fragments[first]))return false;
            var label=fragments[first].Trim();
            if(first==0){
                if(!label.StartsWith("(",StringComparison.Ordinal))return false;
                label=label.Substring(1);
            }
            if(last==fragments.Length-1){
                if(!label.EndsWith(")",StringComparison.Ordinal))return false;
                label=label.Substring(0,label.Length-1);
            }
            return Matches(label,metres);
        }
        internal static bool Matches(string[] fragments,double metres){
            if(fragments==null || fragments.Length==0 || fragments.Length>2)return false;
            if(fragments.Length==2)
                return fragments[1]?.Trim()=="贯穿" && Matches(fragments[0],metres);
            var label=fragments[0]?.Trim();
            if(label!=null && label.EndsWith("贯穿",StringComparison.Ordinal))
                label=label.Substring(0,label.Length-2);
            return Matches(label,metres);
        }
        internal static bool Matches(string text,double metres){
            if(string.IsNullOrWhiteSpace(text) || !Point.Finite(metres))return false;
            return double.TryParse(text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint |
                NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out var value) &&
                Math.Abs(value-metres*1000)<1e-9;
        }
    }
}
