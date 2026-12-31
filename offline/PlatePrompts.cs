using System;
using System.Collections.Generic;

namespace SWOffline.Layout {
    internal static class PlatePrompts {
        internal const string Preview="预览尺寸";
        internal const string Annotate="标尺寸和孔注";
        internal const string Save="另存所选文件";
        internal const string SwFile="SW 工程图（SLDDRW）";
        internal const string PdfFile="PDF 文档";
        internal const string DwgFile="CAD 图纸（DWG）";
        internal const string DxfFile="CAD 交换图（DXF）";
        internal const string Discard="删除临时副本";
        internal const string Next="调整好后，在副本中再点一次“出图、补标与另存”。";
        internal const string Datum="请确认坐标原点在左下角，左边为 X 零点，下边为 Y 零点。";
        internal const string PreviewOnly="H21 这份副本只预览尺寸，未确认孔注，无法交付。\r\n"+
            "请先核对加工面、螺纹和配合。需要另存时，先保留你要用的修改，再点“删除临时副本”，回到原文件重新选择“标尺寸和孔注”。";
        static string Options(string check)=>
            "“标尺寸和孔注”　"+check+"\r\n“预览尺寸”　跳过孔注。图中有孔时，不能用插件另存。";
        internal static string NewPart(string name,string profile,string ratio,double height,int digits,
                                       string paperReason,string titleCheck){
            var rows=new List<string>{
                $"从零件 {name} 新建工程图，原零件保持不变。",
                $"模板 {profile}　主视图和侧视图比例 {ratio}　字高 {height:0.##} mm　小数位数 {digits}"};
            if(!String.IsNullOrWhiteSpace(paperReason))rows.Add(paperReason);
            rows.Add("");
            rows.Add("请确认标准正视图朝向加工正面。"+Datum);
            rows.Add(Options("请先核对孔的加工面、螺纹、配合和公差。"));
            rows.Add("");
            rows.Add(titleCheck+"\r\n"+Next);
            return String.Join("\r\n",rows);
        }
        internal static string Existing(string view,int holes,int openings,bool window,bool scheduled,
                                         string profile,double gap,string sideInfo){
            var items=new List<string>();
            if(openings>0)items.Add($"{openings} 个"+(window?"圆角通窗":"腰形通槽"));
            if(holes>0)items.Add($"{holes} 个圆孔");
            string work=window?"补标窗边坐标、圆角和贯穿要求。":
                openings>0?"补标两端圆心位置、槽宽和贯穿要求。":"补齐缺少的外形和孔位坐标。";
            var rows=new List<string>{
                $"在原图旁创建临时副本，保留原图和已有标注。\r\n{view}　{String.Join("、",items)}　模板 {profile}　标注间距 {gap:0.##} mm",
                "",Datum,work+sideInfo};
            if(holes>0){
                rows.Add("");
                rows.Add(Options(scheduled?"按设计清单分组。请核对清单版本和加工面。":
                    "仅适用于已确认的普通孔。有螺纹、配合或特殊公差时，请先核对设计要求。"));
            }
            rows.Add("");
            rows.Add(Next);
            return String.Join("\r\n",rows);
        }
        internal static string Added(int total,int coordinates,int notes,int openings,bool window,int thickness){
            var parts=new List<string>();
            void Add(string name,int n){if(n>0)parts.Add(name+" "+n+" 项");}
            Add("坐标",coordinates);Add("孔注",notes);Add(window?"开窗圆角":"槽宽",openings);Add("板厚",thickness);
            return $"图上共有 {total} 项尺寸。"+(parts.Count==0?"":"本次新增"+String.Join("、",parts)+"。");
        }
    }
}
