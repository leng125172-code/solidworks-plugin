using System;
using System.IO;
using System.Collections.Generic;
using SWOffline.Layout;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Profiles {
    internal static class TitleFields {
        static string Value(IModelDoc2 part,string config,string property,bool optional=false){
            foreach(var name in new[]{config,""}){
                string raw,value;
                bool resolved,linked;
                int result=part.Extension.get_CustomPropertyManager(name).Get6(property,false,out raw,out value,out resolved,out linked);
                if(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent)continue;
                if(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                   !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl))return value;
                throw new InvalidDataException("标题栏属性为空或未解析，请检查 "+property);
            }
            if(optional)return null;
            throw new InvalidDataException("零件缺少标题栏属性 "+property);
        }

        // Only show the fields needed to identify the current part. Existing
        // template bindings remain authoritative and are verified again at save.
        internal static string Identity(IModelDoc2 part,string config,DrawingProfile profile){
            if(!string.Equals(part.ConfigurationManager.ActiveConfiguration.Name,config,StringComparison.Ordinal))
                return "";
            var number=profile.fields.FirstOrDefault(f=>f.numberPosition=="底部" || f.target.Trim()=="图号");
            var name=profile.fields.FirstOrDefault(f=>f.target.Trim()=="名称");
            var rows=new List<string>();
            foreach(var key in new[]{number?.property.Trim()??"图号/规格",name?.property.Trim()??"名称"}.Distinct()){
                try{
                    var value=Value(part,config,key,true);
                    if(value!=null)rows.Add(key+"　"+value);
                }catch(InvalidDataException){rows.Add(key+"　请核对未解析的属性");}
            }
            return rows.Count==0?"":"零件属性　"+string.Join("　",rows)+"\r\n";
        }

        static bool Matches(INote note,string target){
            var text=note.GetText()?.Trim();
            return text=="“"+target+"”" || text=="\""+target+"\"" ||
                   note.TagName==target || note.GetName()==target;
        }

        static TitleCell Bounds(INote note,string target){
            var b=note.GetExtent() as double[];
            if(b==null || b.Length!=6 || b.Any(v=>double.IsNaN(v) || double.IsInfinity(v)) ||
               b[0]>=b[3] || b[1]>=b[4])
                throw new InvalidDataException("T01 标题栏文字范围不可读，请检查 "+target);
            return new TitleCell{x=b[0]*1000,y=b[1]*1000,width=(b[3]-b[0])*1000,height=(b[4]-b[1])*1000};
        }

        internal static void ReviewReopened(IModelDoc2 doc,DrawingProfile profile){
            if(profile.fields.Count==0)return;
            var sheet=(IView)((IDrawingDoc)doc).GetFirstView();
            IModelDoc2 source=null;
            string config=null;
            for(var v=(IView)sheet?.GetNextView();v!=null;v=(IView)v.GetNextView()){
                var part=v.ReferencedDocument as IModelDoc2;
                string name=v.ReferencedConfiguration;
                if(!(part is IPartDoc) || string.IsNullOrWhiteSpace(name) ||
                   (source!=null && (!ReferenceEquals(part,source) || name!=config)))
                    throw new InvalidDataException("T04 无法确认唯一的标题栏零件和配置，请核对视图 "+v.Name+"。");
                source=part;
                config=name;
            }
            if(source==null)throw new InvalidDataException("T04 未找到标题栏引用的零件视图。");
            Bind(doc,source,config,profile,false);
        }

        internal static void Bind(IModelDoc2 doc,IModelDoc2 part,string config,DrawingProfile p,bool create){
            if(p.fields.Count==0)return;
            var drawing=(IDrawingDoc)doc;
            if(!drawing.GetEditSheet() || drawing.GetSheetCount()!=1 || (create && doc.GetPathName()!=""))
                throw new InvalidDataException("请返回新建工程图的图纸编辑状态。");
            if(part.ConfigurationManager.ActiveConfiguration.Name!=config)
                throw new InvalidDataException("零件配置已切换，请重新出图。");
            var fields=p.fields.Select(m=>new {m.numberPosition,explicitCell=m.cell,cell=m.cell??(p.fourCorners?CornerProfile.Area(p,m):null),target=m.target.Trim(),property=m.property.Trim(),
                value=Value(part,config,m.property.Trim())}).ToArray();
            drawing.EditTemplate();
            try{
                if(drawing.GetEditSheet())throw new InvalidDataException("无法访问图纸格式。");
                var notes=(((IView)drawing.GetFirstView()).GetNotes() as object[]??Array.Empty<object>()).Cast<INote>().ToArray();
                // Resolve the whole format before writing. A tag and a name can
                // otherwise assign the same note to two different properties.
                var owners=new Dictionary<INote,string>();
                var bindings=fields.Select(m=>{
                    string link="$PRPSHEET:\""+m.property+"\"";
                    var hits=notes.Where(n=>create?Matches(n,m.target):n.PropertyLinkedText==link && (n.TagName==m.target || (p.fourCorners && n.GetName()==m.target))).ToArray();
                    if(hits.Length!=1)throw new InvalidDataException($"标题栏字段 {m.target} 匹配 {hits.Length} 项，请检查图框。");
                    var note=hits[0];
                    if(owners.TryGetValue(note,out string other))
                        throw new InvalidDataException($"T02 {other} 和 {m.target} 指向同一条注释，请分开设置。");
                    owners.Add(note,m.target);
                    if(!string.IsNullOrEmpty(m.numberPosition) && !CornerProfile.CorrectAngle(m.numberPosition,note.Angle))
                        throw new InvalidDataException("请在图纸格式中设置左上图号旋转 180°、底部图号正向。");
                    return new {m,note,link};
                }).ToArray();
                var occupied=new Dictionary<INote,TitleCell>();
                foreach(var b in bindings){
                    var m=b.m;
                    if(create){
                        b.note.TagName=m.target;
                        b.note.PropertyLinkedText=b.link;
                        continue;
                    }
                    if(b.note.GetText()!=m.value)
                        throw new InvalidDataException("标题栏显示与模型属性不符，请核对 "+m.target);
                    if(m.cell==null)continue;
                    var box=Bounds(b.note,m.target);
                    if(!m.cell.Contains(box.x,box.y,box.x+box.width,box.y+box.height))
                        throw new InvalidDataException("T01 标题栏文字越界，请检查 "+m.target+" 的属性值和模板文字区。");
                    occupied.Add(b.note,box);
                }
                if(!create && p.fourCorners){
                    foreach(var n in notes)
                        if(!occupied.ContainsKey(n) && !string.IsNullOrWhiteSpace(n.GetText()))
                            occupied.Add(n,Bounds(n,"图纸格式注释"));
                    foreach(var b in bindings){
                        // Reserve explicit text cells, not the entire shared title block.
                        var zone=b.m.explicitCell??occupied[b.note];
                        foreach(var pair in occupied){
                            if(ReferenceEquals(pair.Key,b.note) || !zone.Overlaps(pair.Value))continue;
                            string label=owners.TryGetValue(pair.Key,out string name)?name:"其他图框文字";
                            throw new InvalidDataException($"T03 {b.m.target} 与{label}重叠，请检查旧值或重复注释。");
                        }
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
