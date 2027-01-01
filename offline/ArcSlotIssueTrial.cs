namespace SWOffline {
    // Controller diagnostics only. Never copy dialog content into evidence.
    internal static class ArcSlotIssueTrial {
        internal static string Reason(string line){
            const string prefix="S25 圆弧槽";
            if(line==null || !line.StartsWith(prefix,System.StringComparison.Ordinal))return null;
            string detail=line.Substring(prefix.Length);
            switch(detail){
                case "分布半径标识缺失或重复。":return "radius-label";
                case "当前只允许小于 180° 的单个贯穿槽，请核对加工面和圆心角。":return "unsupported";
                case "圆心标记重复、脱离轨道或关联错误。":return "center-link";
                case "槽宽重建后内外轨道量取位置不符。":return "width-rails";
                case "外轨道选择失败。":return "outer-select";
                case "圆心角选择的轨道或切点不符。":return "angle-picks";
                case "圆心角创建返回错误。":return "angle-api";
                case "内轨道选择失败。":return "center-select";
                case "轨道圆心标记创建失败。":return "center-create";
                case "圆心十字线与轨道中心不符。":return "center-cross";
                case "圆心标记位置不可读。":return "center-position";
                case "圆心标记成组或缺少注解。":return "center-group";
                case "缺少关联轨道圆心标记。":return "center-missing";
                case "重建后主视图没有圆心标记。":return "center-empty";
                case "重建后主视图仅有其他位置的标记。":return "center-other";
                case "轨道标记仅匹配视图局部坐标。":return "center-local";
                case "轨道标记位置与图纸圆心不符。":return "center-offset";
                case " X 圆心或起始端坐标关联不符。":return "x-ordinate";
                case " Y 圆心或起始端坐标关联不符。":return "y-ordinate";
                case "标注定位后圆心标记失效。":return "center-after-ordinates";
                case "已有尺寸引用了不同轨道或端部，请先复核。":return "conflict";
                case "圆心标记已失效。":return "center-lost";
            }
            foreach(string name in new[]{"分布半径","槽宽","圆心角"}){
                if(!detail.StartsWith(name,System.StringComparison.Ordinal))continue;
                string role=name=="分布半径"?"radius":name=="槽宽"?"width":"angle";
                switch(detail.Substring(name.Length)){
                    case "缺失、重复、覆盖或数值不符。":return role+"-existing";
                    case "选择未命中全部关联对象。":return role+"-select";
                    case "无法创建原生尺寸。":return role+"-create";
                    case "重建后模型引用不符。":return role+"-references";
                    case "重建后标注样式或可见性不符。":return role+"-style";
                    case "重建后显示数据不完整。":return role+"-display";
                    case "重建后尺寸类型不符。":return role+"-type";
                    case "重建后实测值不符。":return role+"-value";
                    case "重建后数值或贯穿文字不符。":return role+"-suffix";
                    case "重建后角度值或文字不符。":return role+"-degrees";
                    case "重建后起点终点或圆心不符。":return role+"-points";
                    case "重建后未能确认实际引用、数值和显示。":return role+"-rebuild";
                    case "排版后关联丢失。":return role+"-layout";
                }
            }
            return "unclassified";
        }
    }
}
