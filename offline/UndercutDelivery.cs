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
        const string GrooveKey=SectionDesign.Groove;
        static string ReadGrooveRecord(IModelDoc2 part,string config,UndercutProfile p){
            Require(part.ConfigurationManager.ActiveConfiguration.Name==config &&
                DesignValue(part,"","SWP_Undercut")==null && !ModelHoleSchedule.HasSchedule(part,config) &&
                DesignValue(part,config,"SWP_Channel")==null && DesignValue(part,"","SWP_Channel")==null,
                "G46 配置不一致，存在文档级槽记录或冲突的孔道设计。");
            var record=DesignValue(part,config,"SWP_Undercut");
            if(record!=null)UndercutDesign.Verify(p,config,record);
            return record;
        }

        internal static double VerifyGrooveCut(PlateViews views,UndercutProfile p)=>
            VerifySingleCut(views,LayeredSections.Undercut(p),p.Z1-p.Z0);

        static double VerifySingleCut(PlateViews views,LayeredSections cut,double thickness){
            var sections=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(sections.Length==1 && ReferenceEquals(sections[0].GetBaseView(),views.Main),
                "G45 需要唯一的主视图指定剖视。");
            var view=sections[0];
            var section=(IDrSection)view.GetSection();
            var origin=LayerOrigin(views.Main);
            Require(!string.IsNullOrWhiteSpace(section.GetLabel()) && DrillLayout.Printable(cut,thickness,view.ScaleDecimal),
                "G45 剖视标识缺失或比例过小。");
            LayeredCutCheck.Line(SectionLineOnSheet(views.Main,section),LayerProject(views.Main,origin,cut.Start),
                LayerProject(views.Main,origin,cut.End));
            var m=view.ModelToViewTransform.ArrayData as double[];
            LayeredCutCheck.Orientation(cut,m,m!=null && m.Length>7 && Math.Abs(m[7])>.5,view.ScaleDecimal);
            LayeredHatches.Verify(view,cut,thickness,origin);
            return cut.Area;
        }

        void AddGrooveSection(Draft d,PlateViews views,SheetZones zones)=>
            AddSingleCut(d,views,zones,LayeredSections.Undercut(d.Groove),d.Groove.Z1-d.Groove.Z0);

        void AddSingleCut(Draft d,PlateViews views,SheetZones zones,LayeredSections cut,double thickness){
            if(views.All.Any(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)){
                VerifySingleCut(views,cut,thickness);
                return;
            }
            var occupied=views.All.Select(v=>new ViewEnvelope(v).Box).ToList();
            foreach(var dim in views.All.SelectMany(PlateCoordinates.All)){
                var mark=new Mark(dim,DisplayReader.Read(dim));
                Require(mark.Review.Count==0,"G45 无法确认已有尺寸范围。");
                occupied.AddRange(mark.Text);occupied.AddRange(mark.Lines);
            }
            var cuts=new[]{cut};
            var plan=DrillLayout.Plan(cuts,thickness,occupied.ToArray(),
                d.Profile.widthMm,d.Profile.heightMm,zones,d.Profile.clearanceMm);
            Require(plan!=null,"G45 剖视没有可用空间，请调整视图位置或纸幅。");
            var label=views.Details.Count==0?null:DetailLayout.NextLabel(
                views.Details.Select(v=>((IDetailCircle)v.GetDetail()).GetLabel()));
            AddNativeCuts(d.Document,views.Main,cuts,plan,label);
        }

        static string[] CheckGroove(IModelDoc2 doc,Draft d,out string message){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true);
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            var config=views.Main.ReferencedConfiguration;
            SectionRoute(part,config,doc,d==null);
            Require(views.Side!=null && views.Iso!=null && !part.GetSaveFlag() && File.Exists(part.GetPathName()) &&
                part.ConfigurationManager.ActiveConfiguration.Name==config,"G44 检查视图、零件保存状态及配置。");
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"G44 需单实体槽板。");
            var p=UndercutReader.Read((IBody2)bodies[0]);
            Require(p!=null,"G44 双端槽已缺失。");
            var record=ReadGrooveRecord(part,config,p);
            if(d==null){
                VerifyDesignDigest(doc,GrooveKey,record,false,"G46");
                UndercutMarks.Apply(doc,views,p,false);
            }else{
                Require(d.Ready && d.GrooveRecord==record && d.PartSource==part.GetPathName() &&
                    d.PartConfiguration==config && views.Iso.GetDisplayMode2()==d.IsoMode,"G44 槽板引用或设计已变化。");
                VerifyUndercut(d,views);
                if(d.Profile.fourCorners || d.Profile.fields.Count>0)TitleFields.Bind(doc,part,config,d.Profile,false);
            }
            double area=VerifyGrooveCut(views,p);
            message=$"槽边关联已核对，横剖材料面积 {area:0.###} mm²。\r\n"+
                (record==null?"G46 缺少 SWP_Undercut，尚未开放交付。":UndercutDesign.Verify(p,config,record));
            var signatures=AllSignatures(views,doc.GetPathName());
            Require(signatures.Length==(p.Tee?8:7),"G44 存在未核对的额外尺寸。");
            if(d==null)return null;
            var zones=MatchZones(drawing,d.Profile);
            Require(zones!=null,"G44 请核对纸幅和图框。");
            var report=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,d.ExpectedLabels);
            Require(report.Count==d.Count && report.ViewCount==4,"G44 视图或尺寸数量变化。");
            message+="\r\n"+String.Join("\r\n",report.Findings.Take(4));
            return record!=null && report.Findings.Count==0?signatures:null;
        }

        void FinishUndercut(Draft d){
            string[] approved=null;
            string message;
            try{
                Require(d.Ready,"G44 预览未完成，请放弃后重试。");
                approved=CheckGroove(d.Document,d,out message);
            }catch(InvalidDataException e){message=e.Message;}
            catch(Exception){message="G44 读取失败，请核对或放弃副本。";}
            var answer=Ask("双端槽预览\r\n"+message+(approved==null?"\r\n无法交付。":"\r\n请复核加工面和排版。\r\n"+d.Output),
                approved==null?null:PlatePrompts.Save,"继续调整",true,delivery:d);
            if(answer==DialogResult.Abort){
                if(Ask("删除本次槽预览副本及其修改？原件保留。","确认删除")==DialogResult.OK)CloseDraft(d);
                return;
            }
            if(approved==null || answer!=DialogResult.OK)return;
            void Verify(){
                Require(IsCurrent(d),"G44 请先切回槽板副本。");
                var current=CheckGroove(d.Document,d,out _);
                Require(current!=null && approved.SequenceEqual(current),"G44 确认后槽板图纸发生变化。");
            }
            Verify();
            VerifyDesignDigest(d.Document,GrooveKey,d.GrooveRecord,true,"G46");
            SaveFiles(d,()=>{Verify();VerifyDesignDigest(d.Document,GrooveKey,d.GrooveRecord,false,"G46");});
        }
    }
}
