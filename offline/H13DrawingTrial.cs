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
        void PrepareH13Input(ref IModelDoc2 input,IModelDoc2 part,string path,string template,string format){
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var set=new ProfileStore(Probe.ProfilePath()).Load(seed);
            var profile=set.profiles.Single(p=>p.name==set.Default);
            Check(!File.Exists(path) && part.GetPathName()==Path.ChangeExtension(path,"SLDPRT") &&
                String.Equals(template,DrawingProfile.Resolve(profile.drawing,false),StringComparison.OrdinalIgnoreCase) &&
                String.Equals(format,DrawingProfile.Resolve(profile.format,true),StringComparison.OrdinalIgnoreCase),
                "h13InputProfile");
            var names=(string[])part.GetModelViewNames();
            var doc=input=(IModelDoc2)app.NewDocument(template,0,0,0);
            Check(doc is IDrawingDoc && app.GetDocumentCount()==2 && ReferenceEquals(doc,app.IActiveDoc2),"h13InputNew");
            var drawing=(IDrawingDoc)doc;
            var sheet=(ISheet)drawing.GetCurrentSheet();
            Check(drawing.GetSheetCount()==1 && !Views(drawing).Any(),"h13InputEmpty");
            sheet.SetTemplateName(format);
            Check(sheet.ReloadTemplate(false)==0 && Probe.MatchZones(drawing,profile)!=null,"h13InputFormat");
            DimensionStyle.Apply(doc,profile);
            IView Add(int index,double x,double y,double scale){
                var v=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],x,y,0);
                Check(v!=null && v.ReferencedConfiguration=="Plate" && ReferenceEquals(v.ReferencedDocument,part),
                      "h13InputView"+index);
                v.ScaleDecimal=scale;
                return v;
            }
            // R2 paper positions, expressed in metres on an A3 landscape sheet.
            var main=Add(1,.170,.175,1);
            PlateViews.ShowSideEdges(Add(4,.351,.175,1));
            PlateViews.SetIsoLines(Add(7,.351,.098,.4),profile.isoHiddenLines);
            PlateViews.ShowRearEdges(main);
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
            Check(rims.Length==12 && PlateCoordinates.Fill(app,doc,main,0,datum[0],rims,.170,.110,410,
                    profile.clearanceMm,datumEdges:datum,farEdges:far)=="created","h13InputX");
            doc.ClearSelection2(true);
            int err=0,warn=0;
            Check(ReferenceEquals(doc,app.IActiveDoc2) && !File.Exists(path) &&
                doc.Extension.SaveAs(path,0,1,null,ref err,ref warn) && err==0 && warn==0 &&
                doc.GetPathName()==path && !doc.GetSaveFlag(),"h13InputSave");
            facts["h13InputSha256"]=LayeredHash(path);
            app.CloseDoc(doc.GetTitle());
            input=null;
            Check(app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,part) &&
                app.GetOpenDocumentByName(path)==null,"h13InputClosed");
            input=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(input is IDrawingDoc && ReferenceEquals(app.IActiveDoc2,input) && app.GetDocumentCount()==2 &&
                input.GetPathName()==path && err==0 && warn==0 && !input.GetSaveFlag() &&
                LayeredHash(path)==facts["h13InputSha256"],"h13InputOpen");
            var layout=new PlateViews((IDrawingDoc)input);
            facts["h13Initial"]=String.Join("/",layout.All.Select(v=>PlateCoordinates.All(v).Count()));
            Check(facts["h13Initial"]=="6/0/0" && layout.All.All(v=>ReferenceEquals(v.ReferencedDocument,part)
                && v.ReferencedConfiguration=="Plate"),"h13InputExisting");
        }

        string[] H13Anchors(IModelDoc2 doc){
            var layout=new PlateViews((IDrawingDoc)doc);
            var x=PlateCoordinates.Axis(layout.Main,0);
            Check(x.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue))
                .SequenceEqual(new[]{0d,15,45,75,105,120}) && x.All(d=>!d.GetOverride()),"h13ExistingX");
            var suffix="@"+Path.GetFileName(doc.GetPathName());
            return layout.Positions().Concat(x.Select(d=>{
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
