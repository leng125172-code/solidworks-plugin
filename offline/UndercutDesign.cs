using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    // 1|config|revision|source|tee/dovetail|Z+|X|L|W|T|center from Ymin|opening|depth|bottom|neck
    // The dovetail ends with a single flank-to-floor angle instead of bottom and neck.
    internal static class UndercutDesign {
        static void Need(bool valid,string reason){
            if(!valid)throw new InvalidDataException("G46 "+reason);
        }
        static bool Identifier(string s)=>Regex.IsMatch(s,@"\A[\p{L}0-9][\p{L}0-9._-]*\z");
        static bool Matches(string token,double expected){
            return Regex.IsMatch(token,@"\A[0-9]+(?:\.[0-9]{1,6})?\z") &&
                double.TryParse(token,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number) &&
                Point.Finite(number) && number>0 && Math.Abs(number-expected)<=1e-6;
        }
        internal static string Verify(UndercutProfile p,string config,string record){
            Need(p!=null,"无法确认双端槽轮廓。");
            Need(!string.IsNullOrWhiteSpace(record) && !record.Any(char.IsControl),"缺少有效的双端槽设计依据。");
            var f=record.Split('|');
            Need(f.Length==(p.Tee?15:14) && f[0]=="1","双端槽记录版本或字段数有误。");
            Need(!string.IsNullOrWhiteSpace(config) && config.Trim()==config && f[1]==config,
                "双端槽设计与引用配置不符。");
            Need(Identifier(f[2]) && Identifier(f[3]),"请提供槽设计修订和来源编号。");
            Need(f[4]==(p.Tee?"tee":"dovetail"),"槽型与实体不符。");
            Need(f[5]=="Z+" && f[6]=="X","请核对正 Z 开口面及 X 通长方向。");
            Need(Matches(f[7],p.X1-p.X0) && Matches(f[8],p.Y1-p.Y0) && Matches(f[9],p.Z1-p.Z0),
                "板件长、宽或厚度与设计不符。");
            Need(Matches(f[10],p.Center-p.Y0),"槽中心距 Y 最小端的位置不符。");
            Need(Matches(f[11],p.Opening) && Matches(f[12],p.Depth),"槽口宽或总深与设计不符。");
            if(p.Tee)Need(Matches(f[13],p.Bottom) && Matches(f[14],p.NeckDepth),"T 形槽底宽或颈深与设计不符。");
            else Need(Matches(f[13],p.Angle),"燕尾槽斜面与槽底夹角不符。");
            var details=p.Tee?$"T 形槽底宽 {f[13]} mm，颈深 {f[14]} mm":$"燕尾槽斜面与槽底夹角 {f[13]}°";
            return $"配置 {config}，设计依据 {f[3]}，修订 {f[2]}。Z+ 面开口，沿 X 通长 {f[7]} mm。\r\n"+
                $"槽中心距 Y 最小端 {f[10]} mm，口宽 {f[11]} mm，总深 {f[12]} mm。{details}。";
        }
    }
}
