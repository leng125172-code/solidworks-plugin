using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        // Read-only verification through the same plain-hole path used by the menu.
        internal static void AuditBm02(ISldWorks sw,IDrawingDoc drawing,PlateViews views,IEdge widthEdge){
            var pattern=new Pattern(views.Main);
            Require(pattern.Slot==null && !pattern.Stepped && pattern.HoleStamp==null &&
                pattern.Scheduled==null && pattern.Holes.Length==2 && sw.IsSame(pattern.Far[1],widthEdge)==1,
                "双孔板的孔壁、设计依据或总宽引用不符。");
            for(int axis=0;axis<2;axis++)
                Require(PlateCoordinates.MatchesAxis(sw,views.Main,axis,pattern.Datum[axis],
                    pattern.Locations(axis),pattern.Datum,pattern.Far),"双孔板坐标与实体不一致。");
            // Checks thread symbols in all views, native variables, associations,
            // quantity and visible text, including a separate leader per diameter.
            CheckPlateNotes(views,pattern,true);
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new Profiles.ProfileStore(ProfilePath());
            var profiles=store.Load(seed);
            var plan=SheetPlan.Plate(profiles,store.UsingSeed,250,150,15,null,out var profile,out _,out _);
            Require(store.UsingSeed && MatchZones(drawing,profile)!=null &&
                Math.Abs(views.Main.ScaleDecimal-plan.Scale)<1e-7 && Math.Abs(views.Side.ScaleDecimal-plan.Scale)<1e-7 &&
                Math.Abs(views.Iso.ScaleDecimal-plan.IsoScale)<1e-7,"双孔板纸幅、图框或比例不符。");
        }
    }

    public sealed partial class DrawingTrial {
        // TC-ERR-01, plain-cut control only. Never assign a thread from a pilot diameter.
        string[] InspectBm02(IModelDoc2 doc,IModelDoc2 part,bool delivered){
            string phase=delivered?"bm02Saved":"bm02Work";
            var drawing=(IDrawingDoc)doc;
            var all=Views(drawing).ToArray();
            facts[phase+"Views"]=all.Length.ToString();
            facts[phase+"Sections"]=all.Count(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToString();
            Check(all.Length==3 && facts[phase+"Sections"]=="0",phase+"ViewCount");
            var views=new PlateViews(drawing);
            Check(views.Side!=null && views.Iso!=null && views.Main.ReferencedConfiguration=="Plate" &&
                ReferenceEquals(views.Main.ReferencedDocument,part) && part.ConfigurationManager.ActiveConfiguration.Name=="Plate",
                phase+"Model");
            int hidden=(int)swDisplayMode_e.swHIDDEN_GREYED;
            var front=new ViewEnvelope(views.Main);
            var side=new ViewEnvelope(views.Side);
            var iso=new ViewEnvelope(views.Iso);
            Check(views.Side.GetDisplayMode2()==hidden && views.Iso.GetDisplayMode2()==hidden &&
                (views.Main.GetDisplayMode2()==hidden || views.Main.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN) &&
                side.Left>front.Right && Math.Abs(front.Top-side.Top)<.1 && Math.Abs(front.Bottom-side.Bottom)<.1 &&
                iso.Top<side.Bottom && iso.Right>side.Left && iso.Left<side.Right,phase+"Layout");
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            string sheet=FormattableString.Invariant($"{w*1000:0.###}x{h*1000:0.###}");
            facts["bm02SheetMm"]=sheet;
            Check(sheet=="420x297" || sheet=="210x297",phase+"Sheet");

            var body=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
            var axes=BoreReader.ReadProfiles(body).OrderBy(a=>a.X).ToArray();
            Check(LayeredReader.Bounds(body,-1).Select(BoreGeometry.Mm).SequenceEqual(new[]{0d,0d,0d}) &&
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,15d}) &&
                axes.Length==2 && axes.All(a=>a.Profile.Through && a.Profile.Type==HoleProfile.Shape.Straight &&
                    a.Profile.Thickness==15 && a.Profile.Remaining==0 && a.Profile.Walls.Length==1),phase+"Solid");
            var bores=axes.Select(a=>BoreGeometry.ForCallout(a)).ToArray();
            Check(bores[0].X==35 && bores[0].Size.Pilot==5 && bores[1].X==90 && bores[1].Size.Pilot==6.8 &&
                bores.All(b=>b.Y==30 && b.Size.Face==BoreGeometry.Side.Both && b.Size.Type==BoreGeometry.Kind.Through &&
                    b.Size.Purpose==HoleDesign.Use.Plain && String.IsNullOrEmpty(b.Size.Basis)) &&
                !ModelHoleSchedule.HasSchedule(part,"Plate"),phase+"Plain");
            ModelHoleSchedule.SealCopy(doc,null,false);
            facts[phase+"Face"]=bores[0].Size.Face.ToString().ToLowerInvariant();
            facts[phase+"Remaining"]=String.Join("/",axes.Select(a=>FormattableString.Invariant($"{a.Profile.Remaining:0.######}")));
            facts[phase+"Segments"]=String.Join("/",axes.Select(a=>a.Profile.Walls.Length));
            facts[phase+"Threads"]=views.All.Sum(v=>v.GetCThreadCount()).ToString();
            Check(facts[phase+"Threads"]=="0",phase+"CosmeticThreads");

            var main=PlateCoordinates.All(views.Main);
            var thickness=PlateCoordinates.All(views.Side).Single();
            var notes=main.Where(d=>d.IsHoleCallout()).OrderBy(d=>d.GetDimension2(0).SystemValue).ToArray();
            Check(main.Count==9 && notes.Length==2 && !views.Thickness(doc,false) && !thickness.ShowParenthesis &&
                PlateCoordinates.All(views.Iso).Count==0,phase+"Dimensions");
            string Value(IDisplayDimension d)=>FormattableString.Invariant($"{BoreGeometry.Mm(d.GetDimension2(0).SystemValue):0.######}");
            facts[phase+"Thickness"]=Value(thickness);
            var width=main.Single(d=>!d.IsHoleCallout() && (d.Type2==(int)swDimensionType_e.swLinearDimension ||
                d.Type2==(int)swDimensionType_e.swHorLinearDimension));
            facts[phase+"Widths"]=Value(width);
            var ann=(IAnnotation)width.GetAnnotation();
            var targets=ann.GetAttachedEntities3() as object[];
            Check(facts[phase+"Thickness"]=="15" && facts[phase+"Widths"]=="250" && !width.GetOverride() &&
                !width.ShowParenthesis && !ann.IsDangling() && targets?.Length==1 && targets[0] is IEdge,phase+"Stock");
            for(int axis=0;axis<2;axis++){
                string key=phase+(axis==0?"X":"Y");
                var dims=PlateCoordinates.Axis(views.Main,axis);
                facts[key]=String.Join(",",dims.Select(Value));
                facts[key+"Overrides"]=dims.Count(d=>d.GetOverride()).ToString();
                Check(facts[key]==(axis==0?"0,35,90":"0,30,150") && facts[key+"Overrides"]=="0",key+"Values");
                facts[key+"Refs"]=String.Join("/",dims.Select(d=>{
                    var anchor=(IAnnotation)d.GetAnnotation();
                    var refs=anchor.GetAttachedEntities3() as object[];
                    Check(!anchor.IsDangling() && refs!=null && refs.Any(e=>e is IEdge) &&
                        refs.All(e=>e is IEdge || e is ISketchSegment),key+"RefType");
                    return String.Join("+",refs.Select(e=>e is IEdge?"E":"S"));
                }));
            }
            facts["stage"]=phase+"References";
            Probe.AuditBm02(app,drawing,views,(IEdge)targets[0]);
            var rims=new string[notes.Length];
            var marks=new string[notes.Length];
            for(int i=0;i<notes.Length;i++){
                var note=notes[i];
                var refEdge=(IEdge)((object[])((IAnnotation)note.GetAnnotation()).GetAttachedEntities3()).Single();
                Check(BoreNotes.IsOpening(refEdge,bores[i],15),phase+"Rim"+i);
                var circle=(double[])((ICurve)refEdge.GetCurve()).CircleParams;
                rims[i]=FormattableString.Invariant($"{circle[0]*1000:0.######},{circle[1]*1000:0.######},{circle[6]*2000:0.######}");
                var shot=DisplayReader.Read(note);
                var raw=String.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","");
                var exact=i==0?@"\A<MOD-DIAM>5(?:\.0+)?(?:完全)?贯穿\z":@"\A<MOD-DIAM>6\.80*(?:完全)?贯穿\z";
                Check(shot.Issues.Count==0 && shot.Text.All(t=>Math.Abs(t.RawAngle)<1e-6) &&
                    System.Text.RegularExpressions.Regex.IsMatch(raw,exact),phase+"Callout"+i);
                facts[phase+"Printed"+i]=raw;
                marks[i]="D"+Value(note)+":THRU";
            }
            string rim=String.Join("/",rims);
            facts["bm02Rim"]=rim;
            facts[phase+"Marks"]=String.Join(",",marks);
            Check(rim=="35,30,5/90,30,6.8" && facts[phase+"Marks"]=="D5:THRU,D6.8:THRU",phase+"MarkRoles");
            facts[phase+"References"]="verified";
            return views.Positions().Concat(new[]{rim,sheet,facts[phase+"Marks"]})
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing ")))
                .ToArray();
        }
    }
}
