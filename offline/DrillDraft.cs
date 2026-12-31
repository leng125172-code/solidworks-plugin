using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        sealed class DrillPlan {
            internal bool Vertical;
            internal LayeredCutLayout[] Layout;
            internal int Count,Marks,Warnings,Retained;
        }
        // Never hold COM objects or keep a second drawing open across callbacks.
        // These bytes come only from our freshly generated and closed check copy.
        sealed class DetachedSections {
            internal byte[] Drawing;
            internal DrillPlan Plan;
            internal string[] Positions,Signatures;
        }

        void CloseSectionCopy(Draft test){
            if(IsCurrent(test))application.CloseDoc(test.Document.GetTitle());
            Require(application.GetOpenDocumentByName(test.Work)==null,"H31 请手动检查未关闭的轴剖副本。");
        }

        void RecheckSections(Draft d,SheetZones zones){
            var saved=d.Detached;
            Require(IsCurrent(d) && d.Ready && d.Drills==null && saved?.Drawing!=null && d.HoleStamp!=null,
                "H31 独立轴剖尚未就绪。");
            var front=new PlateViews((IDrawingDoc)d.Document);
            var source=(IModelDoc2)front.Main.ReferencedDocument;
            var config=front.Main.ReferencedConfiguration;
            var original=AllSignatures(front,d.Work);
            Require(d.Positions.SequenceEqual(front.Positions()) && new Pattern(front.Main).HoleStamp==d.HoleStamp,
                "H31 主图视图或孔设计发生变化。");
            var folder=Path.GetDirectoryName(d.Work);
            var test=new Draft{Drills=saved.Plan,Profile=d.Profile,
                Work=Path.Combine(folder,"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW")};
            bool created=false;
            try{
                using(var output=new FileStream(test.Work,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    created=true;
                    output.Write(saved.Drawing,0,saved.Drawing.Length);
                }
                int error=0,warning=0;
                test.Document=application.OpenDoc6(test.Work,3,1,"",ref error,ref warning);
                Require(IsCurrent(test) && error==0 && warning==0,"H31 [reopen] 无法重开独立轴剖。");
                test.Document.ForceRebuild3(false);
                var check=new PlateViews((IDrawingDoc)test.Document,allowBack:true,allowSections:true);
                Require(ReferenceEquals(source,check.Main.ReferencedDocument) && config==check.Main.ReferencedConfiguration &&
                    saved.Positions.SequenceEqual(check.Positions()),"H31 [views] 重开后模型、配置或视图发生变化。");
                var pattern=new Pattern(check.Main);
                Require(pattern.Scheduled!=null && pattern.HoleStamp==d.HoleStamp,"H20 重开后逐孔设计不一致。");
                VerifyPlateSource(d,check.Main,pattern,true);
                CheckDrillCuts(test,check,pattern.Scheduled,zones,false);
                DrillReferences(test,check);
                Require(saved.Signatures.SequenceEqual(AllSignatures(check,test.Work)),
                    "H31 [dimensions] 重开后轴剖标注发生变化。");
                RecordSections(d,check,"H13-reopened-only.txt");
            }finally{
                if(created){
                    CloseSectionCopy(test);
                    File.Delete(test.Work);
                }
            }
            Require(IsCurrent(d),"H31 请切回原预览，检查副本已关闭。");
            var restored=new PlateViews((IDrawingDoc)d.Document);
            Require(d.Positions.SequenceEqual(restored.Positions()) && original.SequenceEqual(AllSignatures(restored,d.Work)),
                "H31 轴剖复验后主图位置或标注已变化。");
        }

        static partial void RecordSections(Draft d,PlateViews verified,string name);
#if !ENGINEER_BUILD
        static partial void RecordSections(Draft d,PlateViews verified,string name){
            if(!Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_H13_TRACE"),"N",out _) ||
                d.PartSource==null || Path.GetFileName(d.PartSource)!="demo.SLDPRT")return;
            var path=Path.Combine(Path.GetDirectoryName(d.Work),name);
            using(var writer=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write))){
                foreach(var section in verified.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)){
                    var letter=((IDrSection)section.GetSection()).GetLabel();
                    writer.WriteLine(letter+"="+String.Join(";",PlateCoordinates.All(section).Select(dim=>{
                        var runs=DisplayReader.Read(dim).Text.Select(t=>t.Text);
                        return FormattableString.Invariant($"{dim.GetNameForSelection().Split('@')[0]}:{dim.GetDimension2(0).SystemValue*1000:R}:{dim.ShowParenthesis}:{String.Join("|",runs)}");
                    })));
                }
            }
        }
