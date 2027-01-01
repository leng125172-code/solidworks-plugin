using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline {
    public sealed partial class Probe {
        const string AxialKey=SectionDesign.Axial;
        static string[] SectionNames(ICustomPropertyManager manager){
            var keys=manager.GetNames() as object[];
            Require(keys!=null || manager.Count==0,"J12 无法确认加工设计属性。");
            return (keys??Array.Empty<object>()).Cast<string>().ToArray();
        }
        static string SectionRoute(IModelDoc2 part,string config,IModelDoc2 drawing,bool review=false)=>
            SectionDesign.Route(SectionNames(part.Extension.get_CustomPropertyManager("")),
                SectionNames(part.Extension.get_CustomPropertyManager(config)),
                drawing==null?Array.Empty<string>():SectionNames(drawing.Extension.get_CustomPropertyManager("")),review);
        sealed class AxialJob {
            internal SealProfile Geometry;
            internal KeywayProfile Key;
            internal ReliefProfile Relief;
            internal RaisedProfile Raised;
            internal PocketProfile Pocket;
            internal EdgeFinishProfile Finish;
            internal string Name=>Finish?.Name??Pocket?.Name??Raised?.Name??(Relief!=null?"清角避让槽":Key==null?"密封槽":"轴上键槽");
            internal string Source,Config,Record;
            internal static AxialJob Read(IModelDoc2 model,IBody2 body){
                var p=SealReader.Read(body);
                string config=model.ConfigurationManager.ActiveConfiguration.Name;
                var props=model.Extension.get_CustomPropertyManager(config);
                var keyway=p==null?KeywayReader.Read(body):null;
                var relief=p==null && keyway==null?ReliefReader.Read(body):null;
                var raised=p==null && keyway==null && relief==null?RaisedReader.Read(body):null;
                var pocket=p==null && keyway==null && relief==null && raised==null?PocketReader.Read(body):null;
                var finish=p==null && keyway==null && relief==null && raised==null && pocket==null?EdgeFinishReader.Read(body):null;
                string key=finish!=null?"SWP_EdgeFinish":pocket!=null?"SWP_Pocket":raised!=null?"SWP_Raised":relief!=null?"SWP_Relief":keyway==null?"SWP_Seal":"SWP_Keyway";
                var local=SectionNames(props);
                var global=SectionNames(model.Extension.get_CustomPropertyManager(""));
                SectionDesign.Route(global,local,Array.Empty<string>(),false);
                if(p==null && keyway==null && relief==null && raised==null && pocket==null && finish==null && !local.Any(SectionDesign.IsAxial))return null;
                Require((p!=null || keyway!=null || relief!=null || raised!=null || pocket!=null || finish!=null) && !model.GetSaveFlag() &&
                    local.Count(SectionDesign.IsAxial)==1 && local.Contains(key,StringComparer.OrdinalIgnoreCase),
                    $"J12 请核实剖面实体、保存状态以及配置中的唯一设计记录（{key}）。");
                int result=props.Get6(key,false,out var raw,out var text,out var resolved,out var linked);
                Require(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                    resolved && !linked && raw==text,$"J12 请提供当前配置的 {key} 设计记录。");
                if(finish!=null)finish.Bind(config,text);else if(pocket!=null)pocket.Bind(config,text);else if(raised!=null)raised.Bind(config,text);else if(relief!=null)relief.Bind(config,text);else if(keyway!=null)keyway.Bind(config,text);else p.Bind(config,text);
                return new AxialJob{Geometry=p,Key=keyway,Relief=relief,Raised=raised,Pocket=pocket,Finish=finish,Source=model.GetPathName(),Config=config,Record=text};
            }
        }
        bool ConfirmAxial(AxialJob job){
            if(job.Finish is EdgeFinishProfile edge){
                string detail=!edge.Chamfer?$"R{edge.Run:0.###}":edge.Mode=="LEGS"?$"Y 向 {edge.Run:0.###}，Z 向 {edge.Rise:0.###}":
                    $"{(edge.Mode=="ANGLE_Y"?"Y":"Z")} 边起量 {(edge.Mode=="ANGLE_Y"?edge.Run:edge.Rise):0.###}，夹角 {edge.Degrees:0.######}°";
                return Ask($"{edge.Name}，{detail}，沿 X 全长，单位 mm。\r\n版本 {job.Record.Split('|')[2]}。确认基准和剖切方向。","确认并预览")==DialogResult.OK;
            }
            if(job.Pocket is PocketProfile pocket){
                var detail=pocket.Sites.Select((s,i)=>$"{i+1}. {(s.Back?"反面":"正面")} 左下 ({s.Left:0.###}, {s.Bottom:0.###})，{s.SpanX:0.###} × {s.SpanY:0.###}，深 {pocket.Thickness-s.Floor:0.###}，余厚 {s.Floor:0.###}");
                return Ask($"{pocket.Name}，{(pocket.Mixed?"双面":pocket.Back?"反面":"正面")}共 {pocket.Sites.Length} 腔，单位 mm，设计版本 {job.Record.Split('|')[2]}。\r\n"+
                    string.Join("\r\n",detail)+$"\r\n确认正视左下角基准{(pocket.HasRear?"（背视右下角）":"")}，{(pocket.Vertical?"X":"Y")} = {pocket.CutAt:0.###} mm {(pocket.Vertical?"纵剖":"横剖")}。","确认并预览")==DialogResult.OK;
            }
            if(job.Raised is RaisedProfile b)
                return Ask($"{b.Name}，基板 {b.Length:0.###} × {b.Width:0.###} × {b.Thickness:0.###} mm，"+
                    $"{(b.Boss?"直径":"宽")} {b.Span:0.###}，凸起高 {b.Rise:0.###} mm。\r\n"+
                    $"设计版本 {job.Record.Split('|')[2]}。确认左下为基准，正面凸起，X = {b.CutX:0.###} mm 横剖。复核后另存。","确认并预览")==DialogResult.OK;
            if(job.Relief is ReliefProfile r)
                return Ask($"正面清角腔 {r.SpanX:0.###} × {r.SpanY:0.###}，4-R{r.Radius:0.###}，深 {r.Depth:0.###}，余厚 {r.Thickness-r.Depth:0.###} mm。"+
                    $"\r\n版本 {job.Record.Split('|')[2]}。确认左下角为基准，腔壁定位 ({r.Left:0.###}, {r.Bottom:0.###})，过腔中心横剖。复核后另存。","确认清角并预览")==DialogResult.OK;
            if(job.Key is KeywayProfile g)
                return Ask($"轴上键槽，左端距 {g.Start:0.###}，总长 {g.Total:0.###}，宽 {g.Width:0.###}，从轴顶深 {g.Depth:0.###} mm。"+
                    $"\r\n设计版本 {job.Record.Split('|')[2]}。确认左端为基准，槽口朝 +Z，沿轴心纵剖。复核后另存或放弃副本。","确认键槽并预览")==DialogResult.OK;
            var p=job.Geometry;
            return Ask($"端面密封槽，{(p.Back?"反面":"正面")}，内径 Ø{p.Inner:0.###}，外径 Ø{p.Outer:0.###}，深 {p.Depth:0.###}，余厚 {p.Web:0.###} mm。"+
                $"\r\n设计版本 {job.Record.Split('|')[2]}。确认过轴心剖切。复核后另存或放弃副本。","确认剖面并预览")==DialogResult.OK;
        }
        static IView AxialSection(PlateViews views){
            var found=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(found.Length<=1,"J14 此结构只允许一幅指定剖视，请核对重复剖面。");
            if(found.Length==0)return null;
            var cut=found[0];
            Require(ReferenceEquals(cut.GetBaseView(),views.Main) && cut.GetSection() is IDrSection &&
                Math.Abs(cut.ScaleDecimal-views.Main.ScaleDecimal)<1e-7,
                "J14 请核对剖视母视图及比例。");
            return cut;
        }

        void ReviewDeliveredAxial(IModelDoc2 doc,DrawingProfile profile,SheetZones zones){
            var views=new PlateViews((IDrawingDoc)doc,true,true);
            var model=(IModelDoc2)views.Main.ReferencedDocument;
            var bodies=((IPartDoc)model).GetBodies2(0,false) as object[];
            Require(views.Iso!=null && views.Side!=null && bodies!=null && bodies.Length==1 &&
                File.Exists(model.GetPathName()),"J14 视图缺失或无法确认工件。");
            var job=AxialJob.Read(model,(IBody2)bodies[0]);
            Require(job!=null,"J13 已交付剖面设计记录或实体缺失。");
            VerifyDesignDigest(doc,AxialKey,job.Record,false,"J13");
            // No pending state survives a restart. Only verify live native annotations.
            var snapshot=new Draft{Document=doc,Work=doc.GetPathName(),Profile=profile,Axial=job,
                IsoMode=views.Iso.GetDisplayMode2(),Positions=views.Positions(),Protected=Array.Empty<string>()};
            PopulateAxial(snapshot,views,null,zones);
        }

        void ExistingAxial(IModelDoc2 doc,string source,PlateViews views,AxialJob job){
            var set=new ProfileStore(ProfilePath()).Load(TemplateSeed());
            var profile=set.profiles.Single(f=>f.name==set.Default);
            var zones=MatchZones((IDrawingDoc)doc,profile);
            Require(zones!=null && Math.Abs(views.Main.ScaleDecimal-views.Side.ScaleDecimal)<1e-7,"J11 请核对工件主侧视比例及模板。");
            Point? Center(IView v){
                if(v==null)return null;
                var b=new ViewEnvelope(v);
                return new Point((b.Left+b.Right)/2,(b.Top+b.Bottom)/2);
            }
            var existing=AxialSection(views);
            var plan=AxialLayout.Choose(job.Geometry,job.Key,profile.widthMm,profile.heightMm,zones,false,views.Main.ScaleDecimal,
                Center(views.Main),Center(views.Side),Center(views.Iso),views.Iso?.ScaleDecimal??1,
                Center(views.Back),views.Back?.ScaleDecimal??1,job.Relief,job.Raised,job.Pocket,job.Finish,Center(existing));
            OpenPreviewCopy(doc,source,views,profile,null,()=>ConfirmAxial(job),
                (d,v)=>{
                    var copy=AxialSection(v);
                    Require((existing==null)==(copy==null) && (copy==null ||
                        ((IDrSection)copy.GetSection()).GetLabel()==((IDrSection)existing.GetSection()).GetLabel()),
                        "J14 副本中剖视或标识发生变化。");
                    PopulateAxial(d,v,plan,zones);
                },axial:job);
        }
        void PopulateAxial(Draft d,PlateViews original,AxialLayout plan,SheetZones zones){
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var job=d.Axial;
            Require(IsCurrent(d) && drawing.GetSheetCount()==1 && drawing.GetEditSheet() && zones!=null,
                "J14 请返回单页副本并核对图框。");
            var model=(IModelDoc2)original.Main.ReferencedDocument;
            var bodies=(object[])((IPartDoc)model).GetBodies2(0,false);
            Require(bodies.Length==1 && original.Main.ReferencedConfiguration==job.Config &&
                model.GetPathName()==job.Source,"J13 工件引用已变化。");
            var body=(IBody2)bodies[0];
            var current=AxialJob.Read(model,body);
            Require(current!=null && current.Record==job.Record && current.Config==job.Config,"J13 剖面规格已变化。");
            Require(original.Side!=null && Math.Abs(original.Main.ScaleDecimal-original.Side.ScaleDecimal)<1e-7 &&
                DesignValue(doc,"",ShaftKey)==null && DesignValue(doc,"",GrooveKey)==null &&
                DesignValue(doc,"",ChannelKey)==null,"J13 图纸类型冲突或主侧视比例不一致。");
            if(DesignValue(doc,"",AxialKey)!=null)VerifyDesignDigest(doc,AxialKey,current.Record,false,"J13");
            var retained=AxialSection(original);
            string retainedLabel=retained==null?null:((IDrSection)retained.GetSection()).GetLabel();
            var p=current.Geometry;
            bool rear=p?.Back==true || current.Pocket?.HasRear==true;
            var min=LayeredReader.Bounds(body,-1);
            bool vertical=current.Raised!=null || current.Finish!=null || current.Pocket?.Vertical==true;
            double cx=min[0]*1000+(current.Raised?.CutX??(current.Finish?.Length??current.Pocket?.Length??current.Relief?.Length??current.Key?.Length??p.Stock)/2);
            double cy=min[1]*1000+(current.Pocket?.CutAt??(current.Relief is ReliefProfile r?r.Bottom+r.SpanY/2:(current.Finish?.Width??current.Raised?.Width??current.Key?.Diameter??p.Stock)/2));
            if(current.Pocket?.Vertical==true)cx=min[0]*1000+current.Pocket.CutAt;
            var m=(double[])original.Main.ModelToViewTransform.ArrayData;
            double at=vertical?m[9]*1000+cx*m[0]*m[12]:m[10]*1000+cy*m[12];
            if(plan!=null){
                var names=(string[])model.GetModelViewNames();
                IView Add(int index,Point pos,double scale){
                    var v=drawing.CreateDrawViewFromModelView3(job.Source,names[index],pos.X*.001,pos.Y*.001,0);
                    Require(v!=null && ReferenceEquals(v.ReferencedDocument,model) &&
                        v.ReferencedConfiguration==job.Config,"J13 剖面投影引用错误。");
                    v.ScaleDecimal=scale;
                    Require(Math.Abs(v.ScaleDecimal-scale)<1e-7,"J13 投影比例错误。");
                    return v;
                }
                if(original.Iso==null)PlateViews.SetIsoLines(Add(7,plan.Sheet.Iso,plan.Sheet.IsoScale),d.Profile.isoHiddenLines);
                if(rear && original.Back==null)Add((int)swStandardViews_e.swBackView,plan.Sheet.Rear,plan.Sheet.RearScale);
                if(rear)PlateViews.ShowRearEdges(original.Main);
                doc.ForceRebuild3(false);
                if(retained==null)CutStraight(doc,original.Main,plan.Cut,plan.Sheet.Scale,vertical,at,vertical?0:1);
            }
            // The section stroke is display data. Refresh after creating the cut,
            // then check its location against the current parent transform.
            if(plan!=null && retained==null)doc.GraphicsRedraw2();
            var views=new PlateViews(drawing,true,true);
            var cut=AxialSection(views);
            var actual=(double[])views.Main.ModelToViewTransform.ArrayData;
            at=vertical?actual[9]*1000+cx*actual[0]*actual[12]:actual[10]*1000+cy*actual[4]*actual[12];
            Require(cut!=null && views.Iso!=null && views.Side!=null && (!rear || views.Back!=null) &&
                !d.Positions.Except(views.Positions()).Any(),"J14 剖面视图缺失或位置变化。");
            string label=((IDrSection)cut.GetSection()).GetLabel();
            Require((retained==null || retainedLabel==label) && (d.AxialLabel==null || d.AxialLabel==label),
                "J14 剖面标识已变化。");
            var box=new ViewEnvelope(views.Main);
            AxialSectionCheck.Verify(vertical,label,cut.ModelToViewTransform.ArrayData as double[],
                views.Main.ScaleDecimal,cut.ScaleDecimal,views.Main.GetSectionLineInfo2() as double[],
                at,vertical?box.Bottom:box.Left,vertical?box.Top:box.Right);
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"J14 剖面或投影越界、重叠。");
            if(current.Finish!=null)EdgeFinishMarks.Apply(doc,views,cut,current.Finish,min,plan!=null);
            else if(current.Pocket!=null)PocketMarks.Apply(doc,views,cut,current.Pocket,min,plan!=null);
            else if(vertical)RaisedMarks.Apply(doc,views,cut,current.Raised,min,plan!=null);
            else if(current.Relief!=null)ReliefMarks.Apply(application,doc,views,cut,current.Relief,min,zones,d.Profile.clearanceMm,plan!=null);
            else if(current.Key!=null)KeywayMarks.Apply(doc,views,cut,current.Key,min[0]*1000,cy,min[2]*1000+current.Key.Diameter/2,plan!=null);
            else SealMarks.Apply(doc,views,cut,p,cx,cy,min[2]*1000,plan!=null);
            Require(!d.Protected.Except(AllSignatures(views,d.Work)).Any(),"J14 原有尺寸发生变化。");
            if(plan==null){
                Require(d.Positions.SequenceEqual(views.Positions()) && views.Iso.GetDisplayMode2()==d.IsoMode,
                    "J14 视图位置、数量或轴测显示已变化。");
                if(rear)PlateViews.CheckRearEdges(views.Main);
                if(d.Profile.fourCorners || d.Profile.fields.Count>0)
                    TitleFields.Bind(doc,model,job.Config,d.Profile,false);
                return;
            }
            doc.ForceRebuild3(false);
            d.AxialLabel=label;
            d.PartSource=job.Source;
            d.PartConfiguration=job.Config;
            d.IsoMode=views.Iso.GetDisplayMode2();
            d.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            d.Count=AllSignatures(views,d.Work,d.ExpectedLabels).Length;
            var check=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,d.ExpectedLabels,layered:true);
            d.Positions=views.Positions();
            d.Ready=true;
            Ask($"{job.Name}预览，共 {check.Count} 项尺寸，{check.Findings.Count} 项待核对。请复核剖面和加工面。再次运行本命令可复核另存或放弃副本。\r\n"+
                String.Join("\r\n",check.Findings.Take(5)),null,"继续调整");
        }
        void CheckAxial(Draft d){
            var drawing=(IDrawingDoc)d.Document;
            var views=new PlateViews(drawing,true,true);
            PopulateAxial(d,views,null,MatchZones(drawing,d.Profile));
        }
    }
}
