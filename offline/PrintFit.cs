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
            double shortEdge=Math.Min(width,height),longEdge=Math.Max(width,height);
            bool Is(double a,double b)=>Math.Abs(shortEdge-a)<.1 && Math.Abs(longEdge-b)<.1;
            string original=Is(210,297)?"A4":Is(297,420)?"A3":"自定义纸幅";
            string Row(string paper,double factor){
                var main=Point.Finite(mainWidth) && Point.Finite(mainHeight) && mainWidth>0 && mainHeight>0?
                    $"，主视图 {mainWidth*factor:0.#} × {mainHeight*factor:0.#} mm":"";
                var side=Point.Finite(sideWidth) && sideWidth>0?$"，侧宽 {sideWidth*factor:0.#} mm":"";
                return $"{paper}　最小标注字高约 {minText*factor:0.00} mm"+main+side;
            }
            var actual=Row($"{original} {width:0.##} × {height:0.##} mm，实际大小 100%",1);
            var note="请关闭适应纸张，预览确认图框未裁切，试印后核对已知长度。";
            if(Is(210,297))return actual+"\r\n"+note;
            double a4=Factor(width,height,297,210,5);
            return actual+"\r\n"+note+(a4>=1?"":"\r\n"+
                Row($"A4 适配约 {a4*100:0.#}%（四周留 5 mm，仅对照）",a4));
        }
    }
}
