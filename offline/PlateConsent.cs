using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Capture the model and scope the engineer actually saw, before creating a copy.
    internal sealed class PlateConsent {
        readonly string model,configuration;
        readonly int holes;
        internal readonly bool Notes;
        internal bool CoordinatesOnly=>holes>0 && !Notes;
        internal const string PreviewReason="H21 当前为含孔图纸的坐标预览，未确认全部孔注，无法交付。请放弃副本，核对每个孔的设计要求后重新出图。螺纹、配合等特殊要求未解析时请停止交付。";
        internal PlateConsent(string path,string config,int holeCount,bool notes){
            if(string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(config) || holeCount<0)
                throw new InvalidDataException("V18 请先保存并解析引用零件及配置。");
            model=path; configuration=config; holes=holeCount; Notes=notes;
        }
        internal static void CheckCoverage(string view,int requiredHoles,bool hasCallout){
            if(requiredHoles>0 && !hasCallout)
                throw new InvalidDataException($"H42 视图 {view} 有 {requiredHoles} 个孔需要孔注，当前未找到原生孔注。请核对设计要求后补标。");
        }
        internal static void CheckMark(string view,bool main,int count,bool callout,bool diameter){
            if(callout && count==0)
                throw new InvalidDataException($"H11 视图 {view} 没有匹配孔注的圆孔。");
            if(callout && !main)
                throw new InvalidDataException($"H12 视图 {view} 已有孔注，请核对跨视图重复标注。");
            if(!callout && diameter && count>0)
                throw new InvalidDataException($"H12 视图 {view} 已有直径尺寸，请核对是否与孔注重复。");
        }
        internal static void Side(bool present,string name){
            if(!present)throw new InvalidDataException($"V17 视图 {name} 缺少表达板厚的侧视图。请补充投影视图并保存后重试，未修改原图。");
        }
        internal void Check(string path,string config,string active,bool dirty,int count,bool delivery){
            if(delivery && (CoordinatesOnly || !Notes && count>0))
                throw new InvalidDataException(PreviewReason);
            if(dirty || !string.Equals(path,model,StringComparison.OrdinalIgnoreCase) ||
               config!=configuration || active!=configuration || count!=holes)
                throw new InvalidDataException("V18 引用零件、配置、保存状态或孔数已变化，请核对模型后重新预览。");
        }
        internal static void Unchanged(string[] approved,string[] actual){
            if(approved==null || approved.Length==0 || actual==null || !approved.SequenceEqual(actual))
                throw new InvalidDataException("V19 确认后尺寸或位置已改变，未发布，请重新复核。");
        }
    }
}
