using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Create ONLY the starting SLDDRW. The installed command owns every
        // subsequent edit and export. No changes to the source after SaveAs.
        void PreparePlateInput(ref IModelDoc2 input,IModelDoc2 part,string path,string template,string format,bool single){
            string id=single?"h07":"h13";
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var set=new ProfileStore(Probe.ProfilePath()).Load(seed);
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
            if(single){
                // Seed the existing drawing with the production plate layout and a
                // single overall width. The installed command must retain the three views.
                var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                var bores=BoreReader.ReadProfiles(body).Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
                ModelHoleSchedule.Bind(part,"Plate",bores,null,out _);
                plan=SheetPlan.Plate(set,false,120,90,20,bores,out _,out _,out _);
                Check(!plan.WidthOnAxis,"h07InputPlan");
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
            IEdge Border(int axis,double mm)=>edges.Single(e=>{
                if(!((ICurve)e.GetCurve()).IsLine())return false;
                var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                return BoreGeometry.Mm(a[axis])==mm && BoreGeometry.Mm(b[axis])==mm;
            });
            var datum=new[]{Border(0,0),Border(1,0)};
            var far=new[]{Border(0,120),Border(1,90)};
            var rims=BoreReader.Openings(Holes(edges),BoreReader.Read(main));
            double seedX=.170,seedY=.110;
            if(single){
                var bounds=new ViewEnvelope(main);
                Check(main.SelectEntity(far[1],false) &&
                    doc.AddHorizontalDimension2((bounds.Left+bounds.Right)*.0005,(bounds.Top+23)*.001,0)!=null,
                    "h07InputWidth");
                doc.ClearSelection2(true);
                seedX=plan.X*.001;
                seedY=Math.Max(((double[])main.GetOutline())[1]-.028,(plan.Y-45*plan.Scale-33)*.001);
            }
            Check(rims.Length==(single?1:12) && PlateCoordinates.Fill(app,doc,main,0,datum[0],rims,seedX,seedY,profile.widthMm-10,
                    profile.clearanceMm,datumEdges:datum,farEdges:far)=="created",id+"InputX");
            doc.ClearSelection2(true);
            int err=0,warn=0;
            Check(ReferenceEquals(doc,app.IActiveDoc2) && !File.Exists(path) &&
                doc.Extension.SaveAs(path,0,1,null,ref err,ref warn) && err==0 && warn==0 &&
                doc.GetPathName()==path && !doc.GetSaveFlag(),id+"InputSave");
            facts[id+"InputSha256"]=LayeredHash(path);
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
            Check(facts[id+"Initial"]==(single?"3/0/0":"6/0/0") && layout.All.All(v=>ReferenceEquals(v.ReferencedDocument,part)
                && v.ReferencedConfiguration=="Plate"),id+"InputExisting");
        }

        string[] PlateAnchors(IModelDoc2 doc,bool single){
            string id=single?"h07":"h13";
            var layout=new PlateViews((IDrawingDoc)doc,allowSections:single);
            var x=PlateCoordinates.Axis(layout.Main,0);
            Check(x.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue))
                .SequenceEqual(single?new[]{0d,75}:new[]{0d,15,45,75,105,120}) && x.All(d=>!d.GetOverride()),id+"ExistingX");
            var suffix="@"+Path.GetFileName(doc.GetPathName());
            // Only the initial views are immutable. Additional sections are
            // checked separately by InspectH07, including after reopening.
            if(single){
                var edgeWidth=PlateCoordinates.All(layout.Main).Single(d=>!d.IsHoleCallout() &&
                    BoreGeometry.Mm(d.GetDimension2(0).SystemValue)==120);
                Check(!edgeWidth.GetOverride() && !((IAnnotation)edgeWidth.GetAnnotation()).IsDangling(),"h07ExistingWidth");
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
