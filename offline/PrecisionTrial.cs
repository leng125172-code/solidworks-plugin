using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void PrecisionTrial(IModelDoc2 doc){
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing);
            var dims=PlateCoordinates.All(views.Main).Concat(PlateCoordinates.All(views.Side)).ToList();
            string Text(IDisplayDimension d)=>DisplayReader.Read(d).Text.Single().Text.Trim();
            var targets=new[]{8.125,30.125,30.375}.Select(mm=>dims.Single(d=>!d.IsHoleCallout() &&
                Math.Abs(d.GetDimension2(0).SystemValue*1000-mm)<1e-7)).ToArray();
            facts["fractionalText"]=string.Join("/",targets.Select(Text));
            Check(facts["fractionalText"]=="8.125/30.125/30.375","fractionalText");
            const int keep=(int)swDimensionPrecisionSettings_e.swDoNotChangePrecisionSetting;
            foreach(var d in targets)d.SetPrecision3(2,keep,keep,keep);
            doc.ForceRebuild3(false);
            facts["reducedText"]=string.Join("/",targets.Select(Text));
            var review=SheetReview.Read(drawing);
            facts["roundedCount"]=review.Findings.Count(x=>x.StartsWith("P03 ")).ToString();
            Check(facts["roundedCount"]=="3","precisionGuard");
        }
    }
}
