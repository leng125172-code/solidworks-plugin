using System;
using System.IO;
using System.Linq;
using DialogResult=System.Windows.Forms.DialogResult;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        LayeredSheet PlanLayers(LayeredPlate p,DrawingProfile profile,PlateViews views){
            Point? Center(IView view){
                if(view==null)return null;
                var b=new ViewEnvelope(view);
                return new Point((b.Left+b.Right)/2,(b.Top+b.Bottom)/2);
            }
            try{
                if(views!=null)Require(Math.Abs(views.Main.ScaleDecimal-views.Side.ScaleDecimal)<1e-7,
                    "G54 已有主视与侧视比例不同，请先核对。");
                var plan=LayeredSheet.Choose(p.Width,p.Height,p.Thickness,p.NeedsBack,
                    profile.widthMm,profile.heightMm,profile.Zones(),profile.autoScale,
                    views?.Main.ScaleDecimal??profile.scaleNumerator/profile.scaleDenominator,
                    Center(views?.Main),Center(views?.Side),Center(views?.Iso),views?.Iso?.ScaleDecimal??1,
                    Center(views?.Back),views?.Back?.ScaleDecimal??1);
                var pinned=views==null?null:ExistingLayerCuts(views,p);
                plan.Cuts=LayeredCutLayout.Plan(p,plan,profile.widthMm,profile.heightMm,profile.Zones(),pinned);
                if(plan.Cuts==null && views==null && profile.autoScale){
                    foreach(double scale in new[]{.75,2d/3,.5}){
                        if(scale>=plan.Scale || Math.Max(p.Width,p.Height)*scale<55)continue;
                        LayeredSheet alternate;
                        try{alternate=LayeredSheet.Choose(p.Width,p.Height,p.Thickness,p.NeedsBack,
                            profile.widthMm,profile.heightMm,profile.Zones(),false,scale);}
                        catch(InvalidDataException){continue;}
                        alternate.Cuts=LayeredCutLayout.Plan(p,alternate,profile.widthMm,profile.heightMm,profile.Zones());
                        if(alternate.Cuts!=null)return alternate;
                    }
                }
                LayeredCutCheck.Required(p,plan.Cuts);
                return plan;
            }catch(InvalidDataException e){ConfirmLayers(p,null,e.Message);return null;}
        }

        void ExistingLayers(IModelDoc2 doc,string source,PlateViews views,LayeredPlate plate,DrawingProfile settings){
            var zones=MatchZones((IDrawingDoc)doc,settings);
            if(zones==null){ConfirmLayers(plate,null,"G54 请匹配纸幅及图框后再预览。");return;}
            var plan=PlanLayers(plate,settings,views);
            if(plan==null)return;
            var design=new ModelHoleSchedule.LayerDesign((IModelDoc2)views.Main.ReferencedDocument,
                views.Main.ReferencedConfiguration,plate);
            OpenPreviewCopy(doc,source,views,settings,null,()=>ConfirmLayers(plate,plan,design:design),
                (draft,layout)=>{
                    draft.HoleStamp=design.Stamp;
                    PopulateLayers(draft,layout,plan,zones);
                },plate);
        }

        void PopulateLayers(Draft d,PlateViews views,LayeredSheet plan,SheetZones zones){
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            d.PartSource=part.GetPathName();
            d.PartConfiguration=views.Main.ReferencedConfiguration;
            Require(!String.IsNullOrWhiteSpace(d.PartSource) && !part.GetSaveFlag(),"G57 请先保存引用零件。");
            LayeredCutCheck.Required(d.Layers,plan.Cuts);
            var names=(string[])part.GetModelViewNames();
            IView Add(int index,Point pos,double scale){
                Require(names.Length>index,"G57 标准投影视图缺失。");
                var v=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],pos.X*.001,pos.Y*.001,0);
                Require(v!=null && ReferenceEquals(v.ReferencedDocument,part) &&
                    v.ReferencedConfiguration==views.Main.ReferencedConfiguration,"G57 新投影视图未引用相同零件配置。");
                v.ScaleDecimal=scale;
                Require(Math.Abs(v.ScaleDecimal-scale)<1e-7,"G57 视图比例设置失败。");
                return v;
            }
            if(views.Iso==null)PlateViews.SetIsoLines(Add(7,plan.Iso,plan.IsoScale),d.Profile.isoHiddenLines);
            else if(d.Profile.applyIsoToExisting)PlateViews.SetIsoLines(views.Iso,d.Profile.isoHiddenLines);
            if(d.Layers.NeedsBack && views.Back==null)Add((int)swStandardViews_e.swBackView,plan.Rear,plan.RearScale);
            if(d.Layers.NeedsBack)PlateViews.ShowRearEdges(views.Main);
            doc.ForceRebuild3(false);
            d.LayerCuts=plan.Cuts;
            AddLayerCuts(doc,views.Main,d.Layers,d.LayerCuts);
            var layout=new PlateViews(drawing,true,true);
            CheckLayerCuts(layout,d.Layers,d.LayerCuts);
            Require(layout.Iso!=null && (!d.Layers.NeedsBack || layout.Back!=null) &&
                !d.Positions.Except(layout.Positions()).Any(),"G57 原视图位置变化或缺少正确的背视投影。");
            var boxes=layout.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) &&
                    zones.Conflict(new[]{boxes[i]},5)==null && !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),
                    "G57 投影视图越界或重叠。");
            d.Positions=layout.Positions();
            d.IsoMode=layout.Iso.GetDisplayMode2();
            d.LayerWarnings=LayeredMarks.Apply(application,doc,layout,d.Layers,true,zones,d.Profile.clearanceMm,d.HoleStamp,
                widthInfo:d.WidthInfo);
            d.LayerWarnings+=CheckLayerCuts(layout,d.Layers,d.LayerCuts,d,true);
            doc.ForceRebuild3(false);
            int crowded=0;
            CheckLayers(d,dim=>crowded++);
            d.LayerWarnings=Math.Max(d.LayerWarnings,crowded);
            d.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            d.Count=AllSignatures(new PlateViews(drawing,true,true),d.Work,d.ExpectedLabels).Length;
            if(DesignValue(doc,"",SectionDesign.Layers)!=null)LayerSeal(d,false);
            d.Ready=true;
        }

        // Called only after the native section witnesses and exact counts pass.
        // Only the verified vertex-to-stock references may use rounded values.
        static System.Collections.Generic.Dictionary<string,double> LayerReferences(PlateViews views,LayeredPlate plate){
            if(plate.ArcSlots.Length==1)return ArcSlotMarks.RadiusReferences(views,plate.ArcSlots[0]);
            bool axial=plate.Bores.Any(b=>b.Size.NeedsSection);
            var values=new System.Collections.Generic.Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var v in views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView))
            foreach(var dim in PlateCoordinates.All(v)){
                string label=SheetReview.Label(v,dim.GetNameForSelection());
                if(dim.ShowParenthesis){
                    var refs=((IAnnotation)dim.GetAnnotation()).GetAttachedEntities3() as object[];
                    if(refs!=null && refs.Length==2 && refs.All(r=>r is IEdge))
                        label=NominalText.SectionEdgeKey(label);
                    else if(!axial || refs==null || !refs.Any(r=>r is IVertex))continue;
                }else{
                    if(!axial)continue;
                    var text=DisplayReader.Read(dim).Text.Select(t=>t.Text).ToArray();
                    var value=dim.GetDimension2(0).SystemValue;
                    if(!StepWitness.DiameterText(text,value,false) && !StepWitness.DiameterText(text,value,true))continue;
                }
                Require(!values.ContainsKey(label),"G67 轴剖尺寸标识重复。");
                values.Add(label,dim.GetDimension2(0).SystemValue);
            }
            return values.Count==0?null:values;
        }

        System.Collections.Generic.Dictionary<string,double> CheckLayers(Draft d,Action<IDisplayDimension> pendingWidth=null){
            Require(pendingWidth==null || !d.Ready,"G57 已完成初排，请重新复核。");
            var drawing=(IDrawingDoc)d.Document;
            Require(IsCurrent(d) && drawing.GetSheetCount()==1 && drawing.GetEditSheet(),"G57 请返回单页预览副本。");
            if(d.Profile.fourCorners)Require(MatchZones(drawing,d.Profile)!=null,"G57 四角模板与纸幅或图框不符。");
            var layout=new PlateViews(drawing,true,true);
            Require(layout.Iso!=null && layout.Side!=null && layout.Iso.GetDisplayMode2()==d.IsoMode &&
                (!d.Layers.NeedsBack || layout.Back!=null) && layout.Positions().SequenceEqual(d.Positions) &&
                !d.Protected.Except(AllSignatures(layout,d.Work)).Any(),"G57 请核对原标注、视图位置和显示模式。");
            if(d.Layers.NeedsBack)PlateViews.CheckRearEdges(layout.Main);
            var model=(IModelDoc2)layout.Main.ReferencedDocument;
            Require(!model.GetSaveFlag() && model.GetPathName()==d.PartSource && layout.Main.ReferencedConfiguration==d.PartConfiguration &&
                model.ConfigurationManager.ActiveConfiguration.Name==layout.Main.ReferencedConfiguration,
                "G57 模型或配置已改变。");
            SectionRoute(model,d.PartConfiguration,d.Document);
            if(d.Ready && DesignValue(d.Document,"",SectionDesign.Layers)!=null)LayerSeal(d,false);
            if(d.Profile.fourCorners)TitleFields.Bind(d.Document,model,d.PartConfiguration,d.Profile,false);
            var bodies=((IPartDoc)model).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"G57 当前模型不是单实体。");
            var current=LayeredReader.Read(application,(IBody2)bodies[0],ModelHoleSchedule.HasSchedule(model,d.PartConfiguration));
            Require(d.Layers.Matches(current),"G57 槽层、余厚或外形已变化，请重新预览。");
            CheckLayerCuts(layout,current,d.LayerCuts,d);
            LayeredMarks.Apply(application,d.Document,layout,current,false,d.Profile.Zones(),d.Profile.clearanceMm,d.HoleStamp,pendingWidth,d.WidthInfo);
            return LayerReferences(layout,current);
        }

        // A fresh read allows manual positioning but never a missing or substituted dimension.
        string[] ReviewSections(Draft d,out string summary){
            Require(d.Ready && d.ExpectedLabels!=null && d.Count>0,"G57 预览未完成，请放弃后重试。");
            System.Collections.Generic.Dictionary<string,double> refs=null;
            if(d.Axial!=null)CheckAxial(d);else refs=CheckLayers(d);
            var drawing=(IDrawingDoc)d.Document;
            var zones=MatchZones(drawing,d.Profile);
            Require(zones!=null,"G57 请核对当前纸幅和图框。");
            var views=new PlateViews(drawing,true,true);
            var model=(IModelDoc2)views.Main.ReferencedDocument;
            if(d.Axial==null && !d.Profile.fourCorners && d.Profile.fields.Count>0)
                TitleFields.Bind(d.Document,model,d.PartConfiguration,d.Profile,false);
            var check=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,d.ExpectedLabels,layered:true,drillRefs:refs,drillDigits:d.Profile.decimals);
            Require(check.Count==d.Count,"G57 尺寸数量已变化，请核对新增或缺失项。");
            if(d.Axial!=null){
                summary=$"{d.Axial.Name}复核　{check.ViewCount} 个视图，{check.Count} 项尺寸。已核对设计记录、剖切位置及尺寸引用。\r\n"+
                    $"请复核设计版本 {d.Axial.Record.Split('|')[2]}，主视比例 {SheetPlan.Ratio(views.Main.ScaleDecimal)}。\r\n";
            }else{
                var plate=d.Layers;
                string depth=d.LayerCuts.Length>0?$"已复核 {d.LayerCuts.Length} 个剖面的深度引用。括号内尺寸仅供参考。阶梯孔深度从大端面起算，锥孔核对两端直径。":
                    "当前结构未规划剖视，请核对剖面需求。";
                summary=$"综合板尺寸复核　{check.ViewCount} 个视图，{check.Count} 项尺寸，{plate.Bores.Count(b=>!b.Size.SectionOnly)} 条独立孔注，{plate.Bores.Count(b=>b.Size.SectionOnly)} 个复杂孔由轴剖标注。初排待调 {d.LayerWarnings} 项。\r\n{depth}\r\n";
            }
            if(d.Layers!=null && d.Layers.Bores.Length>0)
                summary+=d.HoleStamp==null?"孔用途按预览时人工确认的普通孔复核。\r\n":
                    "已核对逐孔清单、加工面及螺纹和配合要求，请确认依据有效。\r\n";
            if(Directory.Exists(d.Output) || File.Exists(d.Output))
                throw new InvalidDataException(summary+"G71 目标已存在，未覆盖。"+d.Output);
            if(check.Findings.Count>0)
                throw new InvalidDataException(summary+$"有 {check.Findings.Count} 项需处理，无法交付。请使用“复核当前图纸”定位。\r\n"+
                    String.Join("\r\n",check.Findings.Take(3)));
            Require(Point.Finite(check.MinTextMm) && check.MinTextMm>0,"G57 标注字高无法核对。");
            var front=new ViewEnvelope(views.Main);var side=new ViewEnvelope(views.Side);
            summary+=PrintFit.Summary(d.Profile.widthMm,d.Profile.heightMm,check.MinTextMm,
                front.Right-front.Left,front.Top-front.Bottom,side.Right-side.Left);
            return AllSignatures(views,d.Work);
        }

        void FinishSections(Draft d){
            string message;
            string[] approved=null;
            try{
                approved=ReviewSections(d,out message);
                message+="\r\n请按设计资料核对加工面、基准、孔槽用途、公差、遗漏、遮挡和标题栏。信息不足请返回。"+
                    "\r\n另存成功后关闭临时副本。保存位置\r\n"+d.Output;
            }catch(InvalidDataException e){message=e.Message;}
            catch(Exception){message="G57 无法核对尺寸或投影，请放弃副本后重试。";}
            var answer=Ask(message,approved==null?null:PlatePrompts.Save,"继续调整",true,delivery:d);
            if(answer==DialogResult.Abort){
                if(Ask("删除本次剖视预览及其修改？原件保留。","确认删除")==DialogResult.OK)CloseDraft(d);
                return;
            }
            if(answer!=DialogResult.OK || approved==null)return;
            void Verify(){
                Require(IsCurrent(d) && approved.SequenceEqual(ReviewSections(d,out _)),
                    "G72 复核后尺寸、位置或副本已变化，请重新确认。");
            }
            DraftPair.Step("另存前复核剖面",Verify);
            DraftPair.Step("核对并写入设计摘要",()=>{
                if(d.Axial!=null)VerifyDesignDigest(d.Document,AxialKey,d.Axial.Record,true,"J13");
                else LayerSeal(d,true);
            });
            SaveFiles(d,()=>{
                Verify();
                if(d.Axial!=null)VerifyDesignDigest(d.Document,AxialKey,d.Axial.Record,false,"J13");
                else LayerSeal(d,false);
                Require(IsCurrent(d) && !d.Document.GetSaveFlag(),"G72 导出后副本有未保存的更改。");
            });
        }
    }
}
