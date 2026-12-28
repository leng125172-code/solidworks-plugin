using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        bool ConfirmUndercut(UndercutProfile p,string config,string record){
            var info=record==null?"缺少 SWP_Undercut 设计记录，仅可预览。":UndercutDesign.Verify(p,config,record);
            var shape=p.Tee?$"T 形槽，底宽 {p.Bottom:0.###}，颈深 {p.NeckDepth:0.###}":
                $"燕尾槽，斜面与槽底夹角 {p.Angle:0.###}°";
            return Ask($"{shape}。口宽 {p.Opening:0.###}，总深 {p.Depth:0.###} mm。\r\n"+
                "请确认正 Z 面开口、沿 X 通长、从 Y 最小端定位。仅修改临时副本。\r\n"+info,
                "确认基准并预览")==DialogResult.OK;
        }

        void ExistingUndercut(IModelDoc2 doc,string source,PlateViews original,UndercutProfile p,DrawingProfile settings){
            var zones=MatchZones((IDrawingDoc)doc,settings);
            Require(zones!=null,"G44 请先匹配纸幅、图框和禁放区。");
            var config=original.Main.ReferencedConfiguration;
            var record=ReadGrooveRecord((IModelDoc2)original.Main.ReferencedDocument,config,p);
            if(DesignValue(doc,"",GrooveKey)!=null)VerifyDesignDigest(doc,GrooveKey,record,false,"G46");
            OpenPreviewCopy(doc,source,original,settings,p,()=>ConfirmUndercut(p,config,record),
                (draft,views)=>{draft.GrooveRecord=record;PopulateUndercut(draft,views,zones);});
        }

        static void VerifyUndercut(Draft d,PlateViews views){
            Require(views.Side!=null && views.Iso!=null &&
                d.Positions.SequenceEqual(views.Positions()) &&
                !d.Protected.Except(AllSignatures(views,d.Work)).Any(),"G44 视图或原有标注发生变化。");
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            Require(!part.GetSaveFlag() && part.ConfigurationManager.ActiveConfiguration.Name==views.Main.ReferencedConfiguration,
                "G44 请核对模型保存状态及配置。");
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1,"G44 需单实体槽板。");
            var actual=UndercutReader.Read((IBody2)bodies[0]);
            var p=d.Groove;
            double[] Geometry(UndercutProfile g)=>new[]{g.X0,g.X1,g.Y0,g.Y1,g.Z0,g.Z1,g.Center,g.Opening,g.Bottom,g.Depth,g.NeckDepth,g.Angle};
            Require(actual!=null && actual.Tee==p.Tee && Geometry(actual).Zip(Geometry(p),(a,b)=>Math.Abs(a-b)<1e-6).All(v=>v),
                "G44 槽轮廓或加工基准已变化，请重新生成预览。");
            UndercutMarks.Apply(d.Document,views,p,false);
        }

        void PopulateUndercut(Draft d,PlateViews views,SheetZones zones){
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var p=d.Groove;
            var model=(IModelDoc2)views.Main.ReferencedDocument;
            d.PartSource=model.GetPathName();
            d.PartConfiguration=views.Main.ReferencedConfiguration;
            Require(ReadGrooveRecord(model,d.PartConfiguration,p)==d.GrooveRecord,"G46 预览前设计变更。");
            if(views.Iso==null){
                var part=(IModelDoc2)views.Main.ReferencedDocument;
                var names=(string[])part.GetModelViewNames();
                var plan=SheetPlan.Choose(p.X1-p.X0,p.Y1-p.Y0,p.Z1-p.Z0,d.Profile.widthMm,d.Profile.heightMm,
                    zones,false,views.Main.ScaleDecimal);
                var iso=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[7],plan.IsoX*.001,plan.IsoY*.001,0);
                Require(iso!=null,"G44 无法生成轴测图。");
                iso.ScaleDecimal=plan.IsoScale;
                PlateViews.SetIsoLines(iso,d.Profile.isoHiddenLines);
                doc.ForceRebuild3(false);
                views=new PlateViews(drawing,allowSections:true);
                Require(!d.Positions.Except(views.Positions()).Any(),"G44 原有投影视图变化。");
                d.Positions=views.Positions();
            }
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"G44 槽视图越界或重叠。");
            UndercutMarks.Apply(doc,views,p,true);
            doc.ForceRebuild3(false);
            AddGrooveSection(d,views,zones);
            var complete=new PlateViews(drawing,allowSections:true);
            Require(!d.Positions.Except(complete.Positions()).Any(),"G44 原有投影视图变化。");
            d.Positions=complete.Positions();
            d.IsoMode=complete.Iso.GetDisplayMode2();
            VerifyUndercut(d,complete);
            VerifyGrooveCut(complete,p);
            d.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            d.Count=AllSignatures(complete,d.Work,d.ExpectedLabels).Length;
            d.Ready=true;
        }
    }
}
