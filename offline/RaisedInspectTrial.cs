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
        // P07 / P08 / P11. Observe the installed menu on the working drawing, saved
        // delivery and repeated command. DraftTrial compares the original anchors.
        string[] InspectRaised(IModelDoc2 doc,IModelDoc2 part,bool delivered,string mode){
            var id=RaisedId(mode);
            var phase=id+(delivered?"Saved":"Work");
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            string N(double n)=>n.ToString("0.######",CultureInfo.InvariantCulture);
            bool step=id=="raisedstep",boss=id=="raisedboss";
            Check(RaisedMode(mode) && (step || boss || id=="raisedrib") && doc is IDrawingDoc && part is IPartDoc,
                phase+"Mode");
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true);
            Check(drawing.GetEditSheet() && ReferenceEquals(doc,app.IActiveDoc2) &&
                views.All.Count==4 && views.Iso!=null && views.Side!=null &&
                views.All.All(v=>v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part)) &&
                !part.GetSaveFlag() && !ModelHoleSchedule.HasSchedule(part,"Plate"),phase+"Views");
            VerifyRaisedBody(part,mode);
            var body=RaisedStock(part);
            var origin=LayeredReader.Bounds(body,-1);
            // VerifyRaisedBody compared the literal, resolved configuration value.
            var record=RaisedRecord(id);
            if(delivered)Probe.AuditRaisedRecord(doc,record);

            var store=new ProfileStore(Probe.ProfilePath());
            var set=store.Load(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json"));
            var profile=set.profiles.Single(p=>p.name==set.Default);
            var zones=Probe.MatchZones(drawing,profile);
            var sheet=(ISheet)drawing.GetCurrentSheet();
            double w=0,h=0;
            sheet.GetSize(ref w,ref h);
            var scale=views.Main.ScaleDecimal;
            Check(store.UsingSeed && zones!=null && Near(w*1000,profile.widthMm) && Near(h*1000,profile.heightMm) &&
                SheetPlan.ScaleMatches(sheet.GetProperties2() as double[],scale) && Near(views.Side.ScaleDecimal,scale) &&
                views.Side.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN_GREYED &&
                views.Iso.GetDisplayMode2()==(int)(profile.isoHiddenLines?swDisplayMode_e.swHIDDEN_GREYED:swDisplayMode_e.swHIDDEN),
                phase+"Template");
            var boxes=views.All.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Check(boxes[i].Inside(profile.widthMm,profile.heightMm,5) &&
                    zones.Conflict(new[]{boxes[i]},5)==null && !boxes.Skip(i+1).Any(b=>boxes[i].Conflicts(b,5)),phase+"Layout");

            var section=views.All.Single(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            var native=(IDrSection)section.GetSection();
            var front=new ViewEnvelope(views.Main);
            double x=(front.Left+front.Right)/2;
            Check(ReferenceEquals(section.GetBaseView(),views.Main) && native.GetLabel()=="A" &&
                Near(front.Right-front.Left,66*scale) && Near(front.Top-front.Bottom,40*scale),phase+"Cut");
            AxialSectionCheck.Verify(true,native.GetLabel(),(double[])section.ModelToViewTransform.ArrayData,
                scale,section.ScaleDecimal,Probe.CutLineOnSheet(views.Main),x,front.Bottom,front.Top);
            var inverse=((ISketch)views.Main.GetSketch()).ModelToSketchTransform.IInverse();
            LayeredCutCheck.Line(LayeredCutCheck.SheetLine(native.GetLineInfo() as double[],(double[])inverse.ArrayData),
                new Pt(x,front.Bottom),new Pt(x,front.Top));

            // Index the expected YZ polygon independently from the mark generator.
            // Hatches and attached edges must both lie in the mid-plane X=33.
            var points=step?
                new[]{new Pt(0,0),new Pt(40,0),new Pt(40,28),new Pt(20,28),new Pt(20,16),new Pt(0,16)}:
                boss?new[]{new Pt(0,0),new Pt(40,0),new Pt(40,16),new Pt(32,16),new Pt(32,28),new Pt(8,28),
                    new Pt(8,16),new Pt(0,16)}:
                new[]{new Pt(0,0),new Pt(40,0),new Pt(40,16),new Pt(22,16),new Pt(22,30),new Pt(18,30),
                    new Pt(18,16),new Pt(0,16)};
            bool At(double[] p,double a,double b,double c)=>p!=null && p.Length>=3 && Near((p[0]-origin[0])*1000,a) &&
                Near((p[1]-origin[1])*1000,b) && Near((p[2]-origin[2])*1000,c);
            int Vertex(object vertex){
                var p=(vertex as IVertex)?.GetPoint() as double[];
                int i=Array.FindIndex(points,t=>At(p,33,t.X,t.Y));
                Check(i>=0,phase+"Vertex");
                return i;
            }
            int Segment(IEdge edge){
                int a=Vertex(edge.GetStartVertex()),b=Vertex(edge.GetEndVertex());
                int i=(a+1)%points.Length==b?a:b;
                Check((i+1)%points.Length==(i==a?b:a),phase+"Endpoints");
                Check(((ICurve)edge.GetCurve()).IsLine(),phase+"Line");
                return i;
            }
            var hatches=(object[])section.GetFaceHatches();
            Check(section.GetFaceHatchCount()==1 && hatches!=null && hatches.Length==1,phase+"HatchCount");
            var face=(IFace2)((IFaceHatch)hatches[0]).Face;
            Check(face!=null && face.GetLoopCount()==1 && ((ISurface)face.GetSurface()).IsPlane() &&
                Near(face.GetArea()*1e6,step?880:boss?928:696) &&
                ((object[])face.GetEdges()).Cast<IEdge>().Select(Segment).OrderBy(i=>i)
                    .SequenceEqual(Enumerable.Range(0,points.Length)),phase+"Hatch");

            // Opposite lands are both at Z=16. A numeric-only comparison would
            // silently accept the wrong attachment. Check both complete edges.
            var marks=new List<string>();
            var byRole=new Dictionary<string,IDisplayDimension>();
            IEdge[] Links(IDisplayDimension d,bool allowCircle=false){
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=ann?.GetAttachedEntities3() as object[];
                Check(ann!=null && !ann.IsDangling() && ann.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible &&
                    !d.IsHoleCallout() && !d.GetOverride() && !d.ShowParenthesis && d.ShowDimensionValue &&
                    refs!=null && (refs.Length==2 || allowCircle && refs.Length==1) && refs.All(r=>r is IEdge),phase+"Association");
                return refs.Cast<IEdge>().ToArray();
            }
            var main=PlateCoordinates.All(views.Main);
            var cut=PlateCoordinates.All(section);
            int count=step?5:boss?7:6,mainCount=boss?4:1;
            Check(RaisedMarkCount(id)==count && main.Count==mainCount && cut.Count==count-mainCount && PlateCoordinates.All(views.Side).Count==0 &&
                PlateCoordinates.All(views.Iso).Count==0,phase+"Count");
            int End(IEdge edge){
                var a=(edge.GetStartVertex() as IVertex)?.GetPoint() as double[];
                var b=(edge.GetEndVertex() as IVertex)?.GetPoint() as double[];
                if(((ICurve)edge.GetCurve()).IsLine()){
                    double span=step?20:boss?40:18;
                    foreach(int end in new[]{0,66}){
                        if(At(a,end,0,16) && At(b,end,span,16) || At(b,end,0,16) && At(a,end,span,16))return end;
                    }
                }
                return -1;
            }
            // A projected lower rim has the same apparent diameter and centre.
            // Only the unique visible, full rim on the Z=28 roof can own all three marks.
            bool Roof(IEdge edge){
                var curve=(ICurve)edge.GetCurve();
                if(!curve.IsCircle() || edge.GetStartVertex()!=null || edge.GetEndVertex()!=null)return false;
                var c=curve.CircleParams as double[];
                return c!=null && c.Length>=7 && At(c,33,20,28) && Near(c[3],0) && Near(c[4],0) &&
                    Near(Math.Abs(c[5]),1) && Near(c[6]*2000,24);
            }
            IEdge top=null;
            if(boss){
                var visible=(object[])views.Main.GetVisibleEntities2(views.Main.RootDrawingComponent.Component,
                    (int)swViewEntityType_e.swViewEntityType_Edge);
                var circles=visible.Cast<IEdge>().Where(Roof).ToArray();
                Check(circles.Length==1,phase+"TopCircle");
                top=circles[0];
            }
            string MainRole(IEdge[] refs){
                if(refs.Length==2 && refs.Select(End).OrderBy(i=>i).SequenceEqual(new[]{0,66}))return "Length";
                Check(boss && refs.Count(e=>Roof(e) && app.IsSame(e,top)==1)==1,phase+"CircleLink");
                if(refs.Length==1)return "Diameter";
                var datum=refs.Single(e=>!Roof(e));
                if(End(datum)==0)return "X";
                var a=(datum.GetStartVertex() as IVertex)?.GetPoint() as double[];
                var b=(datum.GetEndVertex() as IVertex)?.GetPoint() as double[];
                Check(((ICurve)datum.GetCurve()).IsLine() &&
                    (At(a,0,0,16) && At(b,66,0,16) || At(b,0,0,16) && At(a,66,0,16)),phase+"YDatum");
                return "Y";
            }
            void Add(string key,IDisplayDimension d){
                Check(!byRole.ContainsKey(key),phase+"Duplicate");
                byRole.Add(key,d);
            }
            foreach(var d in main)Add(MainRole(Links(d,boss)),d);
            foreach(var d in cut)Add(String.Join(",",Links(d).Select(Segment).OrderBy(i=>i)),d);
            void Take(string key,char axis,double expected){
                Check(byRole.TryGetValue(key,out var d),phase+"Missing");
                byRole.Remove(key);
                bool diameter=axis=='D';
                int type=(int)(diameter?swDimensionType_e.swDiameterDimension:axis=='H'?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension);
                var dimension=d.GetDimension2(0);
                bool linear=!diameter && d.Type2==(int)swDimensionType_e.swLinearDimension &&
                    (!boss || EdgeFinishMarks.Projection(d)==(axis=='H'?'Z':'Y'));
                Check(dimension!=null && (d.Type2==type || linear) &&
                    Near(dimension.SystemValue*1000,expected),phase+"Value");
                var display=DisplayReader.Read(d);
                var parts=display.Text.Select(t=>t.Text).ToArray();
                Check(display.Issues.Count==0 && (diameter?NominalText.PlainStock(parts,expected*.001,true):
                    NominalText.ExactSectionNumber(parts,expected*.001)),phase+"Text");
                marks.Add((diameter?"Ø":"")+N(expected));
            }
            Take("Length",'H',66);
            Take(step?"1,5":"1,7",'V',40);
            Take(step?"0,4":"0,6",'H',16);
            Take(step?"2,4":"4,6",'H',step || boss?12:14);
            if(boss){
                Take("X",'H',33);
                Take("Y",'V',20);
                Take("Diameter",'D',24);
            }else{
                Take(step?"1,3":"3,5",'V',step?20:4);
                if(!step)Take("5,7",'V',18);
            }
            Check(byRole.Count==0 && marks.Count==count,phase+"Roles");
            var review=SheetReview.Read(drawing,zones,profile.clearanceMm,layered:true);
            if(review.Findings.Count!=0){
                // Keep diagnostics bounded to these generated parts.
                var reasons=new[]{"P03 ","显示数据不完整","孔注或剖面尺寸文字进入自身视图",
                    "文字过近","文字压线","文字进入禁放区","尺寸线或引线进入禁放区"};
                string Reason(string text)=>reasons.FirstOrDefault(r=>text.StartsWith(r,StringComparison.Ordinal))??"other";
                facts[phase+"Issues"]=String.Join("|",review.Findings.Take(6).Select(Reason));
                facts[phase+"ReviewCounts"]=String.Join("/",review.Findings.Count,review.TextPairs,review.LinePairs,
                    review.OutsideSheet,review.ZoneHits,review.ForeignText,review.ForeignLines);
            }
            Check(review.ViewCount==4 && review.Count==count && review.Findings.Count==0,phase+"Review");
            var sheetMm=N(w*1000)+"x"+N(h*1000);
            if(delivered)Check(facts[id+"SheetMm"]==sheetMm,phase+"Paper");
            facts[id+"SheetMm"]=sheetMm;
            facts[phase+"Views"]=N(views.All.Count);
            facts[phase+"Scale"]=SheetPlan.Ratio(scale);
            facts[phase+"Marks"]=String.Join("/",marks);
            facts[phase+"Section"]=native.GetLabel()+"/"+N(hatches.Length);
            facts[phase+"References"]="verified";
            return views.Positions().Concat(new[]{record,sheetMm,facts[phase+"Scale"],facts[phase+"Marks"]})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing "))).ToArray();
        }
    }
    public sealed partial class Probe {
        internal static void AuditRaisedRecord(IModelDoc2 doc,string record)=>
            VerifyDesignDigest(doc,SectionDesign.Axial,record,false,"J13");
    }
}
