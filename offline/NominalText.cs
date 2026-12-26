using System;
using System.Globalization;

namespace SWOffline.Layout {
    internal static class NominalText {
        // The supported plate workflow uses millimetres. Never accept a
        // thousands separator, exponent or trailing unit as a nominal number.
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
