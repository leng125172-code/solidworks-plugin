using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Select only by explicit configuration properties. A drawing digest may
    // confirm the selected branch, but cannot supply the missing design.
    internal static class SectionDesign {
        internal const string Layers="SWPlate_LayerDigest",Axial="SWPlate_AxialDigest",Shaft="SWPlate_ShaftDigest",
            Channel="SWPlate_ChannelDigest",Groove="SWPlate_UndercutDigest";
        static readonly string[] AxialFields={"SWP_EdgeFinish","SWP_Pocket","SWP_Raised",
            "SWP_Relief","SWP_Seal","SWP_Keyway"};
        // A punctuation-only placeholder cannot identify a design revision.
        internal static bool HasRevision(string value)=>!String.IsNullOrWhiteSpace(value) &&
            value==value.Trim() && !value.Any(char.IsControl) && value.Any(char.IsLetterOrDigit);
        internal static bool IsAxial(string n)=>AxialFields.Contains(n,StringComparer.OrdinalIgnoreCase);
        static string Family(string n){
            if(IsAxial(n))return Axial;
            if(n.Equals("SWP_Shaft",StringComparison.OrdinalIgnoreCase))return Shaft;
            if(n.Equals("SWP_Channel",StringComparison.OrdinalIgnoreCase))return Channel;
            if(n.Equals("SWP_Undercut",StringComparison.OrdinalIgnoreCase))return Groove;
            return null;
        }
        internal static string Route(string[] global,string[] config,string[] drawing,bool review){
            if(global.Any(n=>Family(n)!=null))
                throw new InvalidDataException("J13 剖面设计必须绑定到零件配置，不能放在文档级。");
            var records=config.Where(n=>Family(n)!=null).ToArray();
            var keys=new[]{Axial,Shaft,Channel,Groove}.Where(k=>drawing.Contains(k,StringComparer.OrdinalIgnoreCase)).ToArray();
            if(records.Length>1 || keys.Length>1 || records.Length!=0 && global.Concat(config).Any(n=>
                n.Equals("SWP_Holes",StringComparison.OrdinalIgnoreCase) || n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("J13 剖面设计、逐孔清单或交付摘要冲突。");
            // Layered plates derive geometry from the body and may also carry a hole schedule.
            if(drawing.Contains(Layers,StringComparer.OrdinalIgnoreCase)){
                if(keys.Length!=0 || records.Length!=0)
                    throw new InvalidDataException("J13 综合板摘要与其他剖面设计冲突。");
                return Layers;
            }
            string key=records.Length==0?null:Family(records[0]);
            if(keys.Length!=0 && key!=keys[0])
                throw new InvalidDataException("J13 交付摘要与当前零件设计类型不一致，请检查配置和设计记录。");
            if(review && key!=null && keys.Length==0)
                throw new InvalidDataException("J13 "+records[0]+" 缺少交付摘要 "+key+"。请核对原始设计，从补标入口重新复核。");
            return key;
        }
    }
}
