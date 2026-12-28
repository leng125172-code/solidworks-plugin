using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class ModelHoleSchedule {
        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("H20 "+message);
        }
        static string[] Names(ICustomPropertyManager manager){
            var names=(manager.GetNames() as object[])?.Cast<string>().ToArray();
            Need(names!=null || manager.Count==0,"不能核实孔设计属性清单。");
            return (names??Array.Empty<string>()).Where(n=>n.Equals("SWP_Holes",StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        // Never silently route a partially configured schedule to geometry-only grouping.
        internal static string Bind(IView view,BoreGeometry[] bores){
            var doc=(IModelDoc2)view.ReferencedDocument;
            var config=view.ReferencedConfiguration;
            Need(!String.IsNullOrWhiteSpace(config) && doc.ConfigurationManager.ActiveConfiguration.Name==config,
                "当前配置与工程图引用不符。");
            Need(Names(doc.Extension.get_CustomPropertyManager("")).Length==0,"逐孔清单必须保存在引用配置，不能使用文档级属性。");
            var props=doc.Extension.get_CustomPropertyManager(config);
            var names=Names(props);
            if(names.Length==0){
                Need(bores==null || !bores.Any(b=>b.Size.NeedsSection),"钻尖、锥形沉头、锥孔、锥底台肩或多级孔须提供相应的逐孔设计清单。");
                return null;
            }
            Need(bores!=null && bores.Length>0,"此结构尚不能核对逐孔设计，不能按普通孔交付。");
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var name in names){
                int result=props.Get6(name,false,out var raw,out var value,out var resolved,out var linked);
                Need(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                    !linked && !String.IsNullOrWhiteSpace(value) && value==raw && !fields.ContainsKey(name),
                    "孔设计属性未解析或有链接，请核对 "+name);
                fields.Add(name,value);
            }
            Need(fields.Count==bores.Length+1,"属性数量与实际孔数不符，请清除失效记录。");
            var records=HoleSchedule.Read(k=>fields.TryGetValue(k,out var v)?v:null,config,bores.Length);
            var part=(IPartDoc)doc;
            var body=(IBody2)((object[])part.GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<object>().Single();
            var axes=BoreReader.ReadProfiles(body,!bores.Any(b=>b.Size.NeedsSection) && ((object[])body.GetVertices()).Length==24);
            var sites=new List<HoleDesign.Site>();
            foreach(var record in records){
                var id=record.Site.Id;
                var edge=part.GetEntityByName(id,(int)swSelectType_e.swSelEDGES) as IEdge;
                Need(edge!=null,"找不到命名孔口边 "+id);
                var hits=bores.Where(b=>BoreNotes.IsOpening(edge,b,BoreNotes.FaceZ(body,b.Size))).ToArray();
                Need(hits.Length==1,"孔口或加工面不符 "+id);
                var hit=hits[0];
                var axis=axes.Single(a=>a.X==hit.X && a.Y==hit.Y);
                sites.Add(new HoleDesign.Site(id,hit.X,hit.Y,axis.Profile));
                hit.Size=new BoreGeometry.Spec(hit.Size,record);
            }
            HoleDesign.Group(sites.ToArray(),records,config,records[0].Revision);
            return String.Join("\n",fields.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+"="+p.Value));
        }
    }
}
