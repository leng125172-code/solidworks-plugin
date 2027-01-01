using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        static string DesignValue(IModelDoc2 doc,string config,string key){
            var props=doc.Extension.get_CustomPropertyManager(config);
            int status=props.Get6(key,false,out var raw,out var value,out var resolved,out var linked);
            if(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent)return null;
            Require(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved &&
                !linked && !string.IsNullOrWhiteSpace(value) && raw==value,"C46 设计属性必须是已解析的固定文本。");
            return value;
        }

        static string ReadChannelRecord(IModelDoc2 part,string config,ChannelProfile profile){
            Require(part.ConfigurationManager.ActiveConfiguration.Name==config &&
                DesignValue(part,"","SWP_Channel")==null && DesignValue(part,"","SWP_Undercut")==null &&
                DesignValue(part,config,"SWP_Undercut")==null && !ModelHoleSchedule.HasSchedule(part,config),
                "C46 配置不一致、存在文档级通道属性或逐孔清单冲突。");
            string record=DesignValue(part,config,"SWP_Channel");
            if(record!=null)ChannelDesign.Verify(profile,config,record);
            return record;
        }

        const string ChannelKey=SectionDesign.Channel;
        static void ChannelSeal(IModelDoc2 doc,string record,bool create)=>
            VerifyDesignDigest(doc,ChannelKey,record,create,"C46");
        static void VerifyDesignDigest(IModelDoc2 doc,string key,string record,bool create,string code){
            string digest=ScheduleSeal.Digest(record);
            if(create && digest!=null && DesignValue(doc,"",key)==null)
                Require(doc.Extension.get_CustomPropertyManager("").Add3(key,
                    (int)swCustomInfoType_e.swCustomInfoText,digest,0)==0,code+" 无法保存设计摘要。");
            Require(DesignValue(doc,"",key)==digest,code+" 设计记录缺失、变更或交付摘要不符。");
        }

        static string[] CheckChannelDrawing(IModelDoc2 doc,Draft draft,out string summary){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true,allowTop:true);
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            var config=views.Main.ReferencedConfiguration;
            SectionRoute(part,config,doc,draft==null);
            Require(!part.GetSaveFlag() && File.Exists(part.GetPathName()) && part.ConfigurationManager.ActiveConfiguration.Name==config,
                "C45 请先保存并解析原零件配置。");
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"C45 需单实体通道板。");
            var profile=ChannelReader.Read(part,(IBody2)bodies[0]);
            Require(profile!=null,"C45 当前零件缺少通道。");
            var record=ReadChannelRecord(part,config,profile);
            if(draft==null)ChannelSeal(doc,record,false);
            else{
                Require(draft.Ready && draft.ChannelRecord==record && draft.PartSource==part.GetPathName() &&
                    draft.PartConfiguration==config && views.Positions().SequenceEqual(draft.Positions) &&
                    views.Iso!=null && views.Iso.GetDisplayMode2()==draft.IsoMode,"C45 预览、设计、视图或模型引用变化。");
                if(draft.Profile.fourCorners || draft.Profile.fields.Count>0)
                    TitleFields.Bind(doc,part,config,draft.Profile,false);
            }
            bool cross=profile.Channels.Length==2;
            var sections=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(views.Side!=null && views.Iso!=null && (views.Top!=null)==cross && sections.Length==1 &&
                ReferenceEquals(sections[0].GetBaseView(),cross?views.Side:views.Main),"C45 通道视图或剖视母视图不符。");
            var faces=CheckChannelCut(sections[0]);
            ChannelMarks.Add(doc,views.Main,views.Side,views.Top,profile,false,record);
            if(record!=null)Require(views.All.Sum(v=>PlateCoordinates.All(v).Count)==(cross?9:6),
                "C45 存在无法核实的额外通道尺寸。");
            summary=$"剖切线已核对。材料区域 {faces.Length} 块，合计 {faces.Sum(f=>f.Area):0.###} mm²。\r\n"+
                (record==null?"C46 缺少通道设计记录，尚未开放交付。":ChannelDesign.Verify(profile,config,record));
            if(draft==null)return null;
            var signatures=AllSignatures(views,draft.Work);
            Require(!draft.Protected.Except(signatures).Any(),"C41 原有尺寸已改变。");
            var zones=MatchZones(drawing,draft.Profile);
            Require(zones!=null,"C37 图框或纸幅不符。");
            var report=SheetReview.Read(drawing,zones,draft.Profile.clearanceMm,draft.ExpectedLabels);
            Require(report.Count==draft.Count && report.ViewCount==views.All.Count,"C45 尺寸或视图数量变化。");
            summary+="\r\n"+String.Join("\r\n",report.Findings.Take(4));
            return record!=null && report.Findings.Count==0?signatures:null;
        }

        void FinishChannel(Draft d){
            string[] approved=null;
            string message;
            try{
                Require(d.Ready,"C45 预览未完成，请放弃后重试。");
                approved=CheckChannelDrawing(d.Document,d,out message);
            }catch(InvalidDataException e){message=e.Message;}
            catch(Exception){message="C45 无法复核通道板，请核对或放弃副本。";}
            var answer=Ask("通道剖视预览\r\n"+message+(approved==null?"\r\n无法交付。":"\r\n请确认加工入口、尺寸和排版。\r\n"+d.Output),
                approved==null?null:PlatePrompts.Save,"继续调整",true,delivery:d);
            if(answer==DialogResult.Abort){
                if(Ask("删除本次通道预览副本及其修改？原件保留。","确认删除")==DialogResult.OK)CloseDraft(d);
                return;
            }
            if(approved==null || answer!=DialogResult.OK)return;
            void Verify(){
                Require(IsCurrent(d),"C45 请切回通道副本。");
                var current=CheckChannelDrawing(d.Document,d,out _);
                Require(current!=null && approved.SequenceEqual(current),"C45 复核后图纸已改变。");
            }
            DraftPair.Step("另存前复核通道",Verify);
            DraftPair.Step("核对并写入设计摘要",()=>ChannelSeal(d.Document,d.ChannelRecord,true));
            SaveFiles(d,()=>{Verify();ChannelSeal(d.Document,d.ChannelRecord,false);});
        }
    }
}
