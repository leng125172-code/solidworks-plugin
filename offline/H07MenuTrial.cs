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
        }
    }
    public sealed partial class DrawingTrial {
        // Read the product's actual drawing twice, before delivery and after reopening.
        string[] InspectH07(IModelDoc2 doc,IModelDoc2 part,bool delivered){
            var drawing=(IDrawingDoc)doc;
            var phase=delivered?"h07Saved":"h07Work";
            var actual=Views(drawing).ToArray();
            int sections=actual.Count(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            facts[phase+"Views"]=actual.Length.ToString();
            facts[phase+"Sections"]=sections.ToString();
            Check(actual.Length==3 && sections==0,phase+"ViewCount");
            var views=new PlateViews(drawing);
            Check(views.All.Count==3 && views.Side!=null && views.Iso!=null &&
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
            // Bind both shoulder depths to the same front face using a fresh
            // solid read. A list of five sorted values loses the role of each 10.
            var row=ModelHoleSchedule.CheckThreeViews(views,bores,stamp).Single();
            facts[phase+"Face"]=row.Face.ToString().ToLowerInvariant();
            Check(row.Id=="H07" && row.X==75 && row.Y==45 && row.Face==BoreGeometry.Side.Front &&
                bores[0].Size.Basis=="D07" && bores[0].Size.Purpose==HoleDesign.Use.Plain &&
                row.Through && row.Remaining==0 && row.Segments.Select(wall=>(wall.Start,wall.End,wall.A,wall.B))
                    .SequenceEqual(new[]{(0d,4d,15d,15d),(4d,10d,10d,10d),(10d,20d,6d,6d)}),phase+"FrontProfile");
            var main=PlateCoordinates.All(views.Main);
            var side=PlateCoordinates.All(views.Side);
            Check(side.Count==1 && !views.Thickness(doc,false) && PlateCoordinates.All(views.Iso).Count==0,"h07Thickness");
            Check(main.Count==7 && main.Count(d=>d.IsHoleCallout())==1,"h07Main");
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
                    var anchor=(IAnnotation)d.GetAnnotation();
                    var refs=anchor.GetAttachedEntities3() as object[];
                    Check(!anchor.IsDangling() && refs!=null && refs.Any(e=>e is IEdge) &&
                        refs.All(e=>e is IEdge || e is ISketchSegment),key+"RefType");
                    return string.Join("+",refs.Select(e=>e is IEdge?"E":"S"));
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
            facts["stage"]=phase+"References";
            Probe.AuditH07(app,doc,views,widthEdge);
            facts[phase+"References"]="verified";
            var callout=main.Single(d=>d.IsHoleCallout());
            var ann=(IAnnotation)callout.GetAnnotation();
            var edge=(IEdge)((object[])ann.GetAttachedEntities3()).Single();
            var circle=(double[])((ICurve)edge.GetCurve()).CircleParams;
            var rim=FormattableString.Invariant($"{circle[0]*1000:0.###},{circle[1]*1000:0.###},{circle[6]*2000:0.###}");
            facts["h07Rim"]=rim;
            Check(!ann.IsDangling() && !callout.GetOverride() && !callout.ShowParenthesis &&
                rim=="75,45,15" && BoreNotes.IsOpening(edge,bores[0],20),"h07FrontRim");
            // Verify the driven cut, its definition, and the displayed three
            // rows independently. Flattening alone accepts misplaced line breaks.
            BoreNotes.Verify(views.Main,true,scheduled:bores);
            var shot=DisplayReader.Read(callout);
            Check(shot.Issues.Count==0 && shot.Text.All(t=>Math.Abs(t.RawAngle)<1e-6),phase+"Display");
            var lines=shot.Text.GroupBy(t=>Math.Round(t.RawPosition[1]*1000,2))
                .OrderByDescending(g=>g.Key).Select(g=>String.Concat(g.OrderBy(t=>t.RawPosition[0])
                    .Select(t=>t.Text)).Replace(" ","").Replace("\r\n","\n").Replace('\r','\n')
                    .Replace("<MOD-DIAM>","D").Replace("<HOLE-DEPTH>",":Z").Replace("贯穿",":THRU"))
                .SelectMany(line=>line.Split('\n')).ToArray();
            Check(lines.Length==3 && lines[2].StartsWith("<HOLE-SPOT>",StringComparison.Ordinal),phase+"Rows");
            lines[2]=lines[2].Substring("<HOLE-SPOT>".Length);
            facts[phase+"Marks"]=String.Join(",",lines);
            Check(facts[phase+"Marks"]=="D6:THRU,D10:Z10,D15:Z4",phase+"MarkRoles");
            return views.Positions().Concat(new[]{stamp,rim,sheet})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing ")))
                .ToArray();
        }
    }
}
