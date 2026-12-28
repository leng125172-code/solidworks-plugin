using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Profiles {
    internal static class TitleFields {
        static string Value(IModelDoc2 part,string config,string property){
            foreach(var name in new[]{config,""}){
                string raw,value;
                bool resolved,linked;
                int result=part.Extension.get_CustomPropertyManager(name).Get6(property,false,out raw,out value,out resolved,out linked);
                if(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent)continue;
                if(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                   !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl))return value;
                throw new InvalidDataException("标题栏属性为空或未解析，请检查 "+property);
            }
            throw new InvalidDataException("零件缺少标题栏属性 "+property);
        }

        static bool Matches(INote note,string target){
            var text=note.GetText()?.Trim();
            return text=="“"+target+"”" || text=="\""+target+"\"" ||
                   note.TagName==target || note.GetName()==target;
        }

        internal static void Bind(IModelDoc2 doc,IModelDoc2 part,string config,DrawingProfile p,bool create){
            if(p.fields.Count==0)return;
            var drawing=(IDrawingDoc)doc;
            if(!drawing.GetEditSheet() || drawing.GetSheetCount()!=1 || (create && doc.GetPathName()!=""))
                throw new InvalidDataException("请返回新建工程图的图纸编辑状态。");
            if(part.ConfigurationManager.ActiveConfiguration.Name!=config)
                throw new InvalidDataException("零件配置已切换，请重新出图。");
            var fields=p.fields.Select(m=>new {m.numberPosition,cell=m.cell??(p.fourCorners?CornerProfile.Area(p,m):null),target=m.target.Trim(),property=m.property.Trim(),
                value=Value(part,config,m.property.Trim())}).ToArray();
            drawing.EditTemplate();
            try{
                if(drawing.GetEditSheet())throw new InvalidDataException("无法访问图纸格式。");
                var notes=(((IView)drawing.GetFirstView()).GetNotes() as object[]??Array.Empty<object>()).Cast<INote>().ToArray();
                foreach(var m in fields){
                    string link="$PRPSHEET:\""+m.property+"\"";
                    var hits=notes.Where(n=>create?Matches(n,m.target):n.PropertyLinkedText==link && (n.TagName==m.target || (p.fourCorners && n.GetName()==m.target))).ToArray();
                    if(hits.Length!=1)throw new InvalidDataException($"标题栏字段 {m.target} 匹配 {hits.Length} 项，请检查图框。");
                    if(!string.IsNullOrEmpty(m.numberPosition) && !CornerProfile.CorrectAngle(m.numberPosition,hits[0].Angle))
                        throw new InvalidDataException("请在图纸格式中设置左上图号旋转 180°、底部图号正向。");
                    if(create){
                        hits[0].TagName=m.target;
                        hits[0].PropertyLinkedText=link;
                    }else if(hits[0].GetText()!=m.value)
                        throw new InvalidDataException("标题栏显示与模型属性不符，请核对 "+m.target);
                    else if(m.cell!=null){
                        var bounds=hits[0].GetExtent() as double[];
                        if(bounds==null || bounds.Length!=6 ||
                           !m.cell.Contains(bounds[0]*1000,bounds[1]*1000,bounds[3]*1000,bounds[4]*1000))
                            throw new InvalidDataException("T01 标题栏文字越界或范围不可读，请检查 "+m.target+" 的属性值和模板文字区。");
                    }
                }
            }finally{drawing.EditSheet();}
            if(create){
                doc.ForceRebuild3(false);
                Bind(doc,part,config,p,false);
            }
        }
    }
}
