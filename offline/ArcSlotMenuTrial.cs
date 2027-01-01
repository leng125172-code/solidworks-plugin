using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool NotchMode(string mode)=>mode=="engnotchpart" || mode=="engnotchdrawing";
        static bool ArcSlotMode(string mode)=>mode=="engarcslotpart" || mode=="engarcslotdrawing";

        // Native counterpart of examples/arc-slot.step. Only the blank part
        // and (for the drawing route) existing width and X group are seeded.
        void MakeArcSlot(IModelDoc2 part,string path){
            var fixture=Path.GetFileName(Path.GetDirectoryName(path));
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path);
            object[] Bodies()=>((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            var sm=part.SketchManager;
            Check(Owned() && Guid.TryParseExact(fixture,"N",out _) && (Bodies()?.Length??0)==0 &&
                sm.ActiveSketch==null,"arcslotBlank");
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            var front=(IFeature)part.FirstFeature();
            while(front!=null && front.GetTypeName2()!="RefPlane")front=(IFeature)front.GetNextFeature();
            Check(front!=null && front.Select2(false,0),"arcslotPlane");
            sm.InsertSketch(true);
            Check(sm.ActiveSketch!=null && sm.CreateCornerRectangle(0,0,0,.160,.120,0)!=null,"arcslotRect");
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.015,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null && Owned(),"arcslotStock");
            part.ClearSelection2(true);
            var stock=(IBody2)Bodies().Single();
            var face=((object[])stock.GetFaces()).Cast<IFace2>().Single(f=>
                ((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]>.999999);
            Check(((IEntity)face).Select4(false,null),"arcslotFace");
            sm.InsertSketch(true);
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            Pt Local(Pt p){
                var vertex=(IMathPoint)math.CreatePoint(new[]{p.X*.001,p.Y*.001,.015});
                var xyz=(double[])((IMathPoint)vertex.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(xyz[2])<1e-8,"arcslotSketchPlane");
                return new Pt(xyz[0],xyz[1]);
            }
            Pt Unit(double angle)=>new Pt(Math.Cos(angle*Math.PI/180),Math.Sin(angle*Math.PI/180));
            var c=new Pt(75,60);
            Pt At(double r,double a)=>c+Unit(a)*r;
            void Arc(Pt start,Pt end,Pt mid){
                var a=Local(start);var b=Local(end);var m=Local(mid);
                Check(sm.Create3PointArc(a.X,a.Y,0,b.X,b.Y,0,m.X,m.Y,0)!=null,"arcslotSketchArc");
            }
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                Arc(At(44,-30),At(44,80),At(44,25));
                Arc(At(44,80),At(36,80),At(40,80)+Unit(170)*4);
                Arc(At(36,80),At(36,-30),At(36,25));
                Arc(At(36,-30),At(44,-30),At(40,-30)+Unit(-120)*4);
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureCut3(true,false,false,(int)swEndConditions_e.swEndCondThroughAll,
                0,.015,0,false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false)!=null,"arcslotCut");
            part.ForceRebuild3(false);
            Check(Owned() && part.ConfigurationManager.ActiveConfiguration.Name=="Plate","arcslotOwner");
            Save(part,path);
            Check(!part.GetSaveFlag() && part.GetPathName()==path && ReferenceEquals(app.IActiveDoc2,part),"arcslotSavedSource");
            facts["fixtureId"]=fixture;
            facts["partHash"]=LayeredHash(path);
        }

        string[] InspectSlot(IModelDoc2 doc,IModelDoc2 part,bool delivered,bool notch){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing);
            var id=notch?"notch":"arcslot";
            var phase=id+(delivered?"Saved":"Work");
            Check(views.All.Count==3 && views.Side!=null && views.Iso!=null &&
                views.All.All(v=>v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part)),phase+"Views");
            var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
            Check(!ModelHoleSchedule.HasSchedule(part,"Plate"),phase+"NoSchedule");
            if(notch){
                var props=((ISheet)drawing.GetCurrentSheet()).GetProperties2() as double[];
                Check(SheetPlan.ScaleMatches(props,views.Main.ScaleDecimal) &&
                    Math.Abs(views.Side.ScaleDecimal-views.Main.ScaleDecimal)<1e-7,phase+"Scale");
                facts[phase+"Scale"]=SheetPlan.Ratio(views.Main.ScaleDecimal);
            }
            var plate=notch?ReadNotchFixture(body):ReadArcFixture(body);
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            var slot=plate.ArcSlots.SingleOrDefault();
            if(notch){
                Check(plate.Sites.Length==4 && slot==null && plate.Bores.Length==0 &&
                    Near(plate.Width,150) && Near(plate.Height,160) && Near(plate.Thickness,16),phase+"Stock");
                var spans=LayeredLengths.Read(plate);
                var widths=LayeredWidths.Read(plate);
                Check(spans.Length==4 && widths.Length==4 && spans.All(span=>span.Open && !span.Back) &&
                    widths.All(width=>!width.Back && width.ThroughLabel),phase+"Shape");
                facts[phase+"Marks"]=String.Join(",",plate.Sites.Select((site,i)=>
                    N(widths.Single(w=>w.Site==i).Value)+"/"+N(spans.Single(l=>l.Site==i).Value)+"/"+site.Type));
            }else{
                Check(plate!=null && plate.ArcSlots.Length==1 && plate.Sites.Length==0 && plate.Bores.Length==0 &&
                    Near(plate.Width,160) && Near(plate.Height,120) && Near(plate.Thickness,15),phase+"Stock");
                Check(slot.Type==SlotProfile.Kind.Through && Near(slot.Depth,15) && Near(slot.Web,0) &&
                    Near(slot.Center.X,75) && Near(slot.Center.Y,60) && Near(slot.Radius,40) && Near(slot.Width,8) &&
                    Near(slot.StartDegrees,330) && Near(slot.Degrees,110),phase+"Shape");
            }
            var main=PlateCoordinates.All(views.Main);
            Check(main.Count==(notch?16:10) && PlateCoordinates.All(views.Side).Count==1 && PlateCoordinates.All(views.Iso).Count==0 &&
                views.All.SelectMany(v=>PlateCoordinates.All(v)).All(d=>!d.GetOverride() && !d.IsHoleCallout() &&
                    !((IAnnotation)d.GetAnnotation()).IsDangling()),phase+"Dimensions");
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new ProfileStore(Probe.ProfilePath());
            var set=store.Load(seed);
            var profile=set.profiles.Single(p=>p.name==set.Default);
            var zones=Probe.MatchZones(drawing,profile);
            Check(store.UsingSeed && zones!=null,phase+"Template");
            var design=new ModelHoleSchedule.LayerDesign(part,"Plate",plate);
            try{
                Check(LayeredMarks.Apply(app,doc,views,plate,false,zones,profile.clearanceMm,design.Stamp)==0,phase+"References");
            }catch(InvalidDataException ex) when(notch && ex.Message.StartsWith("G56 ",StringComparison.Ordinal)){
                // R171 had a G56 but no retained working copy. Keep only bounded
                // numeric display data from the four synthetic width dimensions.
                // Never change placement or turn a failed inspection into a pass.
                var key=phase+"WidthTrace";
                facts[key+"Reason"]=ex.Message.StartsWith("G56 开口槽贯穿文字",StringComparison.Ordinal)?
                    "self-clearance":"reference";
                try{
                    string Trace(IDisplayDimension dim){
                        var snapshot=DisplayReader.Read(dim);
                        var mark=new Mark(dim,snapshot);
                        string Box(Footprint f)=>String.Join(",",N(f.Low(true)),N(f.Low(false)),N(f.High(true)),N(f.High(false)));
                        var pos=(double[])((IAnnotation)dim.GetAnnotation()).GetPosition();
                        return N(pos[0]*1000)+","+N(pos[1]*1000)+"@"+dim.GetBrokenLeader2()+
                            "/"+mark.Review.Count+"/"+EdgeNotch.WidthClear(mark.Text,mark.Lines,profile.clearanceMm)+
                            "/T:"+String.Join(";",mark.Text.Take(4).Select(Box))+
                            "/L:"+String.Join(";",mark.Lines.Take(12).Select(Box));
                    }
                    facts[key]=String.Join("|",main.Where(d=>Near(d.GetDimension2(0).SystemValue*1000,10))
                        .Take(4).Select(Trace));
                }catch(Exception traceError) when(traceError is System.Runtime.InteropServices.COMException ||
                    traceError is InvalidCastException || traceError is NullReferenceException ||
                    traceError is ArgumentException || traceError is IndexOutOfRangeException){
                    facts[key]="unavailable";
                }
                throw;
            }
            var refs=notch?null:ArcSlotMarks.RadiusReferences(views,slot);
            var report=SheetReview.Read(drawing,zones,profile.clearanceMm,layered:true,drillRefs:refs);
            if(notch && (report.Count!=17 || report.Findings.Count!=0)){
                // R167: the review dialog only reports some errors as codes.
                // Retain numeric witnesses, not document names or dialog text.
                facts[phase+"ReviewCount"]=report.Count+"/"+report.Findings.Count;
                try{
                    string Reason(string text){
                        foreach(var code in new[]{"P03 ","S16 ","J18 ","显示数据不完整","关联悬空","文字过近",
                            "文字压线","文字进入禁放区","尺寸线或引线进入禁放区","尺寸文字超出纸边",
                            "尺寸线或引线超出纸边","视图侵入禁放区","文字接近或进入其他视图",
                            "线段接近或进入其他视图","文字及线段接近或进入其他视图"})
                            if(text.StartsWith(code,StringComparison.Ordinal))return code.Trim();
                        return "other";
                    }
                    string Target(IAnnotation ann){
                        if(!(ann.GetSpecificAnnotation() is IDisplayDimension d))return "other";
                        var pos=(double[])ann.GetPosition();
                        return N(d.GetDimension2(0).SystemValue*1000)+"@"+N(pos[0]*1000)+","+N(pos[1]*1000);
                    }
                    facts[phase+"ReviewIssues"]=String.Join(";",report.Findings.Take(20).Select((text,i)=>
                        Reason(text)+":"+String.Join("/",report.Targets[i].Select(Target))));
                }catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException ||
                    ex is InvalidCastException || ex is NullReferenceException || ex is IndexOutOfRangeException){
                    facts[phase+"ReviewIssues"]="unavailable";
                }
            }
            Check(report.Count==(notch?17:11) && report.Findings.Count==0,phase+"Review");
            string N(double n)=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
            string Axis(int axis)=>String.Join(",",PlateCoordinates.Axis(views.Main,axis).Select(d=>N(d.GetDimension2(0).SystemValue*1000)));
            if(!notch){
                var angular=main.Single(d=>d.Type2==(int)swDimensionType_e.swAngularDimension);
                var width=main.Single(d=>d.Type2==(int)swDimensionType_e.swLinearDimension && Near(d.GetDimension2(0).SystemValue*1000,8));
                facts[phase+"Marks"]="R"+N(refs.Values.Single()*1000)+"/"+N(width.GetDimension2(0).SystemValue*1000)+
                    "/"+N(angular.GetDimension2(0).SystemValue*180/Math.PI)+"/"+N(slot.StartDegrees)+"/"+slot.Type;
            }
            var record=LayerRecord.Create(plate,"Plate",design.Stamp,report.Count,views.Iso.GetDisplayMode2());
            if(delivered)Probe.AuditSlotRecord(doc,record);
            facts[phase+"Views"]=N(views.All.Count);
            facts[phase+"X"]=Axis(0);facts[phase+"Y"]=Axis(1);
            facts[phase+"References"]="verified";
            facts[id+"SheetMm"]=N(profile.widthMm)+"x"+N(profile.heightMm);
            return views.Positions().Concat(new[]{record,facts[id+"SheetMm"]})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing "))).ToArray();
        }
    }
    public sealed partial class Probe {
        internal static void AuditSlotRecord(IModelDoc2 doc,string record)=>
            VerifyDesignDigest(doc,SectionDesign.Layers,record,false,"G73");
    }
}
