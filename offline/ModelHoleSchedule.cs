using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class ModelHoleSchedule {
        // Re-read the solid at each review, after saving, and on reopen.
        // This route is only for fully scheduled plates with no section views.
        internal static BoreSectionAudit.Row[] CheckThreeViews(PlateViews views,BoreGeometry[] holes,string stamp){
            if(!SheetPlan.ThreeViewPlate(holes) || views.All.Count!=3 || views.Side==null || views.Iso==null ||
                views.Back!=null || views.All.Any(v=>v.GetDisplayMode2()!=(int)swDisplayMode_e.swHIDDEN_GREYED &&
                    !(v==views.Main && !DrillLayout.NeedsRear(holes) && v.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN)))
                throw new InvalidDataException("H31 请核对三视图、加工方向及隐藏线。");
            var front=new ViewEnvelope(views.Main);
            var side=new ViewEnvelope(views.Side);
            var iso=new ViewEnvelope(views.Iso);
            if(side.Left<=front.Right || Math.Abs(side.Top-front.Top)>.1 || Math.Abs(side.Bottom-front.Bottom)>.1 ||
               iso.Top>=side.Bottom || iso.Right<=side.Left || iso.Left>=side.Right)
                throw new InvalidDataException("H31 请将侧视图与主视图对齐，轴测图置于侧视图下方。");
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            string config=views.Main.ReferencedConfiguration;
            var bodies=((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            if(bodies?.Length!=1 || part.ConfigurationManager.ActiveConfiguration.Name!=config)
                throw new InvalidDataException("H31 无法确认当前配置的单一板件。");
            var body=(IBody2)bodies[0];
            var z=((object[])body.GetVertices()).Cast<IVertex>()
                .Select(v=>BoreGeometry.Mm(((double[])v.GetPoint())[2])).ToArray();
            return BoreSectionAudit.Check(BoreReader.ReadProfiles(body),holes,stamp,config,z.Max()-z.Min());
        }

        internal static void CheckThreadViews(PlateViews views,BoreGeometry[] holes){
            int declared=holes?.Count(b=>b.Size.Purpose==HoleDesign.Use.Thread)??0;
            foreach(var view in views.All){
                int count=view.GetCThreadCount();
                WizardTap.CheckCount(view.Name,count,declared);
                if(count==0 || (view!=views.Main && view!=views.Back))continue;
                var items=view.GetCThreads() as object[];
                if(items==null || items.Length!=count)
                    throw new InvalidDataException("H45 视图 "+view.Name+" 装饰螺纹对象数量变化。");
                var arcs=items.Select(item=>{
                    if(!(item is ICThread thread) || !(thread.GetAnnotation() is IAnnotation ann) ||
                        ann.IsDangling() || !(thread.GetDisplayData() is IDisplayData data))
                        throw new InvalidDataException("H45 视图 "+view.Name+" 装饰螺纹悬空或无法读取。");
                    int n=data.GetArcCount();
                    if(n<=0)throw new InvalidDataException("H45 视图 "+view.Name+" 无法核对装饰螺纹圆弧。");
                    return Enumerable.Range(0,n).Select(i=>data.GetArcAtIndex2(i) as double[]).ToArray();
                }).ToArray();
                WizardTap.CheckArcs(view.Name,holes,view.ModelToViewTransform.ArrayData as double[],arcs);
            }
        }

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
        internal static string Bind(IView view,BoreGeometry[] bores)=>
            Bind((IModelDoc2)view.ReferencedDocument,view.ReferencedConfiguration,bores,null,out _);

        // LayeredReader has already accounted for the other removed solids.
        // Keep the scheduled model-space copies separate from local cut geometry.
        internal sealed class LayerDesign {
            internal readonly BoreGeometry[] Bores;
            internal readonly string Stamp;
            internal readonly HoleDesign.Record[] Records;
            internal LayerDesign(IModelDoc2 part,string config,LayeredPlate plate){
                var bodies=((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
                Need(bodies!=null && bodies.Length==1,"分层板须为单实体。");
                Bores=plate.ModelBores(LayeredReader.Bounds((IBody2)bodies[0],-1));
                Stamp=Bind(part,config,Bores,plate.Thickness,out var records);
                Records=records;
            }
        }

        internal static bool HasSchedule(IModelDoc2 part,string config)=>
            Names(part.Extension.get_CustomPropertyManager("")).Length!=0 ||
            Names(part.Extension.get_CustomPropertyManager(config)).Length!=0;

        static Dictionary<string,string> ReadFields(IModelDoc2 doc,string config){
            Need(!String.IsNullOrWhiteSpace(config) && doc.ConfigurationManager.ActiveConfiguration.Name==config,
                "当前配置与工程图引用不符。");
            Need(Names(doc.Extension.get_CustomPropertyManager("")).Length==0,"逐孔清单必须保存在引用配置，不能使用文档级属性。");
            var props=doc.Extension.get_CustomPropertyManager(config);
            var names=Names(props);
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var name in names){
                int result=props.Get6(name,false,out var raw,out var value,out var resolved,out var linked);
                Need(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                    !linked && !String.IsNullOrWhiteSpace(value) && value==raw && !fields.ContainsKey(name),
                    "孔设计属性未解析或有链接，请核对 "+name);
                fields.Add(name,value);
            }
            return fields;
        }
        static string Stamp(Dictionary<string,string> fields){
            if(fields.Count==0)return null;
            return String.Join("\n",fields.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+"="+p.Value));
        }
        const string SealKey="SWPlate_HoleScheduleDigest";
        static string Stored(IModelDoc2 drawing){
            var props=drawing.Extension.get_CustomPropertyManager("");
            int result=props.Get6(SealKey,false,out var raw,out var value,out var resolved,out var linked);
            if(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent)return null;
            Need(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                !linked && value==raw && !String.IsNullOrWhiteSpace(value),"工程图逐孔摘要不可读。");
            return value;
        }
        internal static void CheckSeal(IModelDoc2 drawing,string previewStamp=null){
            var stored=Stored(drawing);
            if(stored==null && previewStamp==null)return;
            var main=new PlateViews((IDrawingDoc)drawing,true,true).Main;
            var current=Stamp(ReadFields((IModelDoc2)main.ReferencedDocument,main.ReferencedConfiguration));
            ScheduleSeal.Verify(stored,current);
            Need(previewStamp==null || previewStamp==current,"预览后逐孔设计已变化，请重新预览。");
        }
        internal static void SealCopy(IModelDoc2 drawing,string stamp,bool create){
            var stored=Stored(drawing);
            ScheduleSeal.Verify(stored,stamp);
            if(stamp==null)return;
            if(stored==null && create){
                var props=drawing.Extension.get_CustomPropertyManager("");
                Need(props.Add3(SealKey,(int)swCustomInfoType_e.swCustomInfoText,ScheduleSeal.Digest(stamp),0)==0,
                    "无法保存逐孔设计摘要。");
                stored=Stored(drawing);
            }
            Need(stored==ScheduleSeal.Digest(stamp),"交付副本缺少逐孔设计摘要。");
            CheckSeal(drawing);
        }

        internal static bool BlindOverrun(IWizardHoleFeatureData2 wizard,BoreGeometry.Spec size){
            if(size.Type!=BoreGeometry.Kind.Through || size.Face!=BoreGeometry.Side.Both ||
                !BoreGeometry.BoundTap(size) || wizard.Type!=(int)swWzdHoleTypes_e.swTapBlindCosmeticThread ||
                wizard.ThreadEndCondition!=(int)swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND)return false;
            double length=BoreGeometry.Mm(wizard.ThreadDepth),pilot=BoreGeometry.Mm(wizard.TapDrillDepth);
            return Point.Finite(length) && Point.Finite(pilot) && length>=size.Stock && pilot>size.Stock+1e-6 && pilot>=length &&
                BoreGeometry.Mm(wizard.TapDrillDiameter)==size.Pilot &&
                BoreGeometry.Mm(wizard.ThreadDiameter)==size.Nominal && wizard.ThreadClass==size.Tolerance;
        }

        // Check the owning feature of a measured cylindrical wall, not its
        // editable display name. Do not roll back the model or select faces.
        static void CheckWizardWalls(IBody2 body,HoleDesign.Record[] records,BoreGeometry[] bores=null){
            var verified=new HashSet<string>(StringComparer.Ordinal);
            foreach(IFace2 face in (object[])body.GetFaces()){
                var surface=(ISurface)face.GetSurface();
                if(!surface.IsCylinder())continue;
                var feature=face.GetFeature() as IFeature;
                string type=feature?.GetTypeName2();
                if(type=="ICE")type=feature.GetTypeName();
                if(type!="HoleWzd" && type!="AdvHoleWzd")continue;
                var axis=surface.CylinderParams as double[];
                Need(axis!=null && axis.Length>=7 && axis.All(Point.Finite) && Math.Abs(Math.Abs(axis[5])-1)<1e-8,
                    "异型孔轴线无效或不沿板厚方向。");
                double x=BoreGeometry.Mm(axis[0]),y=BoreGeometry.Mm(axis[1]);
                var record=records?.SingleOrDefault(r=>r.Site.X==x && r.Site.Y==y);
                string location=$"{record?.Site.Id} X={x} Y={y} mm";
                if(type=="AdvHoleWzd" || !(feature.GetDefinition() is IWizardHoleFeatureData2 wizard))
                    throw new InvalidDataException("H43 "+location+" 无法核对向导定义。");
                var kind=Enum.GetName(typeof(swWzdHoleTypes_e),wizard.Type);
                // Non-tapped types do not expose thread-specific properties.
                bool read=WizardTap.Tap(kind) && record?.Purpose==HoleDesign.Use.Thread;
                bool? cosmeticThrough=null;
                if(read && kind=="swTapThruCosmeticThread"){
                    var end=(swWzdHoleThreadEndCondition_e)wizard.ThreadEndCondition;
                    if(end!=swWzdHoleThreadEndCondition_e.swEndThreadTypeBLIND &&
                       end!=swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL)
                        throw new InvalidDataException("H43 "+location+" 装饰螺纹结束条件未核实。");
                    cosmeticThrough=end==swWzdHoleThreadEndCondition_e.swEndThreadTypeTHROUGH_ALL;
                }
                if(read && record.EntryKind!=HoleDesign.Entry.None){
                    var s=bores[Array.IndexOf(records,record)].Size;
                    if(!BoreGeometry.BoundCompound(s) || kind!="swTapThruCosmeticThread" ||
                        cosmeticThrough!=true || BoreGeometry.Mm(axis[6]*2)!=s.Pilot ||
                        BoreGeometry.Mm(wizard.ThruTapDrillDiameter)!=s.Pilot || verified.Contains(record.Site.Id))
                        throw new InvalidDataException("H43 "+location+" 下段孔壁与贯穿螺纹向导不一致。");
                }
                double? blindDrill=null;
                if(read && kind=="swTapBlindCosmeticThread" && record.Site.Profile.Through){
                    var index=Array.IndexOf(records,record);
                    if(!BlindOverrun(wizard,bores[index].Size))
                        throw new InvalidDataException("H43 "+location+" 无法核对超出板厚的盲孔向导底孔及牙深。");
                    blindDrill=BoreGeometry.Mm(wizard.TapDrillDepth);
                }
                WizardTap.Check(kind,read?wizard.FastenerSize:null,read?wizard.ThreadClass:null,
                    read?wizard.ThreadDiameter*1000:0,
                    read && kind!="swTapThruThreadThru"?wizard.ThreadDepth*1000:0,record,location,cosmeticThrough,blindDrill);
                if(read)verified.Add(record.Site.Id);
            }
            if(records!=null)WizardTap.CheckSites(records,verified);
        }

        internal static string Bind(IModelDoc2 doc,string config,BoreGeometry[] bores,double? thickness,
                           out HoleDesign.Record[] ordered){
            ordered=null;
            var part=(IPartDoc)doc;
            var body=(IBody2)((object[])part.GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<object>().Single();
            var fields=ReadFields(doc,config);
            if(fields.Count==0){
                CheckWizardWalls(body,null);
                Need(bores==null || !bores.Any(b=>b.Size.NeedsSection),"钻尖、锥形沉头、锥孔、锥底台肩或多级孔须提供相应的逐孔设计清单。");
                return null;
            }
            Need(bores!=null && bores.Length>0,"此结构尚不能核对逐孔设计，不能按普通孔交付。");
            Need(fields.Count==bores.Length+1,"属性数量与实际孔数不符，请清除失效记录。");
            var records=HoleSchedule.Read(k=>fields.TryGetValue(k,out var v)?v:null,config,bores.Length);
            var mapped=new HoleDesign.Record[bores.Length];
            var heights=BoreNotes.FaceHeights(body);
            foreach(var record in records){
                var id=record.Site.Id;
                var edge=part.GetEntityByName(id,(int)swSelectType_e.swSelEDGES) as IEdge;
                Need(edge!=null,"找不到命名孔口边 "+id);
                var matches=BoreNotes.OpeningMatcher(edge);
                var hits=Enumerable.Range(0,bores.Length).Where(i=>matches(bores[i],heights(bores[i].Size))).ToArray();
                Need(hits.Length==1 && mapped[hits[0]]==null,"孔口重复或加工面不符 "+id);
                mapped[hits[0]]=record;
            }
            if(thickness.HasValue)LayeredHoleSchedule.Apply(bores,thickness.Value,mapped,config);
            else{
                var axes=BoreReader.ReadProfiles(body,!bores.Any(b=>b.Size.NeedsSection) && ((object[])body.GetVertices()).Length==24);
                var sites=bores.Select((hit,i)=>new HoleDesign.Site(mapped[i].Site.Id,hit.X,hit.Y,
                    axes.Single(a=>a.X==hit.X && a.Y==hit.Y).Profile)).ToArray();
                HoleDesign.Group(sites,mapped,config,mapped[0].Revision);
                for(int i=0;i<bores.Length;i++)bores[i].Size=new BoreGeometry.Spec(bores[i].Size,mapped[i]);
            }
            CheckWizardWalls(body,mapped,bores);
            ordered=mapped;
            return Stamp(fields);
        }
    }
}
