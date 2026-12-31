using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    // Controller-only access to the production read-only geometry checks.
    public sealed partial class Probe {
        internal static void AuditH07(ISldWorks sw,IModelDoc2 doc,PlateViews views,IEdge widthEdge){
            var pattern=new Pattern(views.Main);
            Require(pattern.Scheduled?.Length==1 && sw.IsSame(pattern.Far[1],widthEdge)==1,
                "H07 上侧总宽边引用不符。");
            for(int k=0;k<2;k++)
                Require(PlateCoordinates.MatchesAxis(sw,views.Main,k,pattern.Datum[k],pattern.Locations(k),
                    pattern.Datum,pattern.Far),"H07 坐标与模型引用不符。");
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new Profiles.ProfileStore(ProfilePath());
            var profiles=store.Load(seed);
            var profile=profiles.profiles.Single(p=>p.name==profiles.Default);
            var zones=MatchZones((IDrawingDoc)doc,profile);
            Require(store.UsingSeed && zones!=null,"H34 出厂配置不符。");
            var draft=new Draft{Document=doc,Profile=profile,Drills=ExistingDrills(views,pattern.Scheduled)};
            CheckDrillCuts(draft,views,pattern.Scheduled,zones,false);
            DrillReferences(draft,views);
        }
    }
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
            var phase=delivered?"h07Saved":"h07Work";
            // The part command creates a separate width on the upper edge of
            // this sheet. Do not require a duplicate terminal X ordinate.
            string ReadAxis(int axis){
                var key=phase+(axis==0?"X":"Y");
                facts["stage"]=key+"Read";
                var dims=PlateCoordinates.Axis(views.Main,axis);
                facts[key]=string.Join(",",dims.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)));
                // SW 2021 may return an empty type list on an ordinate. Inspect
                // the actual entities that MatchesAxis subsequently verifies.
                facts[key+"Refs"]=string.Join("/",dims.Select(d=>{
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    Check(refs!=null && refs.Length>0 && refs.All(e=>e is IEdge || e is ISketchSegment),
                        key+"RefType");
                    return string.Join("+",refs.Select(e=>e is IEdge?(int)swSelectType_e.swSelEDGES:
                        (int)swSelectType_e.swSelSKETCHSEGS));
                }));
                facts[key+"Overrides"]=dims.Count(d=>d.GetOverride()).ToString();
                return facts[key];
            }
            var x=ReadAxis(0);
            var y=ReadAxis(1);
            var widths=main.Where(d=>!d.IsHoleCallout() && (d.Type2==(int)swDimensionType_e.swLinearDimension ||
                d.Type2==(int)swDimensionType_e.swHorLinearDimension)).ToArray();
            facts[phase+"Widths"]=string.Join(",",widths.Select(d=>BoreGeometry.Mm(d.GetDimension2(0).SystemValue)));
            Check(x=="0,75" && y=="0,45,90" && facts[phase+"XOverrides"]=="0" && facts[phase+"YOverrides"]=="0",phase+"Axes");
            Check(widths.Length==1 && facts[phase+"Widths"]=="120" && !widths[0].GetOverride() &&
                !widths[0].ShowParenthesis,phase+"Width");
            var widthAnn=(IAnnotation)widths[0].GetAnnotation();
            var attached=widthAnn.GetAttachedEntities3() as object[];
            Check(!widthAnn.IsDangling() && attached?.Length==1 && attached[0] is IEdge,phase+"WidthRef");
            var widthEdge=(IEdge)attached[0];
            var marks=cut.Select(d=>{
                var metres=d.GetDimension2(0).SystemValue;
                var mm=BoreGeometry.Mm(metres);
                var parts=DisplayReader.Read(d).Text.Select(t=>t.Text).ToArray();
                if(StepWitness.DiameterText(parts,metres,mm==6))return "D"+mm;
                if(parts.Length==1 && NominalText.Matches(parts[0],metres))return "Z"+mm;
                return "invalid";
            }).OrderBy(v=>v,StringComparer.Ordinal);
            facts[phase+"Marks"]=string.Join(",",marks);
            Check(facts[phase+"Marks"]=="D10,D15,D6,Z10,Z4",phase+"MarkRoles");
            facts["stage"]=phase+"References";
            Probe.AuditH07(app,doc,views,widthEdge);
            facts[phase+"References"]="verified";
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