#endif

        // The saved work file still contains the original sheet. Keep all
        // verification geometry off the engineer's three-view drawing.
        PlateViews SeparateDrillCheck(Draft d,PlateViews views,double w,double h,SheetZones zones){
            Require(IsCurrent(d) && d.HoleStamp!=null && d.Positions.SequenceEqual(views.Positions()),
                "H31 主图或孔设计已变化。");
            var source=(IModelDoc2)views.Main.ReferencedDocument;
            var original=AllSignatures(views,d.Work);
            var folder=Path.GetDirectoryName(d.Work);
            var test=new Draft{Profile=d.Profile,Work=Path.Combine(folder,"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW")};
            int error=0,warning=0;
            CopyOpenFile(d.Work,test.Work);
            try{
                test.Document=application.OpenDoc6(test.Work,3,1,"",ref error,ref warning);
                Require(IsCurrent(test) && error==0 && warning==0,"H31 无法打开独立轴剖检查副本。");
                var check=new PlateViews((IDrawingDoc)test.Document);
                test.Positions=check.Positions();
                Require(d.Positions.SequenceEqual(test.Positions) && ReferenceEquals(source,check.Main.ReferencedDocument) &&
                    views.Main.ReferencedConfiguration==check.Main.ReferencedConfiguration,"H31 检查副本视图与主图不一致。");
                PlateViews.ShowRearEdges(check.Main);
                test.Document.ForceRebuild3(false);
                check=new PlateViews((IDrawingDoc)test.Document);
                var pattern=new Pattern(check.Main);
                Require(pattern.HoleStamp==d.HoleStamp,"H20 独立检查副本逐孔设计不一致。");
                VerifyPlateSource(d,check.Main,pattern,false);
                var verified=AddDrillCuts(test,check,pattern.Scheduled,w,h,zones);
                Require(verified.Back!=null && IsCurrent(test),"H33 背视核对失败或检查副本已切换。");
                DrillReferences(test,verified);
                var record=new DetachedSections{Plan=test.Drills,Positions=verified.Positions(),
                    Signatures=AllSignatures(verified,test.Work)};
                RecordSections(d,verified,"H13-axes-only.txt");
                Require(test.Document.Save3(1,ref error,ref warning) && error==0 && warning==0 &&
                    IsCurrent(test) && !test.Document.GetSaveFlag(),"H31 [save] 无法保存独立轴剖检查副本。");
                CloseSectionCopy(test);
                test.Document=null;
                using(var input=new FileStream(test.Work,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    Require(input.Length>0 && input.Length<=64*1024*1024,"H31 轴剖检查文件为空或超过 64 MiB。");
                    record.Drawing=new byte[(int)input.Length];
                    int offset=0;
                    while(offset<record.Drawing.Length){
                        int n=input.Read(record.Drawing,offset,record.Drawing.Length-offset);
                        Require(n>0,"H31 轴剖检查副本读取不完整。");
                        offset+=n;
                    }
                }
                d.Detached=record;
            }finally{
                CloseSectionCopy(test);
                File.Delete(test.Work);
            }
            Require(IsCurrent(d),"H31 请切回原预览，核对独立检查结果。");
            var restored=new PlateViews((IDrawingDoc)d.Document);
            Require(d.Positions.SequenceEqual(restored.Positions()) && original.SequenceEqual(AllSignatures(restored,d.Work)),
                "H31 检查后主图位置或标注已变化。");
            d.DrillReview+=$"\r\n独立检查副本已关闭。轴剖 {test.Drills.Layout.Length} 张、尺寸 {test.Drills.Marks} 项。";
            return restored;
        }

        static LayeredSections[] DrillPlanes(IView main,BoreGeometry[] bores,bool vertical,out double thickness){
            Require(bores!=null && bores.Any(b=>b.Size.NeedsSection),"H32 缺少轴剖孔设计。");
            var origin=LayerOrigin(main);
            var body=(IBody2)((object[])((IPartDoc)main.ReferencedDocument).GetBodies2(0,false)).Single();
            var high=LayeredReader.Bounds(body,1);
            double Span(int i)=>BoreGeometry.Mm(high[i])-BoreGeometry.Mm(origin[i]);
            thickness=Span(2);
            var local=bores.Select(b=>new BoreGeometry{X=Math.Round(b.X-BoreGeometry.Mm(origin[0]),6),
                Y=Math.Round(b.Y-BoreGeometry.Mm(origin[1]),6),Size=b.Size}).ToArray();
            return LayeredSections.DrawingCuts(Span(0),Span(1),thickness,local,vertical);
        }

        static double[] DrillLine(IView main,IDrSection section)=>LayeredCutCheck.SheetLine(
            section.GetLineInfo() as double[],((ISketch)main.GetSketch()).ModelToSketchTransform.IInverse().ArrayData as double[]);

        static DrillPlan ExistingDrills(PlateViews views,BoreGeometry[] bores,bool allowPartial=false){
            var actual=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(actual.Length>0 && actual.All(v=>ReferenceEquals(v.GetBaseView(),views.Main)),
                "H33 缺少必要轴剖视图或母视图引用有误。");
            var sections=actual.Select(v=>(IDrSection)v.GetSection()).ToArray();
            var lines=sections.Select(s=>DrillLine(views.Main,s)).ToArray();
            var labels=sections.Select(s=>s.GetLabel()).ToArray();
            var origin=LayerOrigin(views.Main);
            DrillPlan found=null;
            foreach(bool vertical in new[]{false,true}){
                LayeredSections[] cuts;
                try{cuts=DrillPlanes(views.Main,bores,vertical,out _);}
                catch(InvalidDataException e) when(e.Message.StartsWith("H32 ")){continue;}
                var map=LayeredCutCheck.MatchDrills(cuts,p=>LayerProject(views.Main,origin,p),lines,labels,allowPartial);
                if(map==null)continue;
                Require(found==null,"H33 轴剖方向不唯一。");
                var layout=map.Select((j,i)=>{
                    if(j<0)return null;
                    var v=actual[j];var box=new ViewEnvelope(v);
                    var m=v.ModelToViewTransform.ArrayData as double[];
                    bool horizontal=m!=null && m.Length>7 && Math.Abs(m[7])>.5;
                    LayeredCutCheck.Orientation(cuts[i],m,horizontal,v.ScaleDecimal);
                    return LayeredCutLayout.Pinned(new Point((box.Left+box.Right)/2,(box.Top+box.Bottom)/2),
                        v.ScaleDecimal,horizontal,labels[j]);
                }).ToArray();
                found=new DrillPlan{Vertical=vertical,Layout=layout,Count=cuts.Sum(c=>c.Targets.Length),
                    Marks=bores.Sum(b=>b.Size.SectionMarks),Retained=actual.Sum(v=>PlateCoordinates.All(v).Count)};
            }
            Require(found!=null,"H33 轴剖视图缺失、重复、标识冲突或未覆盖设计孔轴。");
            return found;
        }

        static int CheckDrillCuts(Draft d,PlateViews views,BoreGeometry[] bores,SheetZones zones,bool create){
            var main=views.Main;
            if(DrillLayout.NeedsRear(bores)){
                Require(views.Back!=null,"H33 反面孔缺少背视图。");
                PlateViews.CheckRearEdges(main);
                var rearBox=new ViewEnvelope(views.Back);
                Require(Math.Min(rearBox.Right-rearBox.Left,rearBox.Top-rearBox.Bottom)>=29.999 &&
                    zones?.Conflict(new[]{rearBox.Box},5)==null &&
                    ViewEnvelope.Others(views,views.Back).All(e=>!rearBox.Box.Conflicts(e.Box,5)),
                    "H34 背视图过小、遮挡相邻视图或进入模板禁放区。");
            }
            var plan=d.Drills;
            var cuts=DrillPlanes(main,bores,plan.Vertical,out var thickness);
            var actual=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(actual.Length==cuts.Length && plan.Layout.Length==cuts.Length &&
                plan.Count==cuts.Sum(c=>c.Targets.Length) && plan.Marks==cuts.Sum(StepWitness.Count),"H33 轴剖孔数或轴剖面数量已改变。");
            var origin=LayerOrigin(main);
            int warnings=0;
#if !ENGINEER_BUILD
            if(Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_H13_TRACE"),"N",out var trace)){
                string Values(double[] numbers)=>string.Join(",",numbers.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                var lines=actual.Select(v=>(IDrSection)v.GetSection()).Select(s=>s.GetLabel()+" "+Values((double[])s.GetLineInfo())).ToList();
                lines.Add("main "+Values((double[])main.ModelToViewTransform.ArrayData));
                lines.Add("sketch "+Values((double[])((ISketch)main.GetSketch()).ModelToSketchTransform.ArrayData));
                lines.AddRange(cuts.Select((c,i)=>{
                    var a=LayerProject(main,origin,c.Start);var b=LayerProject(main,origin,c.End);
                    return LayeredCutCheck.Label(plan.Layout,i)+" mm "+Values(new[]{a.X,a.Y,b.X,b.Y});
                }));
                File.WriteAllLines(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "SWOffline","fixtures",trace.ToString("N")+"-axes.log"),lines);
            }
#endif
            for(int i=0;i<cuts.Length;i++){
                var cut=cuts[i];var target=plan.Layout[i];
                Require(DrillLayout.Printable(cut,thickness,target.Scale),
                    "H34 轴剖 "+LayeredCutCheck.Label(plan.Layout,i)+" 比例过小，请放大后复核。");
                var matches=actual.Where(v=>v.GetSection() is IDrSection s && s.GetLabel()==LayeredCutCheck.Label(plan.Layout,i)).ToArray();
                Require(matches.Length==1 && ReferenceEquals(matches[0].GetBaseView(),main),"H33 剖面标识或母视图引用有误。");
                var view=matches[0];
                LayeredCutCheck.Line(DrillLine(main,(IDrSection)view.GetSection()),
                    LayerProject(main,origin,cut.Start),LayerProject(main,origin,cut.End));
                LayeredCutCheck.Orientation(cut,(double[])view.ModelToViewTransform.ArrayData,target.Horizontal,target.Scale);
                var box=new ViewEnvelope(view);
                Require(Math.Abs((box.Left+box.Right)*.5-target.Center.X)<.05 &&
                    Math.Abs((box.Top+box.Bottom)*.5-target.Center.Y)<.05,"H33 轴剖视图位置不符。");
                warnings+=DrillNativeMarks.Apply(d.Document,views,view,cut,target,origin,thickness,create,zones,d.Profile.clearanceMm,d.Profile.decimals);
            }
            return warnings;
        }

        Dictionary<string,double> ReviewDrills(Draft d,SheetZones zones){
            Require(IsCurrent(d) && d.Ready && d.Drills!=null,"H31 轴剖面预览尚未完成。");
            var views=new PlateViews((IDrawingDoc)d.Document,allowBack:true,allowSections:true);
            Require(views.Positions().SequenceEqual(d.Positions),"H33 轴剖面或原视图的位置发生变化。");
            var pattern=new Pattern(views.Main);
            Require(pattern.HoleStamp==d.HoleStamp,"H20 逐孔设计记录发生变化。");
            CheckDrillCuts(d,views,pattern.Scheduled,zones,false);
            return DrillReferences(d,views);
        }

        static Dictionary<string,double> DrillReferences(Draft d,PlateViews views){
            var values=new Dictionary<string,double>(StringComparer.Ordinal);
            foreach(var view in views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView))
                foreach(var dim in PlateCoordinates.All(view)){
                    string label=SheetReview.Label(view,dim.GetNameForSelection());
                    Require((d.ExpectedLabels==null || d.ExpectedLabels.ContainsKey(label)) && !values.ContainsKey(label),"H35 轴剖尺寸已改名或重复。");
                    values.Add(label,dim.GetDimension2(0).SystemValue);
                }
            Require(values.Count==d.Drills.Marks,"H35 轴剖尺寸数量不符。");
            return values;
        }

        PlateViews AddDrillCuts(Draft d,PlateViews views,BoreGeometry[] bores,double w,double h,SheetZones zones){
            var prior=views.All.Any(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)?
                ExistingDrills(views,bores,allowPartial:true):null;
            bool addBack=DrillLayout.NeedsRear(bores) && views.Back==null;
            bool complete=prior!=null && prior.Layout.All(x=>x!=null);
            if(complete && !addBack){
                d.Drills=prior;
                d.Drills.Warnings=CheckDrillCuts(d,views,bores,zones,true);
                d.Document.ForceRebuild3(false);
                var retained=new PlateViews((IDrawingDoc)d.Document,allowBack:true,allowSections:true);
                Require(d.Positions.SequenceEqual(retained.Positions()),"H33 已有轴剖位置或比例改变。");
                CheckDrillCuts(d,retained,bores,zones,false);
                return retained;
            }
            var occupied=views.All.Select(v=>new ViewEnvelope(v).Box).ToList();
            foreach(var dim in views.All.SelectMany(PlateCoordinates.All)){
                var mark=new Mark(dim,DisplayReader.Read(dim));
                Require(mark.Review.Count==0,"H34 已有标注范围无法读取，请核对后重新生成轴剖面。");
                occupied.AddRange(mark.Text);occupied.AddRange(mark.Lines);
            }
            LayeredCutLayout rear=null;
            LayeredSections[] chosen=null;
            string reason="";
            var fixedBoxes=occupied.ToArray();
#if !ENGINEER_BUILD
            if(Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_H13_TRACE"),"N",out var traceId)){
                var log=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "SWOffline","fixtures",traceId.ToString("N")+"-layout.log");
                File.WriteAllLines(log,fixedBoxes.Select(box=>string.Join(",",new[]{box.Low(true),box.Low(false),box.High(true),box.High(false)}
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)))));
            }
