using System;
using System.IO;
using System.Linq;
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
                plan.Cuts=LayeredCutLayout.Plan(p,plan,profile.widthMm,profile.heightMm,profile.Zones());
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
            OpenPreviewCopy(doc,source,views,settings,null,()=>ConfirmLayers(plate,plan),
                (draft,layout)=>PopulateLayers(draft,layout,plan,zones),plate);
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
            d.LayerWarnings=LayeredMarks.Apply(application,doc,layout,d.Layers,true,zones,d.Profile.clearanceMm);
            d.LayerWarnings+=CheckLayerCuts(layout,d.Layers,d.LayerCuts,d,true);
            doc.ForceRebuild3(false);
            CheckLayers(d);
            d.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            d.Count=AllSignatures(new PlateViews(drawing,true,true),d.Work,d.ExpectedLabels).Length;
            d.Ready=true;
        }

        void CheckLayers(Draft d){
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
            if(d.Profile.fourCorners)TitleFields.Bind(d.Document,model,d.PartConfiguration,d.Profile,false);
            var bodies=((IPartDoc)model).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"G57 当前模型不是单实体。");
            var current=LayeredReader.Read(application,(IBody2)bodies[0]);
            Require(d.Layers.Matches(current),"G57 槽层、余厚或外形已变化，请重新预览。");
            CheckLayerCuts(layout,current,d.LayerCuts,d);
            LayeredMarks.Apply(application,d.Document,layout,current,false,d.Profile.Zones(),d.Profile.clearanceMm);
        }

        string ReviewLayers(Draft d){
            const string title="综合板尺寸预览，尚未开放交付。\r\n";
            try{
                Require(d.Ready,"G57 预览未完成，请放弃后重试。");
                CheckLayers(d);
                var check=SheetReview.Read((IDrawingDoc)d.Document,d.Profile.Zones(),d.Profile.clearanceMm,d.ExpectedLabels);
                Require(check.Count==d.Count,"G57 综合板尺寸数量已变化，请核对新增或缺失项。");
                string depth=d.LayerCuts.Length>0?$"已复核 {d.LayerCuts.Length} 个剖面的深度引用。括号内余厚仅供参考。":
                    "当前结构未规划剖视，请核对剖面需求。";
                int windows=d.Layers.Sites.Count(s=>s.Layers.Any(l=>l.Window!=null));
                if(windows>0)depth+=$" 已核对 {windows} 组矩形开口的四角半径及贯穿状态。";
                if(d.Layers.Bores.Length>0)depth+=$" 已逐孔核对 {d.Layers.Bores.Length} 条孔注及孔口关联，未合并同径孔。";
                return title+$"已核对外形、板厚、坐标、开口、槽端距及开口槽长引用。共 {check.ViewCount} 个视图、{check.Count} 项尺寸。"+
                    $"复核发现 {check.Findings.Count} 项。初排时 {d.LayerWarnings} 项未确认避让。请复核斜槽角度、燕尾槽端面和排版。{depth}\r\n"+String.Join("\r\n",check.Findings.Take(3));
            }catch(InvalidDataException e){return title+e.Message;}
            catch(Exception){return title+"G57 无法核对尺寸或投影，请放弃副本后重试。";}
        }
    }
}
