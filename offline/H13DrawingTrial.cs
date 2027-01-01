using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static IEdge PlateBorder(IEdge[] edges,int axis,double mm)=>edges.Single(e=>{
            if(!((ICurve)e.GetCurve()).IsLine())return false;
            var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
            var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
            return BoreGeometry.Mm(a[axis])==mm && BoreGeometry.Mm(b[axis])==mm;
        });

        // Create ONLY the starting SLDDRW. The installed command owns every
        // subsequent edit and export. No changes to the source after SaveAs.
        void PreparePlateInput(ref IModelDoc2 input,IModelDoc2 part,string path,string template,string format,string id,bool conflict=false,double bm02Stock=15){
            bool channel=InstalledChannelSite(id),finish=FinishMode("eng"+id+"part"),r3=id=="r3front" || id=="r3rear",notch=id=="notch",arcSlot=id=="arcslot",bm02=id=="bm02",seedWidth=id!="h13";
            double width=channel || finish?66:r3?90:notch?150:arcSlot?160:bm02?250:120,height=channel || finish?40:r3?70:notch?160:arcSlot?120:bm02?150:90;
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new ProfileStore(Probe.ProfilePath());
            var set=store.Load(seed);
            var profile=set.profiles.Single(p=>p.name==set.Default);
            Check(!File.Exists(path) && part.GetPathName()==Path.ChangeExtension(path,"SLDPRT") &&
                String.Equals(template,DrawingProfile.Resolve(profile.drawing,false),StringComparison.OrdinalIgnoreCase) &&
                String.Equals(format,DrawingProfile.Resolve(profile.format,true),StringComparison.OrdinalIgnoreCase),
                id+"InputProfile");
            var names=(string[])part.GetModelViewNames();
            var doc=input=(IModelDoc2)app.NewDocument(template,0,0,0);
            Check(doc is IDrawingDoc && app.GetDocumentCount()==2 && ReferenceEquals(doc,app.IActiveDoc2),id+"InputNew");
            var drawing=(IDrawingDoc)doc;
            var sheet=(ISheet)drawing.GetCurrentSheet();
            Check(drawing.GetSheetCount()==1 && !Views(drawing).Any(),id+"InputEmpty");
            sheet.SetTemplateName(format);
            Check(sheet.ReloadTemplate(false)==0 && Probe.MatchZones(drawing,profile)!=null,id+"InputFormat");
            DimensionStyle.Apply(doc,profile);
            IView Add(int index,double x,double y,double scale){
                var v=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],x,y,0);
                Check(v!=null && v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part),
                      id+"InputView"+index);
                v.ScaleDecimal=scale;
                return v;
            }
            IView main;
            SheetPlan plan=null;
            if(arcSlot || notch || r3 || finish || channel){
                Check(store.UsingSeed && !conflict,id+"InputProfile");
                if(channel)plan=InstalledChannelPlan(part,id,profile);
                else{
                    var layoutArc=RaisedSite(id)?RaisedSheet(part,profile):finish?FinishSheet(part,profile):LayeredSheet.Choose(width,height,notch || r3?16:15,id=="r3rear",profile.widthMm,profile.heightMm,profile.Zones(),
                        profile.autoScale,profile.scaleNumerator/profile.scaleDenominator);
                    plan=SheetPlan.FromLayered(layoutArc);
                }
                main=Add(1,plan.X*.001,plan.Y*.001,plan.Scale);
                var inputSide=Add(4,plan.SideX*.001,plan.Y*.001,plan.Scale);
                PlateViews.ShowSideEdges(inputSide);
                var inputIso=Add(7,plan.IsoX*.001,plan.IsoY*.001,plan.IsoScale);
                PlateViews.SetIsoLines(inputIso,profile.isoHiddenLines);
                if(notch || r3 || finish || channel){
                    doc.ForceRebuild3(false);
                    Probe.SyncNewSheet(doc,sheet,main,inputSide,inputIso,plan);
                }
            }else if(seedWidth){
                // Seed the existing drawing with the production plate layout and a
                // single overall width. The installed command must retain the three views.
                var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                var bores=BoreReader.ReadProfiles(body).Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
                // TC-ERR-02 must reach the installed menu with the contradictory
                // schedule intact. Only the geometry is used to seed its drawing.
                if(conflict)Check(bm02 && facts["bm02ConflictInput"]=="35/30/20/M12" &&
                    bores.Length==1 && bores[0].X==35 && bores[0].Y==30 &&
                    bores[0].Size.Type==BoreGeometry.Kind.Through && bores[0].Size.Pilot==20,
                    "bm02ConflictGeometry");
                else ModelHoleSchedule.Bind(part,"Plate",bores,null,out _);
                // Straight BM-02 holes keep the same factory layout as PartDraft,
                // even when their metadata specifies two through taps.
                if(bm02)Check(store.UsingSeed && bores.Length==(conflict?1:2) && !SheetPlan.NeedsCutPlan(bores),id+"InputBores");
                plan=SheetPlan.Plate(set,bm02,width,height,bm02?bm02Stock:20,bm02?null:bores,out var selected,out _,out _);
                Check(selected.name==profile.name && !plan.WidthOnAxis,id+"InputPlan");
                main=Add(1,plan.X*.001,plan.Y*.001,plan.Scale);
                PlateViews.ShowSideEdges(Add(4,plan.SideX*.001,plan.Y*.001,plan.Scale));
                PlateViews.SetIsoLines(Add(7,plan.IsoX*.001,plan.IsoY*.001,plan.IsoScale),profile.isoHiddenLines);
            }else{
                // R2 paper positions, expressed in metres on an A3 landscape sheet.
                main=Add(1,.170,.175,1);
                PlateViews.ShowSideEdges(Add(4,.351,.175,1));
                PlateViews.SetIsoLines(Add(7,.351,.098,.4),profile.isoHiddenLines);
                PlateViews.ShowRearEdges(main);
            }
            doc.ForceRebuild3(false);
            TitleFields.Bind(doc,part,"Plate",profile,true);
            var edges=Visible(main);
            var datum=notch || finish || channel?null:new[]{PlateBorder(edges,0,0),PlateBorder(edges,1,0)};
            var far=notch || finish || channel?null:new[]{PlateBorder(edges,0,width),PlateBorder(edges,1,height)};
            var rims=arcSlot || notch || r3 || finish || channel?null:BoreReader.Openings(Holes(edges),BoreReader.Read(main));
            double seedX=.170,seedY=.110;
            if(seedWidth){
                var bounds=new ViewEnvelope(main);
                bool SelectWidth(){
                    if(channel)return main.SelectEntity(edges.Single(e=>ChannelRail(e,0,1,20,2,16)),false);
                    if(RaisedSite(id))return RaisedEnds(main,part);
                    if(finish)return FinishEnds(main,part);
                    if(!notch)return main.SelectEntity(far[1],false);
                    var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                    var border=new LayeredRims(main,LayeredReader.Bounds(body,-1),16);
                    return main.SelectEntity(border.Datum(0),false) && main.SelectEntity(border.Datum(0,width),true);
                }
                Check(SelectWidth() &&
                    doc.AddHorizontalDimension2((bounds.Left+bounds.Right)*.0005,(channel?bounds.Top+17:RaisedSite(id)?bounds.Bottom-15:finish?bounds.Bottom-10:bounds.Top+23)*.001,0)!=null,
                    id+"InputWidth");
                doc.ClearSelection2(true);
                seedX=plan.X*.001;
                seedY=Math.Max(((double[])main.GetOutline())[1]-.028,(plan.Y-height*.5*plan.Scale-33)*.001);
            }
            if(r3 || finish || channel){
                // Seed a real pre-existing overall dimension only. Both the
                // section and (for the reverse cut) the rear view must be
                // generated by the installed command.
                Check(PlateCoordinates.All(main).Count==1,id+"InputSingleWidth");
            }else if(notch){
                var stock=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                var plate=ReadNotchFixture(stock);
                var border=new LayeredRims(main,LayeredReader.Bounds(stock,-1),16);
                var targets=LayeredLocations.Read(plate).Where(t=>t.Axis==0).SelectMany(t=>border.Arc(t.Edge)).ToArray();
                Check(PlateCoordinates.Fill(app,doc,main,0,border.Datum(0),targets,seedX,seedY,
                    profile.widthMm-10,profile.clearanceMm,strictEdges:true)=="created",id+"InputX");
            }else if(arcSlot){
                var solid=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                var arc=ReadArcFixture(solid).ArcSlots.Single();
                var arcRims=new LayeredRims(main,LayeredReader.Bounds(solid,-1),15);
                Check(PlateCoordinates.Fill(app,doc,main,0,arcRims.Datum(0),arcRims.ArcSlot(app,arc).Inner,
                    seedX,seedY,profile.widthMm-10,profile.clearanceMm,strictEdges:true)=="created",id+"InputX");
            }else Check(rims.Length==(bm02 && !conflict?2:seedWidth?1:12) && PlateCoordinates.Fill(app,doc,main,0,datum[0],rims,seedX,seedY,profile.widthMm-10,
                    profile.clearanceMm,datumEdges:datum,farEdges:far)=="created",id+"InputX");
            doc.ClearSelection2(true);
            int err=0,warn=0;
            Check(ReferenceEquals(doc,app.IActiveDoc2) && !File.Exists(path) &&
                doc.Extension.SaveAs(path,0,1,null,ref err,ref warn) && err==0 && warn==0 &&
                doc.GetPathName()==path && !doc.GetSaveFlag(),id+"InputSave");
            facts[id+"InputSha256"]=LayeredHash(path);
            var savedAnchors=conflict?Bm02ConflictAnchors(doc,part,out _):null;
            app.CloseDoc(doc.GetTitle());
            input=null;
            Check(app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,part) &&
                app.GetOpenDocumentByName(path)==null,id+"InputClosed");
            input=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(input is IDrawingDoc && ReferenceEquals(app.IActiveDoc2,input) && app.GetDocumentCount()==2 &&
                input.GetPathName()==path && err==0 && warn==0 && !input.GetSaveFlag() &&
                LayeredHash(path)==facts[id+"InputSha256"],id+"InputOpen");
            var layout=new PlateViews((IDrawingDoc)input);
            facts[id+"Initial"]=String.Join("/",layout.All.Select(v=>PlateCoordinates.All(v).Count()));
            Check(facts[id+"Initial"]==(r3 || finish || channel?"1/0/0":notch || bm02 && !conflict?"4/0/0":seedWidth?"3/0/0":"6/0/0") && layout.All.All(v=>ReferenceEquals(v.ReferencedDocument,part)
                && v.ReferencedConfiguration=="Plate"),id+"InputExisting");
            if(conflict)Check(savedAnchors.SequenceEqual(Bm02ConflictAnchors(input,part,out _)),"bm02ConflictReopen");
        }

        string[] PlateAnchors(IModelDoc2 doc,string id,out string measuredX,bool conflict=false){
            bool channel=InstalledChannelSite(id),finish=FinishMode("eng"+id+"part"),r3=id=="r3front" || id=="r3rear",notch=id=="notch",arcSlot=id=="arcslot",bm02=id=="bm02",seedWidth=id!="h13";
            var layout=new PlateViews((IDrawingDoc)doc,allowBack:r3,allowTop:channel,allowSections:seedWidth && (!bm02 || (facts.TryGetValue("bm02Bound",out var bound) && bound=="tap-depth-2")));
            // R3 has no seeded ordinates. InspectR3 verifies both newly added axes.
            var x=r3 || finish || channel?new System.Collections.Generic.List<IDisplayDimension>():PlateCoordinates.Axis(layout.Main,0);
            var expectedX=r3 || finish || channel?Array.Empty<double>():notch?new[]{0d,48,67}:conflict?new[]{0d,35}:bm02?new[]{0d,35,90}:seedWidth?new[]{0d,arcSlot || id=="h07"?75d:105d}:new[]{0d,15,45,75,105,120};
            var values=x.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)).ToArray();
            Check(values.SequenceEqual(expectedX) && x.All(d=>!d.GetOverride() &&
                !((IAnnotation)d.GetAnnotation()).IsDangling()),id+"ExistingX");
            measuredX=String.Join(",",values.Select(n=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture)));
            var suffix="@"+Path.GetFileName(doc.GetPathName());
            // Only the initial views are immutable. Additional sections are
            // checked separately by InspectH07, including after reopening.
            if(seedWidth){
                var edgeWidth=PlateCoordinates.All(layout.Main).Single(d=>!d.IsHoleCallout() &&
                    BoreGeometry.Mm(d.GetDimension2(0).SystemValue)==(channel || finish?66:r3?90:notch?150:arcSlot?160:bm02?250:120));
                Check(!edgeWidth.GetOverride() && !((IAnnotation)edgeWidth.GetAnnotation()).IsDangling(),id+"ExistingWidth");
                if(r3 || finish || channel)measuredX=channel || finish?"66":"90";
                x.Add(edgeWidth);
            }
            var initial=layout.Positions().Where(pos=>new[]{layout.Main,layout.Side,layout.Iso}
                .Any(v=>v!=null && pos.StartsWith(v.Name+"|",StringComparison.Ordinal))).ToArray();
            Check(initial.Length==3,id+"InitialViews");
            return initial.Concat(x.Select(d=>{
                var name=d.GetNameForSelection();
                if(name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-suffix.Length);
                var p=(double[])((IAnnotation)d.GetAnnotation()).GetPosition();
                var t=DisplayReader.Read(d).Text.Single();
                return name+"|"+t.Text+"|"+String.Join(",",new[]{p[0],p[1],t.RawPosition[0],t.RawPosition[1]}
                    .Select(n=>Math.Round(n,6)));
            })).ToArray();
        }
    }
}
