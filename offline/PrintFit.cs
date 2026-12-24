using System;

namespace SWOffline.Layout {
    // Fit the full sheet without cropping or enlarging. The printer driver
    // may impose larger margins, so this is an estimate, not a print command.
    internal static class PrintFit {
        internal static double Factor(double width,double height,double paperWidth,double paperHeight,double margin){
            foreach(var size in new[]{width,height,paperWidth,paperHeight})
                if(!Point.Finite(size) || size<=0)throw new ArgumentOutOfRangeException(nameof(size));
            if(!Point.Finite(margin) || margin<0 || 2*margin>=Math.Min(paperWidth,paperHeight))
                throw new ArgumentOutOfRangeException(nameof(margin));
            double Fit(double a,double b)=>Math.Min((a-2*margin)/width,(b-2*margin)/height);
            return Math.Min(1,Math.Max(Fit(paperWidth,paperHeight),Fit(paperHeight,paperWidth)));
        }
        internal static string Summary(double width,double height,double minText,double mainWidth=0,double mainHeight=0,double sideWidth=0){
            if(!Point.Finite(minText) || minText<=0 || !Point.Finite(width) || !Point.Finite(height) || width<=0 || height<=0)
                return "无法估算打印字高，请检查打印预览。";
            double a3=Factor(width,height,420,297,5),a4=Factor(width,height,297,210,5);
            string Row(string paper,double factor){
                var main=mainWidth>0 && mainHeight>0?$"，主视图 {mainWidth*factor:0.#} × {mainHeight*factor:0.#} mm":"";
                var side=sideWidth>0?$"，侧宽 {sideWidth*factor:0.#} mm":"";
                return $"{paper} {factor:P0}　字高约 {minText*factor:0.00} mm"+main+side;
            }
            return $"最小标注字高 {minText:0.00} mm。整页适配估算（四周各留 5 mm，不放大）\r\n"+
                Row("A3",a3)+"\r\n"+Row("A4",a4)+"\r\n请核对打印预览。";
        }
    }
}
