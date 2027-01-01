using System;
using System.Collections.Generic;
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
        // P05/P06, same checks on the actual working copy, reopened output
        // and re-run copy. No save, marking, view or selection call here.
        string[] InspectInstalledChannel(IModelDoc2 doc,IModelDoc2 part,bool delivered,string id){
            bool cross=id=="crosschannel";
            string phase=id+(delivered?"Saved":"Work");
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            string N(double value)=>value.ToString("0.######",CultureInfo.InvariantCulture);
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true,allowTop:true);
            var main=views.Main;
            var side=views.Side;
            var top=views.Top;
            Check(InstalledChannelSite(id) && drawing.GetEditSheet() && drawing.GetSheetCount()==1 &&
                ReferenceEquals(app.IActiveDoc2,doc) && views.All.Count==(cross?5:4) &&
                side!=null && views.Iso!=null && (top!=null)==cross &&
                views.All.All(v=>v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part) &&
                    Near(v.ScaleDecimal,v==views.Iso?1:2)),phase+"Views");
            VerifyInstalledChannel(part,id);
            string record=InstalledChannelRecord(id);
            if(delivered)Probe.AuditChannelRecord(doc,record);

            var store=new ProfileStore(Probe.ProfilePath());
            var set=store.Load(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json"));
            var profile=set.profiles.Single(p=>p.name==set.Default);
            var zones=Probe.MatchZones(drawing,profile);
            var sheet=(ISheet)drawing.GetCurrentSheet();
            double w=0,h=0;
            sheet.GetSize(ref w,ref h);
            Check(store.UsingSeed && zones!=null && Near(w*1000,420) && Near(h*1000,297) &&
                SheetPlan.ScaleMatches(sheet.GetProperties2() as double[],2) &&
                side.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN_GREYED &&
                views.Iso.GetDisplayMode2()==(int)(profile.isoHiddenLines?swDisplayMode_e.swHIDDEN_GREYED:swDisplayMode_e.swHIDDEN),
                phase+"Template");
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Check(boxes[i].Inside(420,297,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),phase+"Layout");

            var section=views.All.Single(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            var parent=cross?side:main;
            var native=(IDrSection)section.GetSection();
            var box=new ViewEnvelope(parent);
            var sectionBox=new ViewEnvelope(section);
            double x=(box.Left+box.Right)/2,y=(box.Top+box.Bottom)/2;
            Check(native.GetLabel()=="A" && ReferenceEquals(section.GetBaseView(),parent) &&
                Near(box.Right-box.Left,cross?32:132) && Near(box.Top-box.Bottom,80) &&
                (cross?sectionBox.Left>box.Right:sectionBox.Top<box.Bottom),phase+"Cut");
            var inverse=((ISketch)parent.GetSketch()).ModelToSketchTransform.IInverse();
            LayeredCutCheck.Line(LayeredCutCheck.SheetLine(native.GetLineInfo() as double[],(double[])inverse.ArrayData),
                cross?new Pt(x,box.Bottom):new Pt(box.Left,y),cross?new Pt(x,box.Top):new Pt(box.Right,y));
            var material=Probe.CheckChannelCut(section);
            var expected=cross?new[]{new[]{0,0,30,18},new[]{0,22,30,40},new[]{36,0,66,18},new[]{36,22,66,40}}:
                new[]{new[]{0,0,66,6},new[]{0,10,66,16}};
            // Measure actual hatch corners in the model frame. Origin (0,-20,0).
            Check(material.Length==expected.Length && expected.All(rect=>material.Count(face=>
                Math.Abs(face.Area-(cross?540:396))<.0001 && face.Vertices.Length==4 &&
                new[]{rect[0],rect[2]}.All(u=>new[]{rect[1],rect[3]}.All(v=>
                    face.Vertices.Count(t=>Near(t.X,u) && Near(t.Y,cross?v-20:0) && Near(t.Z,cross?8:v))==1)))==1),
                phase+"Hatches");

            bool Mouth(IEdge e,int axis){
                var curve=(ICurve)e.GetCurve();
                if(!curve.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                var p=(double[])curve.CircleParams;
                return Near(Math.Abs(p[axis+3]),1) && Near(p[6]*2000,axis==0?4:6) &&
                    Near(p[0]*1000,axis==0?66:33) && Near(p[1]*1000,axis==0?0:20) && Near(p[2]*1000,8);
            }
            var labels=new List<string>();
            // Match one role within the specified view. Both 8 mm ordinates
            // must have their own datum and the specific positive end circle.
            void Take(IView view,int mm,char axis,Func<IEdge,bool> first,Func<IEdge,bool> second=null){
                var d=PlateCoordinates.All(view).Single(a=>Near(a.GetDimension2(0).SystemValue*1000,mm));
                var annotation=(IAnnotation)d.GetAnnotation();
                var entities=annotation.GetAttachedEntities3() as object[];
                Check(annotation.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible && !annotation.IsDangling() &&
                    !d.IsHoleCallout() && !d.GetOverride() && !d.ShowParenthesis && d.ShowDimensionValue &&
                    entities!=null && entities.Length==(second==null?1:2) && entities.All(e=>e is IEdge),phase+"Association"+mm);
                var edges=entities.Cast<IEdge>().ToArray();
                Check(second==null?first(edges[0]):first(edges[0]) && second(edges[1]) ||
                    first(edges[1]) && second(edges[0]),phase+"Witness"+mm);
                bool diameter=axis=='D';
                Check(diameter?d.Type2==(int)swDimensionType_e.swDiameterDimension:
                    EdgeFinishMarks.Projection(d)==(axis=='H'?'Z':'Y'),phase+"Direction"+mm);
                var display=DisplayReader.Read(d);
                var parts=display.Text.Select(t=>t.Text).ToArray();
                Check(display.Issues.Count==0,phase+"Display"+mm);
                if(diameter){
                    Check(d.GetBrokenLeader2()==(int)swDisplayDimensionLeaderText_e.swBrokenLeaderHorizontalText,
                        phase+"Horizontal"+mm);
                    var suffix=mm==4?"贯穿 X+端":"贯穿 Y+端";
                    string text=String.Concat(parts).Trim();
                    Check((d.GetText((int)swDimensionTextParts_e.swDimensionTextSuffix)??"").Trim()==suffix &&
                        text.EndsWith(suffix,StringComparison.Ordinal) && parts.Count(t=>t.Any(char.IsDigit))==1 &&
                        NominalText.PlainStock(new[]{text.Substring(0,text.Length-suffix.Length).TrimEnd()},mm*.001,true),
                        phase+"Callout"+mm);
                }else Check(NominalText.ExactSectionNumber(parts,mm*.001),phase+"Value"+mm);
                labels.Add((diameter?"Ø":"")+N(mm));
            }
            Check(PlateCoordinates.All(main).Count==2 && PlateCoordinates.All(side).Count==4 &&
                (!cross || PlateCoordinates.All(top).Count==3) && PlateCoordinates.All(section).Count==0 &&
                PlateCoordinates.All(views.Iso).Count==0,phase+"Count");
            Take(main,66,'H',e=>ChannelRail(e,0,1,20,2,16));
            Take(main,40,'V',e=>ChannelRail(e,1,0,0,2,16));
            Take(side,16,'H',e=>ChannelRail(e,2,1,20,0,66));
            Take(side,4,'D',e=>Mouth(e,0));
            Take(side,8,'H',e=>ChannelRail(e,1,2,0,0,66),e=>Mouth(e,0));
            Take(side,20,'V',e=>ChannelRail(e,2,1,-20,0,66),e=>Mouth(e,0));
            if(cross){
                Take(top,6,'D',e=>Mouth(e,1));
                Take(top,33,'H',e=>ChannelRail(e,2,0,0,1,20),e=>Mouth(e,1));
                Take(top,8,'V',e=>ChannelRail(e,0,2,0,1,20),e=>Mouth(e,1));
            }
            var review=SheetReview.Read(drawing,zones,profile.clearanceMm);
            if(review.Findings.Count!=0){
                facts[phase+"ReviewCounts"]=String.Join("/",review.Findings.Count,review.TextPairs,review.LinePairs,
                    review.OutsideSheet,review.ZoneHits,review.ForeignText,review.ForeignLines);
                // Keep only allow-listed reasons and numeric witness boxes from this generated sample.
                try{
                    var reasons=new[]{"P03 ","S16 ","显示数据不完整","文字过近","文字压线","孔注或剖面尺寸文字进入自身视图",
                        "文字进入禁放区","尺寸线或引线进入禁放区","尺寸文字超出纸边","尺寸线或引线超出纸边",
                        "视图侵入禁放区","文字接近或进入其他视图","线段接近或进入其他视图",
                        "文字及线段接近或进入其他视图","孔注引线相交","孔注引线与线性尺寸线","关联悬空"};
                    string Box(Footprint f)=>String.Join(",",N(f.Low(true)),N(f.Low(false)),N(f.High(true)),N(f.High(false)));
                    string Target(IAnnotation ann){
                        if(!(ann.GetSpecificAnnotation() is IDisplayDimension d))return "other";
                        var pos=(double[])ann.GetPosition();
                        var mark=new Mark(d,DisplayReader.Read(d));
                        return N(d.GetDimension2(0).SystemValue*1000)+"@"+N(pos[0]*1000)+","+N(pos[1]*1000)+
                            "/T:"+String.Join(";",mark.Text.Take(3).Select(Box))+
                            "/L:"+String.Join(";",mark.Lines.Take(10).Select(Box));
                    }
                    facts[phase+"ReviewIssues"]=String.Join("|",review.Findings.Take(3).Select((s,i)=>
                        (reasons.FirstOrDefault(prefix=>s.StartsWith(prefix,StringComparison.Ordinal))??"other").Trim()+
                        ":"+String.Join("/",review.Targets[i].Take(2).Select(Target))));
                }catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException ||
                    ex is ArgumentException || ex is InvalidCastException || ex is IndexOutOfRangeException || ex is NullReferenceException){
                    facts[phase+"ReviewIssues"]="unavailable";
                }
            }
            Check(review.ViewCount==views.All.Count && review.Count==labels.Count && review.Findings.Count==0,phase+"Review");
            var paper=N(w*1000)+"x"+N(h*1000);
            if(delivered)Check(facts[id+"SheetMm"]==paper,phase+"Paper");
            facts[id+"SheetMm"]=paper;
            facts[phase+"Views"]=N(views.All.Count);
            facts[phase+"Scale"]=SheetPlan.Ratio(main.ScaleDecimal);
            facts[phase+"Marks"]=String.Join("/",labels);
            facts[phase+"Section"]=native.GetLabel()+"/"+N(material.Length);
            facts[phase+"SectionPlane"]=cross?"XY":"XZ";
            facts[phase+"AreasMm2"]=String.Join(",",material.Select(f=>N(Math.Round(f.Area))));
            facts[phase+"Cut"]="axis";
            facts[phase+"Entry"]=cross?"X+/Y+":"X+";
            facts[phase+"References"]="verified";
            return views.Positions().Concat(new[]{record,paper,facts[phase+"Scale"],facts[phase+"Marks"]})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing "))).ToArray();
        }
    }
}
