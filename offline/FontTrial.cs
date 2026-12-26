using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // One disposable unsaved document. Never change system-wide PDF settings.
        void FontTrial(IModelDoc2 doc,IView view,string folder,double x,double y){
            facts["fixtureId"]=Path.GetFileName(folder);
            view.ScaleDecimal=1;
            doc.ForceRebuild3(false);
            var edges=Visible(view);
            doc.ClearSelection2(true);
            Check(view.SelectEntity(Side(edges,1,true),false) &&
                doc.AddHorizontalDimension2(x,y+.052,0)!=null,"fontWidth");
            doc.ClearSelection2(true);
            Check(view.SelectEntity(Holes(edges).Single(),false) &&
                ((IDrawingDoc)doc).AddHoleCallout2(x+.082,y+.032,0)!=null,"fontHole");
            doc.ClearSelection2(true);
            void Export(string tag,string face){
                var p=new DrawingProfile{font=face,decimals=3,textHeightMm=4};
                DimensionStyle.Apply(doc,p);
                doc.ForceRebuild3(false);
                Check(PlateCoordinates.All(view).Count==2 && app.GetDocumentCount()==2 &&
                    ReferenceEquals(doc,app.IActiveDoc2) && doc.GetPathName()=="","fontOwned");
                var report=SheetReview.Read((IDrawingDoc)doc);
                bool blocked=report.Findings.Any(s=>s.StartsWith("P04 "));
                facts[tag+"Guard"]=blocked?"blocked":"allowed";
                Check(blocked==(tag=="localized" || tag=="english"),"fontReview");
                // Diagnostic only. Bypass delivery to measure the native export defect.
                var path=Path.Combine(folder,tag+".pdf");
                int err=0,warn=0;
                Check(!File.Exists(path),"fontFresh");
                var ok=doc.Extension.SaveAs(path,0,1,null,ref err,ref warn);
                long bytes=File.Exists(path)?new FileInfo(path).Length:0;
                facts[tag]=string.Join("/",ok,err,warn,bytes);
                Check(doc.GetPathName()=="" && (ok?err==0 && warn==0 && bytes>0:err==1 && warn==0),"fontExport");
            }
            Export("control","宋体");
            Export("localized","微软雅黑");
            Export("english","Microsoft YaHei");
            Export("restore","宋体");
            // A local override can differ from the drawing defaults.
            var hole=(IAnnotation)PlateCoordinates.All(view).Single(d=>d.IsHoleCallout()).GetAnnotation();
            Check(!DimensionStyle.UnsafePdfDocument(doc) && hole.GetTextFormatCount()>0,"fontAnnotation");
            var style=(ITextFormat)hole.GetTextFormat(0);
            style.TypeFaceName="微软雅黑";
            Check(hole.SetTextFormat(0,false,style),"overrideFont");
            doc.ForceRebuild3(false);
            var review=SheetReview.Read((IDrawingDoc)doc);
            int issue=review.Findings.FindIndex(s=>s.StartsWith("P04 "));
            Check(!DimensionStyle.UnsafePdfDocument(doc) && issue>=0 && review.Targets[issue].Length==1 &&
                ReferenceEquals(review.Targets[issue][0],hole),"localFontFinding");
            facts["overrideGuard"]="located";
            Check(hole.SetTextFormat(0,true,null),"restoreFont");
            doc.ForceRebuild3(false);
            Check(!SheetReview.Read((IDrawingDoc)doc).Findings.Any(s=>s.StartsWith("P04 ")),"restoredAnnotation");
            facts["overrideRestore"]="clear";
            Check(facts["control"].StartsWith("True/") && facts["restore"].StartsWith("True/"),"fontControls");
        }
    }
}
