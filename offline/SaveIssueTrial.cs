using System.Text.RegularExpressions;

namespace SWOffline {
    // Probe only. Classify the product's own dialog after confirmation.
    // No raw document paths, user text or unknown exception messages in receipts.
    internal static class SaveIssueTrial {
        internal static string Classify(string message){
            var step=Regex.Match(message??"", @"\AG96 (另存前复核剖面|另存前复核通道|核对并写入设计摘要|保存临时工程图|复制工程图|导出PDF|导出DWG|导出DXF|复核导出结果|暂存和发布文件)失败（0x([A-F0-9]{8})）。请检查临时图和输出目录。\z");
            if(step.Success)return "G96/"+step.Groups[1].Value+"/"+step.Groups[2].Value;
            switch(message){
                case "副本保存失败或存在警告。":return "save-failed-or-warning";
                case "保存后副本状态已变化。":return "changed-after-save";
                case "副本状态已变化，未另存。":return "changed-before-export";
                case "交付副本已变化，请重新复核。":return "changed-before-publish";
                case "目标已存在或副本已切换，未覆盖。":return "target-or-copy-changed";
                case "交付文件与勾选的格式不一致，请检查导出结果。":return "file-set";
                case "工程图为空，未交付。":return "empty-drawing";
                case "PDF 文件头无效，未交付。":return "pdf-header";
                case "PDF 文件尾不完整，未交付。":return "pdf-trailer";
                case "操作未完成，请检查文件、权限及引用。":return "generic-command-error";
            }
            var export=Regex.Match(message??"", @"\A(PDF|DWG|DXF) 导出未通过（错误 (-?[0-9]{1,10})，警告 (-?[0-9]{1,10})）。本次未交付，请检查导出设置。\z");
            if(!export.Success || !int.TryParse(export.Groups[2].Value,out int error) ||
               !int.TryParse(export.Groups[3].Value,out int warning))return null;
            return export.Groups[1].Value+"-export/"+error+"/"+warning;
        }
    }
}
