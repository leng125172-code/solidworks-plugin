using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        static void LayerSeal(Draft d,bool create){
            VerifyDesignDigest(d.Document,SectionDesign.Layers,
                LayerRecord.Create(d.Layers,d.PartConfiguration,d.HoleStamp,d.Count,d.IsoMode),create,"G73");
        }

        // No preview state survives reopening. Recover each cut from its projected
        // line and actual hatch, then reuse the non-creating dimension readers.
        Dictionary<string,double> ReviewDeliveredLayers(IModelDoc2 doc,DrawingProfile profile,SheetZones zones){
            var drawing=(IDrawingDoc)doc;
            Require(zones!=null && drawing.GetEditSheet(),"G73 请匹配综合板图框并退出编辑图纸格式。");
            var views=new PlateViews(drawing,true,true);
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            var config=views.Main.ReferencedConfiguration;
            Require(SectionRoute(part,config,doc,true)==SectionDesign.Layers &&
                !part.GetSaveFlag() && config==part.ConfigurationManager.ActiveConfiguration.Name &&
                views.Side!=null && views.Iso!=null && Math.Abs(views.Main.ScaleDecimal-views.Side.ScaleDecimal)<1e-7,
                "G73 请核对综合板引用配置、模型保存状态及主侧轴测视图。");
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"G73 综合板须引用一个实体。");
            var plate=LayeredReader.Read(application,(IBody2)bodies[0],ModelHoleSchedule.HasSchedule(part,config));
            Require(plate!=null && (!plate.NeedsBack || views.Back!=null),"G73 综合板结构不匹配或缺少背视图。");
            if(plate.NeedsBack)PlateViews.CheckRearEdges(views.Main);
            if(profile.fourCorners || profile.fields.Count>0)TitleFields.Bind(doc,part,config,profile,false);
            var design=new ModelHoleSchedule.LayerDesign(part,config,plate);
            ModelHoleSchedule.SealCopy(doc,design.Stamp,false);
            var cuts=ExistingLayerCuts(views,plate)??Array.Empty<LayeredCutLayout>();
            LayeredCutCheck.Required(plate,cuts);
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(profile.widthMm,profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"G73 综合板视图越界、重叠或侵入图框。");
            var reopened=new Draft{Document=doc,Profile=profile,Layers=plate,PartConfiguration=config,
                HoleStamp=design.Stamp,Count=AllSignatures(views,doc.GetPathName()).Length,IsoMode=views.Iso.GetDisplayMode2()};
            // Match the stored shape to the newly read body before accepting
            // native marks. An equal dimension count cannot prove an equal arc.
            LayerSeal(reopened,false);
            CheckLayerCuts(views,plate,cuts,reopened,create:false);
            LayeredMarks.Apply(application,doc,views,plate,false,zones,profile.clearanceMm,design.Stamp);
            return LayerReferences(views,plate);
        }
    }
}
