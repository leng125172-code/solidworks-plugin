using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class Probe {
        const string ShaftKey=SectionDesign.Shaft;

        // Only inspect the drawing's native cosmetic threads. Do not create
        // new model features or draw unassociated sketch lines to fill a gap.
        static string ShaftThreadReport(PlateViews views,ShaftProfile.EndThread thread){
            try{
                if(thread==null){
                    foreach(var view in views.All)
                        if(view.GetCThreadCount()!=0)
                            throw new InvalidDataException("J20 视图 "+view.Name+" 存在未纳入轴件设计记录的装饰螺纹。");
                    return "";
                }
                IDisplayData Read(IView view){
                    if(view.GetCThreadCount()!=1 || !(view.GetFirstCThread() is ICThread cosmetic) ||
                        !(cosmetic.GetAnnotation() is IAnnotation ann) || ann.IsDangling() ||
                        !(cosmetic.GetDisplayData() is IDisplayData data))
                        throw new InvalidDataException("J20 视图 "+view.Name+" 缺少唯一、可读取的原生装饰螺纹。");
                    return data;
                }
                var front=Read(views.Main);
                var side=Read(views.Side);
                if(front.GetLineCount()!=2 || front.GetArcCount()!=0 ||
                    side.GetArcCount()!=1 || side.GetLineCount()!=0)
                    throw new InvalidDataException("J20 主视图螺纹线或端视图圆弧数量不符。");
                var box=new ViewEnvelope(views.Main);
                var end=new ViewEnvelope(views.Side);
                double minor=ShaftThreadDisplay.Check(thread.Right,thread.Length,thread.Nominal,
                    box.Left,box.Right,(box.Top+box.Bottom)/2,views.Main.ScaleDecimal,
                    (end.Left+end.Right)/2,(end.Top+end.Bottom)/2,views.Side.ScaleDecimal,
                    new[]{front.GetLineAtIndex3(0) as double[],front.GetLineAtIndex3(1) as double[]},
                    new[]{side.GetArcAtIndex2(0) as double[]});
                return $"两视图显示小径 Ø{minor:0.###} mm，主视起止和端视圆弧已核对。";
            }catch(System.Runtime.InteropServices.COMException){
                throw new InvalidDataException("J20 原生装饰螺纹显示数据读取失败。");
            }
        }

        void PopulateShaft(Draft d,PlateViews views,SheetZones zones){
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var p=d.Shaft.Profile;
            double stock=p.Bands.Max(b=>b.Diameter);
            if(views.Iso==null){
                var part=(IModelDoc2)views.Main.ReferencedDocument;
                var names=(string[])part.GetModelViewNames();
                var layout=SheetPlan.Choose(p.Length,stock,stock,d.Profile.widthMm,d.Profile.heightMm,
                    zones,false,views.Main.ScaleDecimal);
                var iso=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[7],layout.IsoX*.001,layout.IsoY*.001,0);
                Require(iso!=null,"J06 无法生成轴测图。");
                iso.ScaleDecimal=layout.IsoScale;
                PlateViews.SetIsoLines(iso,d.Profile.isoHiddenLines);
                doc.ForceRebuild3(false);
                views=new PlateViews(drawing,allowSections:true,allowDetails:true);
            }
            Require(views.Side!=null && views.Iso!=null && !d.Positions.Except(views.Positions()).Any(),
                "J06 端视或轴测缺失，或原视图发生变化。");
            var needed=ShaftDetail.Required(p,views.Main.ScaleDecimal);
            var existing=ReadDetails(views,needed,true);
            ShaftMarks(doc,d.Shaft,views,true,needed,existing);
            doc.ForceRebuild3(false);
            AddSingleCut(d,views,zones,LayeredSections.Shaft(p),stock);
            var sectioned=new PlateViews(drawing,allowSections:true,allowDetails:true);
            var retained=sectioned.Positions();
            AddShaftDetails(d,sectioned,zones,needed);
            var complete=new PlateViews(drawing,allowSections:true,allowDetails:true);
            Require(!views.Positions().Except(complete.Positions()).Any(),"J06 添加轴剖后原视图变化。");
            Require(!retained.Except(complete.Positions()).Any(),"J18 放大后原有视图变化。");
            var details=ReadDetails(complete,needed,false);
            ShaftMarks(doc,d.Shaft,complete,true,needed,details);
            d.Positions=complete.Positions();
            d.IsoMode=complete.Iso.GetDisplayMode2();
            d.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            d.Count=AllSignatures(complete,d.Work,d.ExpectedLabels).Length;
            d.Ready=true;
            CheckShaft(doc,d,out var summary);
            Ask(summary+"\r\n调整副本后再次执行出图命令复核。",null,"继续调整");
        }

        string[] CheckShaft(IModelDoc2 doc,Draft d,out string message,System.Collections.Generic.List<DetailIndex> indices=null){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true,allowDetails:true);
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            SectionRoute(part,views.Main.ReferencedConfiguration,doc,d==null);
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(views.Side!=null && views.Iso!=null && views.All.Count==4+views.Details.Count &&
                bodies!=null && bodies.Length==1 && File.Exists(part.GetPathName()) &&
                DesignValue(doc,"",ChannelKey)==null && DesignValue(doc,"",GrooveKey)==null,
                "J06 请核对轴件、端视、轴测、轴剖和图纸类型。");
            var job=ShaftJob.Read(part,(IBody2)bodies[0]);
            Require(job!=null && views.Main.ReferencedConfiguration==job.Config,"J03 轴件或引用配置已变化。");
            if(d==null || DesignValue(doc,"",ShaftKey)!=null)
                VerifyDesignDigest(doc,ShaftKey,job.Record,false,"J07");
            if(d!=null){
                Require(d.Ready && d.Shaft.Source==job.Source && d.Shaft.Config==job.Config && d.Shaft.Record==job.Record &&
                    views.Iso.GetDisplayMode2()==d.IsoMode && d.Positions.SequenceEqual(views.Positions()) &&
                    !d.Protected.Except(AllSignatures(views,d.Work)).Any(),"J06 轴件、设计、视图或原有标注变化。");
                if(d.Profile.fourCorners || d.Profile.fields.Count>0)TitleFields.Bind(doc,part,job.Config,d.Profile,false);
            }
            var p=job.Profile;
            var needed=ShaftDetail.Required(p,views.Main.ScaleDecimal);
            indices=indices??new System.Collections.Generic.List<DetailIndex>();
            ShaftMarks(doc,job,views,false,needed,ReadDetails(views,needed,false,indices));
            double area=VerifySingleCut(views,LayeredSections.Shaft(p),p.Bands.Max(b=>b.Diameter));
            var signatures=AllSignatures(views,doc.GetPathName());
            Require(signatures.Length==p.Dimensions(job.Thread).Count(),"J06 轴槽尺寸存在缺项或额外标注。");
            message=$"{job.Use} {p.Grooves.Length} 处，{signatures.Length} 项尺寸，{needed.Length} 幅局部图，轴剖材料面积 {area:0.###} mm²。";
            if(job.Thread!=null){
                string status;
                try{status=ShaftThreadReport(views,job.Thread);}
                catch(InvalidDataException ex){status=ex.Message;}
                var warning=status+" J19 尚未验收螺纹模型关联与线型，仅供预览，禁止交付。";
                if(d==null)throw new InvalidDataException(warning);
                message+="\r\n"+warning;
            }else ShaftThreadReport(views,null);
            if(d==null)return null;
            var zones=MatchZones(drawing,d.Profile);
            Require(zones!=null,"J06 图框已变化。");
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(d.Profile.widthMm,d.Profile.heightMm,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),"J06 轴件视图越界、重叠或侵入图框禁放区。");
            var report=SheetReview.Read(drawing,zones,d.Profile.clearanceMm,d.ExpectedLabels,indices:indices);
            Require(report.Count==d.Count && report.ViewCount==4+needed.Length,"J06 视图或尺寸数量变化。");
            message+=$"\r\n{report.Findings.Count} 项待核对。\r\n"+String.Join("\r\n",report.Findings.Take(4));
            return job.Thread==null && report.Findings.Count==0?signatures:null;
        }

        void ResumeShaft(Draft d){
            string[] approved=null;
            string message;
            try{approved=CheckShaft(d.Document,d,out message);}
            catch(InvalidDataException ex){message=ex.Message;}
            catch(Exception){message="J06 读取轴件失败，请核对或放弃副本。";}
            var choice=Ask(message+(approved==null?"\r\n无法交付。":"\r\n请复核槽用途、公差、端面定位和排版。\r\n"+d.Output),
                approved==null?null:PlatePrompts.Save,"继续调整",true,delivery:d);
            if(choice==DialogResult.Abort){
                if(Ask("删除本次轴槽预览副本及其修改？原件保留。","确认删除")==DialogResult.OK)CloseDraft(d);
                return;
            }
            if(approved==null || choice!=DialogResult.OK)return;
            void Verify(){
                Require(IsCurrent(d),"J06 请切回轴槽副本。");
                var current=CheckShaft(d.Document,d,out _);
                Require(current!=null && approved.SequenceEqual(current),"J06 确认后轴槽图纸发生变化。");
            }
            Verify();
            VerifyDesignDigest(d.Document,ShaftKey,d.Shaft.Record,true,"J07");
            SaveFiles(d,()=>{Verify();VerifyDesignDigest(d.Document,ShaftKey,d.Shaft.Record,false,"J07");});
        }
    }
}
