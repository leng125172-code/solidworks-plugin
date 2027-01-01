using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // TC-SLOT-03. Use the same checks in both commands before review and
        // after reopening. No geometry creation, placement or export here.
        string[] InspectR3(IModelDoc2 doc,IModelDoc2 part,bool delivered,bool rear){
            var id=rear?"r3rear":"r3front";
            var phase=id+(delivered?"Saved":"Work");
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            string N(double mm)=>mm.ToString("0.######",CultureInfo.InvariantCulture);
            double Mm(IDisplayDimension d)=>d.GetDimension2(0).SystemValue*1000;
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,true,true);
            Check(drawing.GetEditSheet() && ReferenceEquals(app.IActiveDoc2,doc) &&
                views.All.Count==(rear?5:4) && views.Side!=null && views.Iso!=null && (views.Back!=null)==rear &&
                views.All.All(v=>v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part)) &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && !part.GetSaveFlag() &&
                !ModelHoleSchedule.HasSchedule(part,"Plate"),phase+"Views");
            var body=(IBody2)((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Single();
            // This independent read derives the physical entrance, floor, wall
            // contours and volume directly from the original model faces.
            var plate=ReadR3Fixture(body,rear);
            var origin=LayeredReader.Bounds(body,-1);
            var entry=rear?views.Back:views.Main;
            if(rear)PlateViews.CheckRearEdges(views.Main);

            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new ProfileStore(Probe.ProfilePath());
            var set=store.Load(seed);
            var profile=set.profiles.Single(p=>p.name==set.Default);
            var zones=Probe.MatchZones(drawing,profile);
            var sheet=(ISheet)drawing.GetCurrentSheet();
            double w=0,h=0;
            sheet.GetSize(ref w,ref h);
            Check(store.UsingSeed && zones!=null && Near(w*1000,profile.widthMm) && Near(h*1000,profile.heightMm) &&
                views.Side.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN_GREYED &&
                views.Iso.GetDisplayMode2()==(int)(profile.isoHiddenLines?swDisplayMode_e.swHIDDEN_GREYED:swDisplayMode_e.swHIDDEN),
                phase+"Template");
            Check(SheetPlan.ScaleMatches(sheet.GetProperties2() as double[],views.Main.ScaleDecimal) &&
                Math.Abs(views.Main.ScaleDecimal-views.Side.ScaleDecimal)<1e-7,phase+"Scale");
            string sheetMm=N(w*1000)+"x"+N(h*1000);
            if(delivered)Check(facts[id+"SheetMm"]==sheetMm,phase+"Paper");
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Check(boxes[i].Inside(profile.widthMm,profile.heightMm,5) &&
                    zones.Conflict(new[]{boxes[i]},5)==null && !boxes.Skip(i+1).Any(box=>boxes[i].Conflicts(box,5)),
                    phase+"Layout");

            var section=views.All.Single(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            var native=(IDrSection)section.GetSection();
            var cut=LayeredSections.Read(plate).Single();
            Check(ReferenceEquals(section.GetBaseView(),views.Main) && native.GetLabel()=="A" &&
                Near(cut.Start.X,35) && Near(cut.Start.Y,0) && Near(cut.End.X,35) && Near(cut.End.Y,70) &&
                cut.Targets.SequenceEqual(new[]{0}) && cut.Faces==1 && Near(cut.Area,988),phase+"Cut");
            var main=(double[])views.Main.ModelToViewTransform.ArrayData;
            Pt Paper(Pt p)=>new Pt(main[9]*1000+(origin[0]*1000+p.X)*main[12],
                main[10]*1000+(origin[1]*1000+p.Y)*main[12]);
            // Cross-check the delivery using the native math utility independently
            // of the product's matrix arithmetic.
            var raw=native.GetLineInfo() as double[];
            Check(raw!=null && raw.Length>0 && raw.Length%6==0,phase+"Line");
            var inverse=((ISketch)views.Main.GetSketch()).ModelToSketchTransform.IInverse();
            var math=(IMathUtility)app.GetMathUtility();
            var paper=new double[raw.Length];
            for(int i=0;i<raw.Length;i+=3){
                var p=(IMathPoint)math.CreatePoint(new[]{raw[i],raw[i+1],raw[i+2]});
                var xyz=(double[])((IMathPoint)p.MultiplyTransform(inverse)).ArrayData;
                Array.Copy(xyz,0,paper,i,3);
            }
            LayeredCutCheck.Line(paper,Paper(cut.Start),Paper(cut.End));
            var hatches=((object[])section.GetFaceHatches()).Cast<IFaceHatch>().ToArray();
            var area=hatches.Sum(f=>((IFace2)f.Face).GetArea()*1e6);
            Check(hatches.Length==1 && Near(area,988),phase+"Hatch");
            var frame=new ViewEnvelope(section);
            var matrix=(double[])section.ModelToViewTransform.ArrayData;
            var plan=LayeredCutLayout.Pinned(new Pt((frame.Left+frame.Right)/2,(frame.Bottom+frame.Top)/2),
                section.ScaleDecimal,Math.Abs(matrix[7])>.5,native.GetLabel());
            // Check the complete hatch polygon, section orientation and both
            // actual edge pairs (mouth to floor and floor to opposite face).
            Check(LayeredNativeDepths.Apply(doc,views,section,plate,cut,plan,origin,false,
                zones,profile.clearanceMm,profile.decimals)==0,phase+"DepthLinks");
            var depths=PlateCoordinates.All(section).OrderBy(d=>d.ShowParenthesis).ToArray();
            Check(depths.Length==2 && !depths[0].ShowParenthesis && depths[1].ShowParenthesis &&
                Near(Mm(depths[0]),6) && Near(Mm(depths[1]),10),phase+"Depth");
            var design=new ModelHoleSchedule.LayerDesign(part,"Plate",plate);
            Check(LayeredMarks.Apply(app,doc,views,plate,false,zones,profile.clearanceMm,design.Stamp)==0,
                phase+"References");

            // 2 stock extents, 1 thickness, 2+2 ordinates, 2 spans, 1 radius,
            // 1 depth and 1 reference web. A rear pocket owns no front ordinates.
            var all=views.All.SelectMany(v=>PlateCoordinates.All(v)).ToArray();
            Check(all.Length==12 && PlateCoordinates.All(views.Main).Count==(rear?2:9) &&
                (!rear || PlateCoordinates.All(views.Back).Count==7) &&
                PlateCoordinates.All(views.Side).Count==1 && PlateCoordinates.All(views.Iso).Count==0,phase+"Count");
            foreach(var d in all){
                var ann=(IAnnotation)d.GetAnnotation();
                Check(!d.GetOverride() && !d.IsHoleCallout() && d.ShowDimensionValue && !ann.IsDangling() &&
                    ann.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible &&
                    ann.GetAttachedEntities3() is object[] edges && edges.Length>0 && edges.All(e=>e is IEdge),
                    phase+"Association");
            }
            string Axis(int axis)=>String.Join(",",PlateCoordinates.Axis(entry,axis).Select(d=>N(Mm(d))));
            string x=Axis(0),y=Axis(1);
            Check(x=="0,17" && y=="0,26",phase+"Datum");
            var dims=PlateCoordinates.All(entry);
            double Span(double expected)=>Mm(dims.Single(d=>!d.ShowParenthesis && Near(Mm(d),expected) &&
                (d.Type2==(int)swDimensionType_e.swLinearDimension || d.Type2==(int)swDimensionType_e.swHorLinearDimension ||
                    d.Type2==(int)swDimensionType_e.swVertLinearDimension)));
            var radial=dims.Single(d=>d.Type2==(int)swDimensionType_e.swRadialDimension);
            var edge=(IEdge)((object[])((IAnnotation)radial.GetAnnotation()).GetAttachedEntities3()).Single();
            var circle=(ICurve)edge.GetCurve();
            Check(circle.IsCircle(),phase+"Circle");
            var c=(double[])circle.CircleParams;
            var display=DisplayReader.Read(radial);
            string label=String.Concat(display.Text.Select(t=>t.Text)).Replace(" ","");
            Check(Near((c[0]-origin[0])*1000,rear?50:20) && Near((c[1]-origin[1])*1000,45) &&
                Near((c[2]-origin[2])*1000,rear?0:16) && Near(c[6]*1000,3) && Near(Mm(radial),3) &&
                !radial.ShowParenthesis && radial.GetBrokenLeader2()==(int)swDisplayDimensionLeaderText_e.swBrokenLeaderHorizontalText &&
                display.Issues.Count==0 && display.Text.All(f=>Math.Abs(f.RawAngle)<1e-6) && label=="4-R3",phase+"Radius");

            var web=depths[1];
            var webText=DisplayReader.Read(web).Text.Select(t=>t.Text).ToArray();
            bool explicitBrackets=NominalText.Matches(webText,.010,true);
            Check(explicitBrackets || (webText.Length==1 &&
                System.Text.RegularExpressions.Regex.IsMatch(webText[0].Trim(),@"\A10([.,]0+)?\z")),phase+"WebText");
            facts[phase+"WebDisplay"]=explicitBrackets?"text":"native";
            var refs=new System.Collections.Generic.Dictionary<string,double>{
                [NominalText.SectionEdgeKey(SheetReview.Label(section,web.GetNameForSelection()))]=.010
            };
            var report=SheetReview.Read(drawing,zones,profile.clearanceMm,layered:true,drillRefs:refs,drillDigits:profile.decimals);
            if(report.Count!=12 || report.ViewCount!=views.All.Count || report.Findings.Count!=0){
                // Only record bounded numeric footprints for this generated fixture.
                // Do not copy the report text, annotation names or document metadata.
                facts[phase+"ReviewCount"]=report.Count+"/"+report.ViewCount+"/"+report.Findings.Count;
                try{
                    var reasons=new[]{"P03 ","显示数据不完整","文字过近","文字压线","孔注或剖面尺寸文字进入自身视图",
                        "文字进入禁放区","尺寸线或引线进入禁放区","尺寸文字超出纸边","尺寸线或引线超出纸边",
                        "视图侵入禁放区","文字接近或进入其他视图","线段接近或进入其他视图",
                        "文字及线段接近或进入其他视图","孔注引线相交","孔注引线与线性尺寸线","关联悬空"};
                    string Box(Footprint f)=>String.Join(",",N(f.Low(true)),N(f.Low(false)),N(f.High(true)),N(f.High(false)));
                    string Target(IAnnotation ann){
                        if(!(ann.GetSpecificAnnotation() is IDisplayDimension d))return "other";
                        var pos=(double[])ann.GetPosition();
                        var mark=new Mark(d,DisplayReader.Read(d));
                        return N(Mm(d))+"@"+N(pos[0]*1000)+","+N(pos[1]*1000)+
                            "/T:"+String.Join(";",mark.Text.Take(3).Select(Box))+
                            "/L:"+String.Join(";",mark.Lines.Take(10).Select(Box));
                    }
                    facts[phase+"Issues"]=String.Join("|",report.Findings.Take(8).Select((s,i)=>
                        (reasons.FirstOrDefault(prefix=>s.StartsWith(prefix,StringComparison.Ordinal))??"other").Trim()+
                        ":"+String.Join("/",report.Targets[i].Take(2).Select(Target))));
                }catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException ||
                    ex is InvalidCastException || ex is IndexOutOfRangeException || ex is NullReferenceException){
                    facts[phase+"Issues"]="unavailable";
                }
            }
            Check(report.Count==12 && report.ViewCount==views.All.Count && report.Findings.Count==0,phase+"Review");
            var record=LayerRecord.Create(plate,"Plate",design.Stamp,report.Count,views.Iso.GetDisplayMode2());
            if(delivered)Probe.AuditSlotRecord(doc,record);
            facts[id+"SheetMm"]=sheetMm;
            facts[phase+"Views"]=N(views.All.Count);
            facts[phase+"Scale"]=SheetPlan.Ratio(views.Main.ScaleDecimal);
            facts[phase+"X"]=x;
            facts[phase+"Y"]=y;
            facts[phase+"Marks"]=N(Span(36))+"/"+N(Span(22))+"/"+label;
            facts[phase+"Depth"]=N(Mm(depths[0]))+"/("+N(Mm(depths[1]))+")";
            facts[phase+"Section"]=native.GetLabel()+"/"+N(hatches.Length)+"/"+N(area);
            facts[phase+"References"]="verified";
            return views.Positions().Concat(new[]{record,sheetMm,facts[phase+"Scale"]})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing "))).ToArray();
        }
    }
}
