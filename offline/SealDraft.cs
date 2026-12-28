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
        sealed class AxialJob {
            internal SealProfile Geometry;
            internal KeywayProfile Key;
            internal ReliefProfile Relief;
            internal RaisedProfile Raised;
            internal string Name=>Raised?.Name??(Relief!=null?"清角避让槽":Key==null?"密封槽":"轴上键槽");
            internal string Source,Config,Record;
            internal static AxialJob Read(IModelDoc2 model,IBody2 body){
                var p=SealReader.Read(body);
                string config=model.ConfigurationManager.ActiveConfiguration.Name;
                var props=model.Extension.get_CustomPropertyManager(config);
                var keyway=p==null?KeywayReader.Read(body):null;
                var relief=p==null && keyway==null?ReliefReader.Read(body):null;
                var raised=p==null && keyway==null && relief==null?RaisedReader.Read(body):null;
                string key=raised!=null?"SWP_Raised":relief!=null?"SWP_Relief":keyway==null?"SWP_Seal":"SWP_Keyway";
                string[] Names(ICustomPropertyManager m){
                    var keys=m.GetNames() as object[];
                    Require(keys!=null || m.Count==0,"J12 无法确认加工设计属性。");
                    return (keys??Array.Empty<object>()).Cast<string>().ToArray();
                }
                var local=Names(props);
                var global=Names(model.Extension.get_CustomPropertyManager(""));
                bool Design(string n)=>n.Equals("SWP_Raised",StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("SWP_Relief",StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("SWP_Seal",StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("SWP_Keyway",StringComparison.OrdinalIgnoreCase);
                Require(!global.Any(Design),"J12 剖面设计须保存在零件配置。");
                if(p==null && keyway==null && relief==null && raised==null && !local.Any(Design))return null;
                Require((p!=null || keyway!=null || relief!=null || raised!=null) && !model.GetSaveFlag() &&
                    local.Count(Design)==1 && local.Contains(key,StringComparer.OrdinalIgnoreCase) &&
                    !local.Concat(global).Any(n=>n.Equals("SWP_Shaft",StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("SWP_Holes",StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase)),
                    $"J12 请核实剖面实体、保存状态以及配置中的唯一设计记录（{key}）。");
                int result=props.Get6(key,false,out var raw,out var text,out var resolved,out var linked);
                Require(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                    resolved && !linked && raw==text,$"J12 请提供当前配置的 {key} 设计记录。");
                if(raised!=null)raised.Bind(config,text);else if(relief!=null)relief.Bind(config,text);else if(keyway!=null)keyway.Bind(config,text);else p.Bind(config,text);
                return new AxialJob{Geometry=p,Key=keyway,Relief=relief,Raised=raised,Source=model.GetPathName(),Config=config,Record=text};
            }
        }
        bool ConfirmAxial(AxialJob job){
            if(job.Raised is RaisedProfile b)
                return Ask($"{b.Name}，基板 {b.Length:0.###} × {b.Width:0.###} × {b.Thickness:0.###} mm，"+
                    $"{(b.Boss?"直径":"宽")} {b.Span:0.###}，凸起高 {b.Rise:0.###} mm。\r\n"+
                    $"设计版本 {job.Record.Split('|')[2]}。确认左下为基准，正面凸起，X = {b.CutX:0.###} mm 横剖。仅预览。","确认并预览")==DialogResult.OK;
            if(job.Relief is ReliefProfile r)
                return Ask($"正面清角腔 {r.SpanX:0.###} × {r.SpanY:0.###}，4-R{r.Radius:0.###}，深 {r.Depth:0.###}，余厚 {r.Thickness-r.Depth:0.###} mm。"+
                    $"\r\n版本 {job.Record.Split('|')[2]}。确认左下角为基准，腔壁定位 ({r.Left:0.###}, {r.Bottom:0.###})，过腔中心横剖。仅预览。","确认清角并预览")==DialogResult.OK;
            if(job.Key is KeywayProfile g)
                return Ask($"轴上键槽，左端距 {g.Start:0.###}，总长 {g.Total:0.###}，宽 {g.Width:0.###}，从轴顶深 {g.Depth:0.###} mm。"+
                    $"\r\n设计版本 {job.Record.Split('|')[2]}。确认左端为基准，槽口朝 +Z，沿轴心纵剖。仅预览，可放弃副本。","确认键槽并预览")==DialogResult.OK;
            var p=job.Geometry;
            return Ask($"端面密封槽，{(p.Back?"反面":"正面")}，内径 Ø{p.Inner:0.###}，外径 Ø{p.Outer:0.###}，深 {p.Depth:0.###}，余厚 {p.Web:0.###} mm。"+
                $"\r\n设计版本 {job.Record.Split('|')[2]}。确认过轴心剖切。仅预览，可放弃副本。","确认剖面并预览")==DialogResult.OK;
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
            var plan=AxialLayout.Choose(job.Geometry,job.Key,profile.widthMm,profile.heightMm,zones,false,views.Main.ScaleDecimal,
                Center(views.Main),Center(views.Side),Center(views.Iso),views.Iso?.ScaleDecimal??1,
                Center(views.Back),views.Back?.ScaleDecimal??1,job.Relief,job.Raised);
            OpenPreviewCopy(doc,source,views,profile,null,()=>ConfirmAxial(job),
                (d,v)=>PopulateAxial(d,v,plan,zones),axial:job);
        }
        void PopulateAxial(Draft d,PlateViews original,AxialLayout plan,SheetZones zones){
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var job=d.Axial;
            var model=(IModelDoc2)original.Main.ReferencedDocument;
            var bodies=(object[])((IPartDoc)model).GetBodies2(0,false);
            Require(bodies.Length==1 && original.Main.ReferencedConfiguration==job.Config &&
                model.GetPathName()==job.Source,"J13 工件引用已变化。");
            var body=(IBody2)bodies[0];
            var current=AxialJob.Read(model,body);
            Require(current!=null && current.Record==job.Record && current.Config==job.Config,"J13 剖面规格已变化。");
            var p=current.Geometry;
            var min=LayeredReader.Bounds(body,-1);
            bool vertical=current.Raised!=null;
            double cx=min[0]*1000+(current.Raised?.CutX??(current.Relief?.Length??current.Key?.Length??p.Stock)/2);
            double cy=min[1]*1000+(current.Relief is ReliefProfile r?r.Bottom+r.SpanY/2:(current.Raised?.Width??current.Key?.Diameter??p.Stock)/2);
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
                if(p?.Back==true && original.Back==null)Add((int)swStandardViews_e.swBackView,plan.Sheet.Rear,plan.Sheet.RearScale);
                if(p?.Back==true)PlateViews.ShowRearEdges(original.Main);
                doc.ForceRebuild3(false);
                CutStraight(doc,original.Main,plan.Cut,plan.Sheet.Scale,vertical,at,vertical?0:1);
            }
            var views=new PlateViews(drawing,true,true);
            var sections=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(sections.Length==1 && views.Iso!=null && views.Side!=null && (p?.Back!=true || views.Back!=null) &&
                !d.Positions.Except(views.Positions()).Any(),"J14 剖面视图缺失或位置变化。");
            var cut=sections[0];
            var transform=(double[])cut.ModelToViewTransform.ArrayData;
            Require(ReferenceEquals(cut.GetBaseView(),views.Main) && cut.GetSection() is IDrSection &&
                Math.Abs(Math.Abs(transform[vertical?2:5])-1)<1e-7 && Math.Abs(Math.Abs(transform[vertical?6:7])-1)<1e-7 &&
                Math.Abs(cut.ScaleDecimal-views.Main.ScaleDecimal)<1e-7,"J14 剖面位置或方向不符。");
            var box=new ViewEnvelope(views.Main);
            ChannelSheet.CheckCutLine(views.Main.GetSectionLineInfo2() as double[],vertical,at,vertical?box.Bottom:box.Left,vertical?box.Top:box.Right);
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"J14 剖面或投影越界、重叠。");
            if(vertical)RaisedMarks.Apply(doc,views,cut,current.Raised,min,plan!=null);
            else if(current.Relief!=null)ReliefMarks.Apply(application,doc,views,cut,current.Relief,min,zones,d.Profile.clearanceMm,plan!=null);
            else if(current.Key!=null)KeywayMarks.Apply(doc,views,cut,current.Key,min[0]*1000,cy,min[2]*1000+current.Key.Diameter/2,plan!=null);
            else SealMarks.Apply(doc,views,cut,p,cx,cy,min[2]*1000,plan!=null);
            Require(!d.Protected.Except(AllSignatures(views,d.Work)).Any(),"J14 原有尺寸发生变化。");
            var check=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,layered:true);
            d.Positions=views.Positions();
            d.Ready=true;
            Ask($"{job.Name}预览，共 {check.Count} 项尺寸，{check.Findings.Count} 项待核对。请复核剖面和加工面。未开放交付。\r\n"+
                String.Join("\r\n",check.Findings.Take(5)),null,"继续调整");
        }
        void ResumeAxial(Draft d){
            var choice=Ask("核对尺寸、材料区域及剖面，或放弃副本。","重新检查","返回",true);
            if(choice==DialogResult.Abort && Ask("删除本次剖面临时副本？原件保留。","确认放弃")==DialogResult.OK)CloseDraft(d);
            if(choice!=DialogResult.OK)return;
            var drawing=(IDrawingDoc)d.Document;
            var zones=MatchZones(drawing,d.Profile);
            Require(zones!=null,"J14 图框或纸幅变化。");
            PopulateAxial(d,new PlateViews(drawing,true,true),null,zones);
        }
    }
}