#endif
            foreach(bool vertical in new[]{false,true}){
                if(prior!=null && vertical!=prior.Vertical)continue;
                LayeredSections[] cuts;
                double thickness;
                try{cuts=DrillPlanes(views.Main,bores,vertical,out thickness);}
                catch(InvalidDataException ex) when(ex.Message.StartsWith("H32 ")){reason+=" "+ex.Message;continue;}
                if(chosen!=null && chosen.Length<=cuts.Length)continue;
                double width=0,height=0;
                if(addBack){
                    var body=(IBody2)((object[])((IPartDoc)views.Main.ReferencedDocument).GetBodies2(0,false)).Single();
                    var lo=LayeredReader.Bounds(body,-1);
                    var hi=LayeredReader.Bounds(body,1);
                    width=BoreGeometry.Mm(hi[0]-lo[0]);height=BoreGeometry.Mm(hi[1]-lo[1]);
                }
                LayeredCutLayout candidateRear=null;
                bool triedRear=false;
                bool FitsRear(LayeredCutLayout[] proposal){
                    triedRear=true;
                    candidateRear=DrillLayout.Rear(width,height,occupied.Concat(proposal.Select(c=>c.Box)).ToArray(),
                        w,h,zones,d.Profile.clearanceMm);
                    return candidateRear!=null;
                }
                var layout=DrillLayout.Plan(cuts,thickness,fixedBoxes,w,h,zones,d.Profile.clearanceMm,prior?.Layout,
                    addBack?(Func<LayeredCutLayout[],bool>)FitsRear:null);
                if(layout==null){
                    reason+=(vertical?" Y":" X")+(triedRear?" Rear 背视图空间不足。":" Sections 轴剖空间不足。");
                    continue;
                }
                rear=candidateRear;
                chosen=cuts;
                d.Drills=new DrillPlan{Vertical=vertical,Layout=layout,Count=cuts.Sum(c=>c.Targets.Length),Marks=bores.Sum(b=>b.Size.SectionMarks),Retained=prior?.Retained??0};
            }
            Require(chosen!=null,"H34 无可用轴剖面，请核对剖切方向、比例及图框净距。"+reason);
            if(addBack){
                var part=(IModelDoc2)views.Main.ReferencedDocument;
                var names=(string[])part.GetModelViewNames();
                int index=(int)swStandardViews_e.swBackView;
                Require(names!=null && names.Length>index,"H33 缺少标准背视方向。");
                var back=((IDrawingDoc)d.Document).CreateDrawViewFromModelView3(part.GetPathName(),names[index],
                    rear.Center.X*.001,rear.Center.Y*.001,0);
                Require(back!=null && back.ReferencedConfiguration==views.Main.ReferencedConfiguration &&
                    ReferenceEquals(back.ReferencedDocument,part),"H33 背视图模型或配置错误。");
                back.ScaleDecimal=rear.Scale;
                d.Document.ForceRebuild3(false);
                Require(Math.Abs(back.ScaleDecimal-rear.Scale)<1e-7,"H34 背视图比例错误。");
            }
            if(!complete)AddNativeCuts(d.Document,views.Main,chosen,d.Drills.Layout);
            var result=new PlateViews((IDrawingDoc)d.Document,allowBack:true,allowSections:true);
            Require(!d.Positions.Except(result.Positions()).Any(),"H33 原视图位置或比例改变。");
            d.Positions=result.Positions();
            d.Drills.Warnings=CheckDrillCuts(d,result,bores,zones,true);
            d.Document.ForceRebuild3(false);
            var rebuilt=new PlateViews((IDrawingDoc)d.Document,allowBack:true,allowSections:true);
            CheckDrillCuts(d,rebuilt,bores,zones,false);
            return rebuilt;
        }
    }
}
