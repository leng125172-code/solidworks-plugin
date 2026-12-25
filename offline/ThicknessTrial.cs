using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Exercise only the extrusion created by this trial in its private fixture directory.
        void CheckThicknessChange(ref IModelDoc2 doc,IModelDoc2 model,IFeature boss,string folder){
            int err=0,warn=0;
            var source=Path.Combine(folder,"demo.SLDDRW");
            var delivered=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            var original=File.ReadAllBytes(source);
            var copy=File.ReadAllBytes(delivered);
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(err==0 && model.GetPathName()==Path.Combine(folder,"demo.SLDPRT") &&
                app.IActiveDoc2.GetPathName()==model.GetPathName() && app.GetDocumentCount()==1,"ownedThicknessFixture");
            var depth=(IDimension)model.Parameter("D1@"+boss.Name);
            Check(depth!=null && Math.Abs(depth.SystemValue-.008)<1e-8,"initialExtrusion");
            depth.SystemValue=.012;
            model.ForceRebuild3(false);
            Check(Math.Abs(depth.SystemValue-.012)<1e-8 && model.Save3(1,ref err,ref warn) && err==0 && warn==0,"saveThickness");
            doc=app.OpenDoc6(delivered,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && doc.GetPathName()==delivered,"openThickness");
            CheckReleased("liveThicknessProxies",ReadChangedSheet(doc,folder));
            app.CloseDoc(doc.GetTitle());doc=null;
            Check(original.SequenceEqual(File.ReadAllBytes(source)) && copy.SequenceEqual(File.ReadAllBytes(delivered)),"unchangedDrawings");
            facts["thicknessReread"]="17 clean";
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference[] ReadChangedSheet(IModelDoc2 doc,string folder){
            doc.ForceRebuild3(false);
            var layout=new PlateViews((IDrawingDoc)doc);
            var dim=PlateCoordinates.All(layout.Side).Single();
            Check(layout.Main.ScaleDecimal==2 && layout.Side.ScaleDecimal==2 && Math.Abs(layout.Iso.ScaleDecimal-.8)<1e-8,"printScales");
            facts["printScales"]="2,2,0.8";
            var value=dim.GetDimension2(0).SystemValue;
            Check(Math.Abs(value-.012)<1e-8 && !layout.Thickness(doc,false),"updatedThickness");
            facts["updatedThicknessMm"]=Math.Round(value*1000,3).ToString();
            PlateViews.CheckRearEdges(layout.Main);
            BoreNotes.Verify(layout.Main);
            foreach(int k in new[]{0,1}){
                var values=PlateCoordinates.Axis(layout.Main,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3));
                Check(String.Join(",",values)==facts["axis"+k],"retainedAxis"+k);
            }
            var report=SheetReview.Read((IDrawingDoc)doc);
            Check(report.Count==17 && report.Findings.Count==0 && PlateCoordinates.All(layout.Iso).Count==0 &&
                layout.Iso.GetDisplayMode2()==1 && PlateCoordinates.All(layout.Main).Count(d=>d.IsHoleCallout())==6,"changedSheet");
            Save(doc,Path.Combine(folder,"thicker.pdf"));
            return ViewProxies(layout,dim);
        }
    }
}
