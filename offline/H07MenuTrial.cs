using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Read the product's actual drawing twice, before delivery and after reopening.
        string[] InspectH07(IModelDoc2 doc,IModelDoc2 part,bool delivered){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true);
            var section=views.All.SingleOrDefault(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            Check(views.All.Count==4 && views.Side!=null && views.Iso!=null && section!=null &&
                section.GetSection() is IDrSection && ReferenceEquals(section.GetBaseView(),views.Main) &&
                views.Main.ReferencedConfiguration=="Plate" && ReferenceEquals(views.Main.ReferencedDocument,part),"h07Views");
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            string sheet=FormattableString.Invariant($"{w*1000:0.###}x{h*1000:0.###}");
            facts["h07SheetMm"]=sheet;
            Check(sheet=="420x297" || sheet=="210x297","h07Sheet");
            var bores=BoreReader.Read(views.Main);
            var stamp=ModelHoleSchedule.Bind(views.Main,bores);
            Check(bores.Length==1 && stamp!=null && bores[0].Size.Type==BoreGeometry.Kind.Stepped,"h07Rebind");
            if(delivered)ModelHoleSchedule.SealCopy(doc,stamp,false);
            var main=PlateCoordinates.All(views.Main);
            var cut=PlateCoordinates.All(section);
            var side=PlateCoordinates.All(views.Side);
            var values=cut.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)).OrderBy(n=>n).ToArray();
            facts["h07CutMm"]=String.Join(",",values);
            Check(values.SequenceEqual(new[]{4d,6,10,10,15}) && cut.All(d=>!d.GetOverride() &&
                !((IAnnotation)d.GetAnnotation()).IsDangling() &&
                ((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() is object[] refs &&
                refs.Length>=2 && refs.All(r=>r!=null)),"h07AxialMarks");
            Check(side.Count==1 && !views.Thickness(doc,false) && PlateCoordinates.All(views.Iso).Count==0,"h07Thickness");
            Check(main.Count==7 && main.Count(d=>d.IsHoleCallout())==1,"h07Main");
            for(int axis=0;axis<2;axis++){
                var dims=PlateCoordinates.Axis(views.Main,axis);
                var numbers=dims.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)).ToArray();
                Check(numbers.SequenceEqual(axis==0?new[]{0d,75,120}:new[]{0d,45,90}) &&
                    dims.All(d=>!d.GetOverride() && !((IAnnotation)d.GetAnnotation()).IsDangling()),"h07Axis"+axis);
            }
            var ann=(IAnnotation)main.Single(d=>d.IsHoleCallout()).GetAnnotation();
            var edge=(IEdge)((object[])ann.GetAttachedEntities3()).Single();
            var circle=(double[])((ICurve)edge.GetCurve()).CircleParams;
            var rim=FormattableString.Invariant($"{circle[0]*1000:0.###},{circle[1]*1000:0.###},{circle[6]*2000:0.###}");
            facts["h07Rim"]=rim;
            Check(!ann.IsDangling() && rim=="75,45,15","h07FrontRim");
            BoreNotes.Verify(views.Main,true,scheduled:bores);
            return views.Positions().Concat(new[]{stamp,rim,sheet})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing ")))
                .ToArray();
        }
    }
}
