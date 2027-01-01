using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;
using Environment=System.Environment;

namespace SWOffline {
    public sealed partial class Probe {
        public int CanDraft(){
            try{return !reviewing && (application?.IActiveDoc2 is IAssemblyDoc || application?.IActiveDoc2 is IPartDoc || application?.IActiveDoc2 is IDrawingDoc)?1:0;}
            catch{return 0;}
        }

        // Only for new unsaved drawings. A template or first-view auto-scale
        // can otherwise leave the title block showing the previous sheet scale.
        internal static void SyncNewSheet(IModelDoc2 doc,ISheet sheet,IView main,IView side,IView iso,SheetPlan plan){
            Require(doc.GetPathName()=="" && doc is IDrawingDoc drawing &&
                drawing.GetSheetCount()==1 && ReferenceEquals(drawing.GetCurrentSheet(),sheet),
                "仅允许在新建工程图中同步图纸比例。");
            bool Matches()=>SheetPlan.ScaleMatches(sheet.GetProperties2() as double[],plan.Scale);
            var ordered=new[]{main,side,iso};
            var positions=ordered.Select(v=>(double[])v.Position).ToArray();
            if(!Matches()){
                // Use the exact native ratio, including custom fractional scales.
                var ratio=(double[])main.ScaleRatio;
                Require(ratio!=null && ratio.Length==2 && ratio[0]>0 && ratio[1]>0 &&
                    Math.Abs(ratio[0]/ratio[1]-plan.Scale)<1e-7,"无法核对主视图比例。");
                if(iso.UseSheetScale!=0){
                    iso.UseSheetScale=0;
                    iso.ScaleDecimal=plan.IsoScale;
                }
                Require(sheet.SetScale(ratio[0],ratio[1],false,false),"无法同步图纸与主视图比例。");
                doc.ForceRebuild3(false);
            }
            Require(Matches() && Math.Abs(main.ScaleDecimal-plan.Scale)<1e-7 &&
                Math.Abs(side.ScaleDecimal-plan.Scale)<1e-7 && Math.Abs(iso.ScaleDecimal-plan.IsoScale)<1e-7,
                "图纸、主侧视图或轴测图比例与排版不符。");
            for(int i=0;i<ordered.Length;i++){
                var now=(double[])ordered[i].Position;
                Require(Math.Abs(now[0]-positions[i][0])<1e-6 && Math.Abs(now[1]-positions[i][1])<1e-6,
                    "同步图纸比例后投影视图位置变化。");
            }
        }

