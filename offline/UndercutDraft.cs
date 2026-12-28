using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        bool ConfirmUndercut(UndercutProfile p){
            var shape=p.Tee?$"T 形槽，底宽 {p.Bottom:0.###}，颈深 {p.NeckDepth:0.###}":
                $"燕尾槽，斜面与槽底夹角 {p.Angle:0.###}°";
            return Ask($"{shape}。口宽 {p.Opening:0.###}，总深 {p.Depth:0.###} mm。\r\n"+
                "请确认正 Z 面开口、沿 X 通长、从 Y 最小端定位。只在临时图中生成尺寸，复核后可放弃。",
                "确认基准并预览")==DialogResult.OK;
        }

        void ExistingUndercut(IModelDoc2 doc,string source,PlateViews original,UndercutProfile p,DrawingProfile settings){
            var zones=MatchZones((IDrawingDoc)doc,settings);
            Require(zones!=null,"G44 请先匹配纸幅、图框和禁放区。");
            OpenPreviewCopy(doc,source,original,settings,p,()=>ConfirmUndercut(p),
                (draft,views)=>PopulateUndercut(draft,views,zones));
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
                views=new PlateViews(drawing);
                Require(!d.Positions.Except(views.Positions()).Any(),"G44 原有投影视图变化。");
                d.Positions=views.Positions();
            }
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"G44 槽视图越界或重叠。");
            UndercutMarks.Apply(doc,views,p,true);
            doc.ForceRebuild3(false);
            VerifyUndercut(d,new PlateViews(drawing));
            d.Ready=true;
        }

        static string ReviewUndercut(Draft d){
            const string title="双端槽预览，尚未开放交付。\r\n";
            try{
                if(!d.Ready)return title+"G44 预览未完成，请放弃副本后重试。";
                var drawing=(IDrawingDoc)d.Document;
                VerifyUndercut(d,new PlateViews(drawing));
                var check=SheetReview.Read(drawing,d.Profile.Zones(),d.Profile.clearanceMm);
                return title+$"槽边关联已核对，共 {check.ViewCount} 个视图、{check.Count} 项尺寸。请复核加工面及排版。\r\n"+
                    String.Join("\r\n",check.Findings.Take(3));
            }catch(InvalidDataException e){return title+e.Message;}
            catch(Exception){return title+"G44 读取失败，请核对或放弃副本。";}
        }
    }
}
