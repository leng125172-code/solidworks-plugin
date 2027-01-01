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
        // P01–P04/X10. Audit the active menu result, its reopened delivery and
        // the second drawing invocation without adding, selecting or moving marks.
        string[] InspectFinish(IModelDoc2 doc,IModelDoc2 part,bool delivered,string mode){
            var id=FinishId(mode);
            var phase=id+(delivered?"Saved":"Work");
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            string N(double n)=>n.ToString("0.######",CultureInfo.InvariantCulture);
            bool inner=id=="innerround",round=inner || id=="outerround";
            double run=inner?5:id=="eqbevel"?3:6,rise=round?run:3;
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true);
            Check(FinishMode(mode) && drawing.GetEditSheet() && ReferenceEquals(doc,app.IActiveDoc2) &&
                views.All.Count==4 && views.Iso!=null && views.Side!=null &&
                views.All.All(v=>v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part)) &&
                !part.GetSaveFlag() && !ModelHoleSchedule.HasSchedule(part,"Plate"),phase+"Views");
            VerifyFinishBody(part,mode);
            var body=(IBody2)((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Single();
            var origin=LayeredReader.Bounds(body,-1);
            // VerifyFinishBody compared the literal, resolved configuration value.
            var record=FinishRecord(id);
            if(delivered)Probe.AuditFinishRecord(doc,record);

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
            var points=inner?
                new[]{new Pt(0,0),new Pt(40,0),new Pt(40,28),new Pt(20,28),new Pt(20,21),new Pt(15,16),new Pt(0,16)}:
                new[]{new Pt(0,0),new Pt(40,0),new Pt(40,16),new Pt(run,16),new Pt(0,16-rise)};
            bool At(double[] p,double a,double b,double c)=>Near((p[0]-origin[0])*1000,a) &&
                Near((p[1]-origin[1])*1000,b) && Near((p[2]-origin[2])*1000,c);
            int Vertex(object vertex){
                var p=(double[])((IVertex)vertex).GetPoint();
                int i=Array.FindIndex(points,t=>At(p,33,t.X,t.Y));
                Check(i>=0,phase+"Vertex");
                return i;
            }
            int Segment(IEdge edge){
                int a=Vertex(edge.GetStartVertex()),b=Vertex(edge.GetEndVertex());
                int i=(a+1)%points.Length==b?a:b;
                Check((i+1)%points.Length==(i==a?b:a),phase+"Endpoints");
                var curve=(ICurve)edge.GetCurve();
                if(round && i==(inner?4:3)){
                    Check(curve.IsCircle(),phase+"Arc");
                    var c=(double[])curve.CircleParams;
                    double y=inner?15:6,z=inner?21:10,u=(inner?1:-1)*run/Math.Sqrt(2);
                    bool OnTrim(double offset){
                        double yy=y+offset,zz=z-offset;
                        var hit=edge.GetClosestPointOn(origin[0]+.033,origin[1]+yy*.001,origin[2]+zz*.001) as double[];
                        Check(hit!=null && hit.Length>=3 && hit.Take(3).All(v=>!double.IsInfinity(v) &&
                            !double.IsNaN(v)),phase+"TrimWitness");
                        return At(hit,33,yy,zz);
                    }
                    Check(At(c,33,y,z) && Near(Math.Abs(c[3]),1) && Near(c[6]*1000,run) &&
                        OnTrim(u) && !OnTrim(-u),phase+"Fillet");
                }else Check(curve.IsLine(),phase+"Line");
                return i;
            }
            var hatches=(object[])section.GetFaceHatches();
            Check(section.GetFaceHatchCount()==1 && hatches!=null && hatches.Length==1,phase+"HatchCount");
            var face=(IFace2)((IFaceHatch)hatches[0]).Face;
            double delta=round?run*run*(1-Math.PI/4):run*rise/2;
            Check(face.GetLoopCount()==1 && ((ISurface)face.GetSurface()).IsPlane() &&
                Near(face.GetArea()*1e6,inner?880+delta:640-delta) &&
                ((object[])face.GetEdges()).Cast<IEdge>().Select(Segment).OrderBy(i=>i)
                    .SequenceEqual(Enumerable.Range(0,points.Length)),phase+"Hatch");

            // Consume each role exactly once. Equal chamfer legs have the same
            // value and vertex pair, so their two native axes are indispensable.
            var marks=new List<string>();
            var byRole=new Dictionary<string,IDisplayDimension>();
            object[] Links(IDisplayDimension d){
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=ann.GetAttachedEntities3() as object[];
                Check(!ann.IsDangling() && ann.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible &&
                    !d.IsHoleCallout() && !d.GetOverride() && !d.ShowParenthesis && d.ShowDimensionValue &&
                    refs!=null && refs.Length>0,phase+"Association");
                return refs;
            }
            var main=PlateCoordinates.All(views.Main);
            var cut=PlateCoordinates.All(section);
            int count=inner?6:round?4:5;
            Check(main.Count==1 && cut.Count==count-1 && PlateCoordinates.All(views.Side).Count==0 &&
                PlateCoordinates.All(views.Iso).Count==0,phase+"Count");
            int End(IEdge edge){
                var a=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)edge.GetEndVertex()).GetPoint();
                if(((ICurve)edge.GetCurve()).IsLine()){
                    foreach(int end in new[]{0,66}){
                        double low=inner?20:run,top=inner?28:16;
                        if(At(a,end,low,top) && At(b,end,40,top) || At(b,end,low,top) && At(a,end,40,top))return end;
                    }
                }
                return -1;
            }
            var ends=Links(main[0]);
            Check(ends.Length==2 && ends.OfType<IEdge>().Select(End).OrderBy(i=>i).SequenceEqual(new[]{0,66}),
                phase+"Ends");
            byRole.Add("Length",main[0]);
            foreach(var d in cut){
                var refs=Links(d);
                string key;
                if(refs.All(r=>r is IVertex)){
                    Check(!round && refs.Select(Vertex).OrderBy(i=>i).SequenceEqual(new[]{3,4}),phase+"BevelVertices");
                    key=EdgeFinishMarks.Projection(d).ToString();
                    Check(key=="Y" || key=="Z",phase+"BevelDirection");
                }else{
                    Check(refs.All(r=>r is IEdge),phase+"EdgeType");
                    key=String.Join(",",refs.Cast<IEdge>().Select(Segment).OrderBy(i=>i));
                }
                Check(!byRole.ContainsKey(key),phase+"Duplicate");
                byRole.Add(key,d);
            }
            void Take(string key,char axis,double expected){
                Check(byRole.TryGetValue(key,out var d),phase+"Missing");
                byRole.Remove(key);
                bool angle=axis=='A',radius=axis=='R';
                int type=(int)(angle?swDimensionType_e.swAngularDimension:radius?swDimensionType_e.swRadialDimension:
                    axis=='H'?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension);
                double actual=d.GetDimension2(0).SystemValue*(angle?180/Math.PI:1000);
                Check((d.Type2==type || !angle && !radius &&
                    (key!="Z" && key!="Y" || EdgeFinishMarks.Projection(d).ToString()==key) &&
                    d.Type2==(int)swDimensionType_e.swLinearDimension) && Near(actual,expected),phase+"Value");
                var display=DisplayReader.Read(d);
                var parts=display.Text.Select(t=>t.Text).ToArray();
                var text=String.Concat(parts).Trim().Replace("<MOD-DEG>","°").Replace(',','.');
                string label=angle?actual.ToString("0.0000",CultureInfo.InvariantCulture)+"°":(radius?"R":"")+N(actual);
                Check(display.Issues.Count==0 && (angle?StepWitness.AngleText(parts,actual) && text==label:
                    radius?text.StartsWith("R",StringComparison.Ordinal) && parts.Count(s=>s.Any(char.IsDigit))==1 &&
                        NominalText.Matches(text.Substring(1),expected*.001):
                    NominalText.PlainStock(parts,expected*.001,false)),phase+"Text");
                marks.Add(label);
            }
            Take("Length",'H',66);
            Take(inner?"1,6":"1,4",'V',40);
            Take(inner?"0,5":"0,2",'H',16);
            if(inner){
                Take("1,3",'V',20);
                Take("2,5",'H',12);
            }
            if(round)Take(inner?"4":"3",'R',run);
            else{
                if(id!="anglez")Take("Y",'V',run);
                if(id!="angley")Take("Z",'H',rise);
                if(id=="angley")Take("2,3",'A',Math.Atan(.5)*180/Math.PI);
                if(id=="anglez")Take("3,4",'A',Math.Atan(2)*180/Math.PI);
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
        internal static void AuditFinishRecord(IModelDoc2 doc,string record)=>
            VerifyDesignDigest(doc,SectionDesign.Axial,record,false,"J13");
    }
}
