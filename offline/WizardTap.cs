using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    internal static class WizardTap {
        // A view may hide some threads. A count alone never confirms a site.
        internal static void CheckCount(string view,int visible,int declared){
            if(visible<0 || visible>declared)
                throw new InvalidDataException($"H44 视图 {view} 装饰螺纹数 {visible}，设计清单声明 {declared} 处，请逐孔核对。");
        }

        internal static bool Tap(string kind)=>kind!=null && kind.StartsWith("swTap",StringComparison.Ordinal);

        internal static void Check(string kind,string size,string grade,double nominalMm,double depthMm,
                                   HoleDesign.Record record,string location){
            void Need(bool ok,string reason){
                if(!ok)throw new InvalidDataException("H43 "+location+" "+reason);
            }
            if(!Tap(kind)){
                Need(kind!=null && (kind.StartsWith("swHole",StringComparison.Ordinal) ||
                    kind.StartsWith("swCounter",StringComparison.Ordinal) ||
                    kind=="swSimple" || kind=="swSimpleDrilled" || kind=="swTapered" || kind=="swTaperedDrilled"),
                    "异型孔向导类型未核实，不能按普通孔交付。");
                Need(record?.Purpose!=HoleDesign.Use.Thread,"异型孔向导未声明攻丝，逐孔清单却指定螺纹。");
                return;
            }
            Need(record?.Purpose==HoleDesign.Use.Thread && record.Site?.Profile!=null &&
                !String.IsNullOrWhiteSpace(record.Basis),"异型孔向导声明攻丝，请补齐当前配置的螺纹设计依据。");
            bool full=kind=="swTapThruThreadThru";
            bool through=full || kind=="swTapThru" || kind=="swTapThruCosmeticThread";
            Need(through || kind=="swTapBlind" || kind=="swTapBlindCosmeticThread",
                "此复合攻丝类型尚未核实。");
            Need(record.Site.Profile.Through==through,"底孔贯穿状态与向导不符。");
            Need(Point.Finite(nominalMm) && nominalMm>0 && Math.Abs(nominalMm-record.Nominal)<1e-6 &&
                !String.IsNullOrWhiteSpace(grade) && grade==record.Tolerance,"公称直径或内螺纹等级与向导不符。");
            // A size without pitch can corroborate the diameter only. Never
            // infer a coarse pitch. The schedule and native label must agree.
            var m=Regex.Match(size??"",@"\AM([0-9]+(?:[.,][0-9]+)?)(?: *[xX×] *([0-9]+(?:[.,][0-9]+)?))?\z");
            bool Number(string s,double value)=>double.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out var n) && n==value && n>0;
            Need(m.Success && Number(m.Groups[1].Value,record.Nominal) &&
                (!m.Groups[2].Success || Number(m.Groups[2].Value,record.Pitch)),
                "向导规格中的直径或螺距与清单不符。");
            Need(Point.Finite(depthMm) && (full && depthMm==0 || depthMm>0 &&
                Math.Abs(depthMm-record.ThreadDepth)<1e-6),"有效螺纹深度与向导不符。");
        }
    }
}