        void BeginPart(IModelDoc2 part,SelectedParts batch=null){
            var source=part.GetPathName();
            Require(!part.GetSaveFlag() && File.Exists(source) &&
                string.Equals(Path.GetExtension(source),".SLDPRT",StringComparison.OrdinalIgnoreCase),
                "请先保存零件，确认当前配置后再出图。");
            var config=part.ConfigurationManager.ActiveConfiguration.Name;
            var seed=TemplateSeed();
            var store=new ProfileStore(ProfilePath());
            var set=store.Load(seed);
            var p=set.profiles.Single(a=>a.name==set.Default);
            var names=(string[])part.GetModelViewNames();
            Require(names.Length>7,"缺少标准模型视图。");
            var bodies=(object[])((IPartDoc)part).GetBodies2(0,false);
            Require(bodies!=null && bodies.Length==1,"请使用单实体安装板。");
            var body=(IBody2)bodies[0];
            var declared=SectionRoute(part,config,null);
            var axial=AxialJob.Read(part,body);
            var axialPlan=axial==null?null:AxialLayout.Choose(axial.Geometry,axial.Key,p.widthMm,p.heightMm,p.Zones(),
                p.autoScale,p.scaleNumerator/p.scaleDenominator,relief:axial.Relief,raised:axial.Raised,pocket:axial.Pocket,finish:axial.Finish);
            var shaft=axial==null?ShaftJob.Read(part,body):null;
            var channel=axial==null && shaft==null?ChannelReader.Read(part,body):null;
            var layers=declared==null && axial==null && shaft==null && channel==null?LayeredReader.Read(application,body,ModelHoleSchedule.HasSchedule(part,config)):null;
            var layerPlan=layers==null?null:PlanLayers(layers,p,null);
            if(layers!=null && layerPlan==null)return;
            var layerDesign=layers==null?null:new ModelHoleSchedule.LayerDesign(part,config,layers);
            var groove=axial==null && shaft==null && channel==null && layers==null?UndercutReader.Read(body):null;
            Require(declared==null || declared==AxialKey && axial!=null || declared==ShaftKey && shaft!=null ||
                declared==ChannelKey && channel!=null || declared==GrooveKey && groove!=null,
                "J13 设计记录与当前实体的剖面类型不符。");
            double Limit(int axis,int sign){
                double x=0,y=0,z=0;
                Require(body.GetExtremePoint(axis==0?sign:0,axis==1?sign:0,axis==2?sign:0,out x,out y,out z),
                    "无法获取零件外形。");
                return new[]{x,y,z}[axis]*1000;
            }
            double Span(int axis)=>Limit(axis,1)-Limit(axis,-1);
            var grooveRecord=groove==null?null:ReadGrooveRecord(part,config,groove);
            var channelRecord=channel==null?null:ReadChannelRecord(part,config,channel);
            var channelPlan=channel==null?null:ChannelSheet.Choose(channel,p.widthMm,p.heightMm,p.Zones(),
                p.autoScale,p.scaleNumerator/p.scaleDenominator);
            BoreGeometry[] cuts=null;
            bool plate=axial==null && shaft==null && channel==null && layers==null && groove==null;
            bool MayNeedBorePlan(){
                var surfaces=((object[])body.GetFaces()).Cast<IFace2>().Select(f=>(ISurface)f.GetSurface()).ToArray();
                if(surfaces.Any(s=>s.IsCone()))return true;
                // A cylindrical step has only complete rings. Do not send
                // slot ends or rounded windows to the rectangular bore reader.
                return SheetPlan.HasStepCandidate(((object[])body.GetVertices()).Length,surfaces.Where(s=>s.IsCylinder())
                    .Select(s=>(double[])s.CylinderParams).Where(c=>Math.Abs(Math.Abs(c[5])-1)<1e-8)
                    .Select(c=>(BoreGeometry.Mm(c[0]),BoreGeometry.Mm(c[1]),BoreGeometry.Mm(c[6]))));
            }
            if(plate && MayNeedBorePlan()){
                var measured=BoreReader.ReadProfiles(body).Select(axis=>BoreGeometry.ForCallout(axis,true)).ToArray();
                if(SheetPlan.NeedsCutPlan(measured)){
                    // Validate the individual profile in model coordinates before
                    // fitting a sheet. Pattern rechecks the actual view on creation.
                    ModelHoleSchedule.Bind(part,config,measured,null,out _);
                    var lower=LayeredReader.Bounds(body,-1);
                    cuts=measured.Select(b=>new BoreGeometry{Size=b.Size,
                        X=Math.Round(b.X-BoreGeometry.Mm(lower[0]),6),
                        Y=Math.Round(b.Y-BoreGeometry.Mm(lower[1]),6)}).ToArray();
                }
            }
            string paperReason="";
            bool offerA3=false;
            var plan=plate?SheetPlan.Plate(set,store.UsingSeed,Span(0),Span(1),Span(2),cuts,out p,out paperReason,out offerA3):
                axialPlan!=null?SheetPlan.FromLayered(axialPlan.Sheet):layerPlan!=null?SheetPlan.FromLayered(layerPlan):
                channelPlan!=null?SheetPlan.FromChannel(channelPlan):SheetPlan.Choose(Span(0),Span(1),Span(2),p.widthMm,p.heightMm,p.Zones(),
                p.autoScale,p.scaleNumerator/p.scaleDenominator);
            DialogResult ConfirmPlate(){
                string ratioText=SheetPlan.Ratio(plan.Scale);
                var titleCheck=p.fields.Any(m=>m.cell==null)?"部分标题栏字段未设文字区，请人工检查越界。":"请核对标题栏。";
                return Ask(TitleFields.Identity(part,config,p)+PlatePrompts.NewPart(batch?.Progress??Path.GetFileName(source),p.name,ratioText,p.textHeightMm,
                    p.decimals,paperReason,titleCheck),PlatePrompts.Preview,offerNotes:true,offerA3:offerA3);
            }
            void ValidateProfile(){
                p.Validate();
                Require(!DimensionStyle.UnsafePdfFace(p.font),DimensionStyle.PdfWarning);
            }
            ValidateProfile();
            var answer=axial!=null?(ConfirmAxial(axial)?DialogResult.OK:DialogResult.Cancel):
                shaft!=null?(ConfirmShaft(shaft)?DialogResult.OK:DialogResult.Cancel):
                layers!=null?(ConfirmLayers(layers,layerPlan,design:layerDesign)?DialogResult.OK:DialogResult.Cancel):
                groove!=null?(ConfirmUndercut(groove,config,grooveRecord)?DialogResult.OK:DialogResult.Cancel):
                channel!=null?(ConfirmChannel(channel,config,channelRecord)?DialogResult.OK:DialogResult.Cancel):ConfirmPlate();
            if(offerA3 && answer==DialogResult.Retry){
                plan=SheetPlan.Plate(set,false,Span(0),Span(1),Span(2),cuts,out p,out paperReason,out offerA3);
                ValidateProfile();
                answer=ConfirmPlate();
            }
            if(answer!=DialogResult.OK && answer!=DialogResult.Yes)return;
            Require(ReferenceEquals(part,application.IActiveDoc2) && !part.GetSaveFlag() &&
                part.GetPathName()==source && part.ConfigurationManager.ActiveConfiguration.Name==config,"零件已变化。");
            var template=DrawingProfile.Resolve(p.drawing,false);
            var format=DrawingProfile.Resolve(p.format,true);
            var scale=plan.Scale;
            var dir=Path.GetDirectoryName(source);
            var work=Path.Combine(dir,"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW");
            Require(!File.Exists(work),"临时文件名冲突。");
            var doc=(IModelDoc2)application.NewDocument(template,0,0,0);
            Require(doc is IDrawingDoc && ReferenceEquals(application.IActiveDoc2,doc),"无法创建工程图。");
            try{
                var drawing=(IDrawingDoc)doc;
                Require(drawing.GetSheetCount()==1 && ((IView)drawing.GetFirstView()).GetNextView()==null,
                    "请选择单页且不含预定义视图的模板。");
                var sheet=(ISheet)drawing.GetCurrentSheet();
                sheet.SetTemplateName(format);
                Require(sheet.ReloadTemplate(false)==0 &&
                    string.Equals(sheet.GetTemplateName(),format,StringComparison.OrdinalIgnoreCase),"图框加载失败。");
                double w=0,h=0;
                sheet.GetSize(ref w,ref h);
                var zones=p.Zones();
                Require(zones.Fits(w*1000,h*1000),"模板纸幅与配置不符。");
                DimensionStyle.Apply(doc,p);
                IView Add(int index,double x,double y,double ratio){
                    var view=drawing.CreateDrawViewFromModelView3(source,names[index],x*.001,y*.001,0);
                    Require(view!=null && view.ReferencedConfiguration==config &&
                        ReferenceEquals(view.ReferencedDocument,part),"无法创建匹配当前配置的视图。");
                    view.ScaleDecimal=ratio;
                    Require(Math.Abs(view.ScaleDecimal-ratio)<1e-7,"视图比例设置失败。");
                    return view;
                }
                var main=Add(1,plan.X,plan.Y,scale);
                var side=Add(4,plan.SideX,plan.Y,scale);
                PlateViews.ShowSideEdges(side);
                var iso=Add(7,plan.IsoX,plan.IsoY,plan.IsoScale);
                PlateViews.SetIsoLines(iso,p.isoHiddenLines);
                doc.ForceRebuild3(false);
                SyncNewSheet(doc,sheet,main,side,iso,plan);
                var views=new PlateViews(drawing);
                Require(views.All.Count==3 && ReferenceEquals(main,views.Main),"三视图布局不完整。");
                var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
                for(int i=0;i<boxes.Length;i++)
                    Require(boxes[i].Inside(w*1000,h*1000,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                        !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"视图空间不足，请减小模板比例或更换纸幅。");
                TitleFields.Bind(doc,part,config,p,true);
                if(axial!=null || shaft!=null || channel!=null || groove!=null || layers!=null){
                    int saveError=0,saveWarning=0;
                    Require(ReferenceEquals(application.IActiveDoc2,doc) && !File.Exists(work) &&
                        doc.Extension.SaveAs(work,0,1,null,ref saveError,ref saveWarning) &&
                        saveError==0 && saveWarning==0 && doc.GetPathName()==work,"C38 临时图保存失败。");
                    var preview=pending=new Draft{Axial=axial,Shaft=shaft,Document=doc,Work=work,Profile=p,
                        Batch=batch,Output=batch==null?Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+"-复核"):AssemblyBatch.Output(batch.Current),ChannelPreview=channel!=null,Groove=groove,GrooveRecord=grooveRecord,Layers=layers,HoleStamp=layerDesign?.Stamp,
                        Positions=views.Positions(),Protected=AllSignatures(views,work)};
                    if(axial!=null)PopulateAxial(preview,views,axialPlan,zones);
                    else if(shaft!=null)PopulateShaft(preview,views,zones);
                    else if(layers!=null)PopulateLayers(preview,views,layerPlan,zones);
                    else if(groove!=null)PopulateUndercut(preview,views,zones);
                    else PopulateChannel(preview,views,channel,channelPlan,zones,channelRecord);
                    return;
                }
                var pattern=new Pattern(main,beforeHiddenLines:true);
                doc.ClearSelection2(true);
                // On the mixed plate layout Fill associates the terminal
                // X ordinate to the far edge instead of duplicating the width.
                if(!plan.WidthOnAxis){
                    var bounds=new ViewEnvelope(main);
                    Require(main.SelectEntity(pattern.Far[1],false) &&
                        doc.AddHorizontalDimension2((bounds.Left+bounds.Right)*.0005,(bounds.Top+23)*.001,0)!=null,
                        "无法关联板宽。");
                    doc.ClearSelection2(true);
                }
                int err=0,warn=0;
                Require(ReferenceEquals(application.IActiveDoc2,doc) && !File.Exists(work) &&
                    doc.Extension.SaveAs(work,0,1,null,ref err,ref warn) && err==0 && warn==0 && doc.GetPathName()==work,
                    "临时工程图保存失败或存在警告。");
                var draft=new Draft{HoleStamp=pattern.HoleStamp,Document=doc,Work=work,Profile=p,PartSource=source,PartConfiguration=config,
                    Batch=batch,Output=batch==null?Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+"-复核"):AssemblyBatch.Output(batch.Current),
                    Positions=views.Positions(),Protected=AllSignatures(views,work),IsoMode=iso.GetDisplayMode2(),
                    OpeningCount=pattern.Slot?.Count??0,HasWindow=pattern.Slot?.IsWindow==true,
                    Consent=new PlateConsent(source,config,pattern.Holes.Length,answer==DialogResult.Yes)};
                pending=draft;
                Populate(draft,views,pattern.Rear,zones);
            }catch{
                if(pending==null && ReferenceEquals(application.IActiveDoc2,doc) && doc.GetPathName()=="")
                    application.CloseDoc(doc.GetTitle());
                throw;
            }
        }
    }
}
