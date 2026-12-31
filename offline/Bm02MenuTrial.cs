using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        // Read back the production menu's choice of plain or scheduled notes.
        internal static void AuditBm02(ISldWorks sw,IDrawingDoc drawing,PlateViews views,IEdge widthEdge,string stamp,bool depth,double stock){
            var pattern=new Pattern(views.Main);
            Require(pattern.Slot==null && pattern.HoleStamp==stamp &&
                (stamp==null?!pattern.Stepped && pattern.Scheduled==null:
                    pattern.Stepped && pattern.Scheduled?.Length==2) &&
                pattern.Holes.Length==2 && sw.IsSame(pattern.Far[1],widthEdge)==1,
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
            var plan=SheetPlan.Plate(profiles,store.UsingSeed,250,150,stock,null,out var profile,out _,out _);
            if(depth){
                var d=new Draft{Document=(IModelDoc2)drawing,Profile=profile,Drills=ExistingDrills(views,pattern.Scheduled)};
                CheckDrillCuts(d,views,pattern.Scheduled,MatchZones(drawing,profile),false);
                Require(DrillReferences(d,views).Count==1,"钻尖轴剖的原生尺寸不完整。");
            }
            Require(store.UsingSeed && MatchZones(drawing,profile)!=null &&
                Math.Abs(views.Main.ScaleDecimal-plan.Scale)<1e-7 && Math.Abs(views.Side.ScaleDecimal-plan.Scale)<1e-7 &&
                Math.Abs(views.Iso.ScaleDecimal-plan.IsoScale)<1e-7,"双孔板纸幅、图框或比例不符。");
        }
    }

    public sealed partial class DrawingTrial {
        // TC-ERR-01 and TC-TAP-02 through TC-TAP-05. The requested trial selects the expectation.
        string[] InspectBm02(IModelDoc2 doc,IModelDoc2 part,bool delivered,Bm02Kind kind){
            var taps=Bm02Taps(kind);
            bool left=kind==Bm02Kind.LeftHand,fine=kind==Bm02Kind.Fine;
            bool tapped=taps!=null,depth=kind==Bm02Kind.Depth,compound=kind==Bm02Kind.Compound;
            double stock=Bm02Stock(kind);
            if(kind==Bm02Kind.Suppressed)CheckBm02Suppressed(part);
            string phase=delivered?"bm02Saved":"bm02Work";
            var drawing=(IDrawingDoc)doc;
            var all=Views(drawing).ToArray();
            facts[phase+"Views"]=all.Length.ToString();
            facts[phase+"Sections"]=all.Count(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToString();
            Check(all.Length==(depth?4:3) && facts[phase+"Sections"]==(depth?"1":"0"),phase+"ViewCount");
            var views=new PlateViews(drawing,allowSections:depth);
            Check(views.Side!=null && views.Iso!=null && views.All.All(v=>v.ReferencedConfiguration=="Plate" &&
                ReferenceEquals(v.ReferencedDocument,part)) && part.ConfigurationManager.ActiveConfiguration.Name=="Plate",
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
                LayeredReader.Bounds(body,1).Select(BoreGeometry.Mm).SequenceEqual(new[]{250d,150d,stock}) &&
                axes.Length==2 && axes.All(a=>a.Profile.Thickness==stock && (compound?
                    a.Profile.Walls.Length==2 && !a.Profile.Rear && a.Profile.Walls[1].A==5:
                    a.Profile.Type==HoleProfile.Shape.Straight && a.Profile.Walls.Length==1)) &&
                axes[0].Profile.Through && axes[0].Profile.Remaining==0 &&
                (depth?!axes[1].Profile.Through && !axes[1].Profile.Rear && axes[1].Profile.Depth==20 &&
                    Math.Abs(axes[1].Profile.TipAngle-118)<.001 && Math.Abs(axes[1].Profile.Remaining-2.957074)<.0000005:
                    axes[1].Profile.Through && axes[1].Profile.Remaining==0),phase+"Solid");
            var bores=axes.Select(a=>BoreGeometry.ForCallout(a,depth || compound)).ToArray();
            if(depth)CheckBm02Depth(part,phase);
            if(kind==Bm02Kind.Thin)CheckBm02Thin(part,phase);
            if(fine)CheckBm02Fine(part,phase);
            Check(bores[0].X==35 && bores[0].Size.Pilot==(taps?[0].pilot??5) &&
                bores[1].X==90 && bores[1].Size.Pilot==(taps?[1].pilot??6.8) &&
                (compound?bores.All(b=>b.Size.Face==BoreGeometry.Side.Front) &&
                    bores[0].Size.Type==BoreGeometry.Kind.Countersink && bores[0].Size.Outer==7 && bores[0].Size.Depth==1 &&
                    bores[1].Size.Type==BoreGeometry.Kind.Counterbore && bores[1].Size.Outer==10 && bores[1].Size.Depth==5:
                bores[0].Size.Face==BoreGeometry.Side.Both && bores[0].Size.Type==BoreGeometry.Kind.Through &&
                bores[1].Size.Face==(depth?BoreGeometry.Side.Front:BoreGeometry.Side.Both) &&
                bores[1].Size.Type==(depth?BoreGeometry.Kind.Blind:BoreGeometry.Kind.Through)) &&
                bores.All(b=>b.Y==30 &&
                    b.Size.Purpose==HoleDesign.Use.Plain && String.IsNullOrEmpty(b.Size.Basis)),phase+"Geometry");
            // Bind verifies named front rims against the measured body and reads
            // the actual Wizard owning each cylinder. Plain cuts have neither.
            var stamp=ModelHoleSchedule.Bind(part,"Plate",bores,null,out var records);
            if(tapped){
                Check(stamp!=null && stamp.Split('\n').Contains(compound?"SWP_Holes=9|Plate|R1|2":left?"SWP_Holes=8|Plate|R1|2":"SWP_Holes=7|Plate|R1|2") &&
                    records?.Length==2,phase+"Schedule");
                // Audit the entire depth including the drill point before checking either drawing.
                var rows=BoreSectionAudit.Check(axes,bores,stamp,"Plate",stock).OrderBy(r=>r.X).ToArray();
                for(int i=0;i<bores.Length;i++){
                    var spec=bores[i].Size;
                    var row=rows[i];
                    Check(row.Id==(i==0?"T01":"T02") && row.X==bores[i].X && row.Y==30 &&
                        row.Face==spec.Face && row.Through==(!depth || i==0) && !records[i].Site.Profile.Rear &&
                        spec.Basis==(i==0?"D01":"D02") && spec.Purpose==HoleDesign.Use.Thread &&
                        records[i].LeftHand==(left && i==0) && spec.LeftHand==records[i].LeftHand &&
                        spec.Nominal==taps[i].nominal && spec.Pitch==taps[i].pitch && spec.Tolerance=="6H" &&
                        spec.ThreadDepth==(compound?(i==0?14:10):depth && i==1?16:stock) && spec.Stock==stock,phase+"Tap"+i);
                }
                facts["bm02TapDesign"]=String.Join("/",bores.Select(b=>{
                    string hand=left?(b.Size.LeftHand?"-LH":"-RH"):"";
                    return FormattableString.Invariant($"M{b.Size.Nominal}x{b.Size.Pitch}-{b.Size.Tolerance}{hand}:{b.Size.ThreadDepth}");
                }));
            }else Check(stamp==null && records==null,phase+"Plain");
            if(delivered || !tapped)ModelHoleSchedule.SealCopy(doc,stamp,false);
            facts[phase+"Face"]=depth || compound?String.Join("/",bores.Select(b=>b.Size.Face.ToString().ToLowerInvariant())):
                bores[0].Size.Face.ToString().ToLowerInvariant();
            facts[phase+"Remaining"]=String.Join("/",axes.Select(a=>FormattableString.Invariant($"{a.Profile.Remaining:0.######}")));
            facts[phase+"Segments"]=String.Join("/",axes.Select(a=>a.Profile.Walls.Length+(a.Profile.TipAngle>0?1:0)));
            // A cosmetic thread may occur in multiple projections. Count
            // verified model sites once. AuditBm02 checks the arcs per view.
            facts[phase+"Threads"]=tapped?records.Count(r=>r.Purpose==HoleDesign.Use.Thread).ToString():
                views.All.Sum(v=>v.GetCThreadCount()).ToString();
            Check(facts[phase+"Threads"]==(tapped?"2":"0"),phase+"Threads");

            var main=PlateCoordinates.All(views.Main);
            var thickness=PlateCoordinates.All(views.Side).Single();
            // A thread callout's display dimension need not equal its pilot
            // diameter. Associate each note with its actual rim, in X order.
            // TC-TAP-04 has one visible linked note per site. Its hidden
            // Wizard and cut dimensions are sources, never standalone labels.
            var pairs=compound?CompoundNotes.Pairs(views.Main):Array.Empty<CompoundNotes.Pair>();
            var sources=CompoundNotes.Sources(pairs);
            var standalone=main.Where(d=>d.IsHoleCallout() && !sources.Contains(d.GetNameForSelection())).ToArray();
            if(compound){
                Check(pairs.Length==2 && sources.Count==4 && standalone.Length==0 &&
                    main.Where(d=>d.IsHoleCallout()).GroupBy(d=>d.GetNameForSelection()).All(g=>g.Count()==1),
                    phase+"CompoundCount");
                foreach(var pair in pairs){
                    foreach(var source in new[]{pair.Mouth,pair.Pilot}){
                        var sourceAnchor=(IAnnotation)source.GetAnnotation();
                        Check(source.IsHoleCallout() && !source.GetOverride() && !sourceAnchor.IsDangling() &&
                            sourceAnchor.Visible==(int)swAnnotationVisibilityState_e.swAnnotationHidden,phase+"HiddenSource");
                    }
                }
            }
            var notes=(compound?pairs.Select(p=>p.Mouth):standalone).Select((d,index)=>{
                var anchor=compound?(IAnnotation)pairs[index].Note.GetAnnotation():(IAnnotation)d.GetAnnotation();
                if(compound)Check(anchor.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible &&
                    anchor.GetLeaderCount()==1,phase+"CompoundLeader");
                var refs=anchor.GetAttachedEntities3() as object[];
                Check(!anchor.IsDangling() && !d.GetOverride() && refs?.Length==1 && refs[0] is IEdge,phase+"Anchor");
                var edge=(IEdge)refs[0];
                var curve=(ICurve)edge.GetCurve();
                Check(curve.IsCircle(),phase+"Circle");
                return (note:d,index:index,edge:edge,circle:(double[])curve.CircleParams);
            }).OrderBy(a=>a.circle[0]).ToArray();
            Check(main.Count(d=>!d.IsHoleCallout())==7 && notes.Length==2 && !views.Thickness(doc,false) && !thickness.ShowParenthesis &&
                PlateCoordinates.All(views.Iso).Count==0,phase+"Dimensions");
            string Value(IDisplayDimension d)=>FormattableString.Invariant($"{BoreGeometry.Mm(d.GetDimension2(0).SystemValue):0.######}");
            facts[phase+"Thickness"]=Value(thickness);
            var width=main.Single(d=>!d.IsHoleCallout() && (d.Type2==(int)swDimensionType_e.swLinearDimension ||
                d.Type2==(int)swDimensionType_e.swHorLinearDimension));
            facts[phase+"Widths"]=Value(width);
            var ann=(IAnnotation)width.GetAnnotation();
            var targets=ann.GetAttachedEntities3() as object[];
            Check(facts[phase+"Thickness"]==stock.ToString(System.Globalization.CultureInfo.InvariantCulture) && facts[phase+"Widths"]=="250" && !width.GetOverride() &&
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
            Probe.AuditBm02(app,drawing,views,(IEdge)targets[0],stamp,depth,stock);
            var rims=new string[notes.Length];
            var marks=new string[notes.Length];
            var linked=new string[compound?notes.Length:0];
            for(int i=0;i<notes.Length;i++){
                var note=notes[i].note;
                Check(BoreNotes.IsOpening(notes[i].edge,bores[i],stock),phase+"Rim"+i);
                var circle=notes[i].circle;
                rims[i]=FormattableString.Invariant($"{circle[0]*1000:0.######},{circle[1]*1000:0.######},{circle[6]*2000:0.######}");
                DisplayReader.Snapshot shot;
                if(compound){
                    var pair=pairs[notes[i].index];
                    CompoundNotes.Check(pair,bores[i]);
                    shot=DisplayReader.ReadNote(pair.Note);
                    // Signature(view) tracks dimensions only. Also compare the
                    // visible annotation across working, reopened and repeat copies.
                    var p=(double[])((IAnnotation)pair.Note.GetAnnotation()).GetPosition();
                    linked[i]=pair.Note.PropertyLinkedText.Replace("\r","")+"|"+Math.Round(p[0],6)+"|"+Math.Round(p[1],6);
                }else shot=DisplayReader.Read(note);
                var raw=String.Concat(shot.Text.Select(t=>t.Text));
                raw=fine?Bm02PitchMark(raw):raw.Replace(" ","");
                var exact=i==0?@"\A<MOD-DIAM>5(?:\.0+)?(?:完全)?贯穿\z":@"\A<MOD-DIAM>6\.80*(?:完全)?贯穿\z";
                if(compound){
                    var compact=BoreGeometry.NormalizeTap(raw.Replace("×","X").Replace("x","X"));
                    Check(compact==(i==0?"M61X45°":"M6<HOLE-SPOT><MOD-DIAM>10<HOLE-DEPTH>5"),phase+"EntryText"+i);
                    raw=i==0?"M6:C1X45":"M6:CB10Z5";
                }else if(depth && i==1){
                    // Verify the linked native text before encoding it for the ASCII receipt.
                    Check(BoreGeometry.NormalizeTap(raw)=="M8<HOLE-DEPTH>16底孔<MOD-DIAM>6.8<HOLE-DEPTH>20钻尖118°",
                        phase+"BlindText");
                    raw="M8:Z16/D6.8:Z20/TIP118";
                }
                Check(shot.Issues.Count==0 && shot.Text.All(t=>Math.Abs(t.RawAngle)<1e-6) &&
                    (tapped?raw==(compound?(i==0?"M6:C1X45":"M6:CB10Z5"):depth && i==1?"M8:Z16/D6.8:Z20/TIP118":left && i==0?"M10-LH":taps[i].size):System.Text.RegularExpressions.Regex.IsMatch(raw,exact)),phase+"Callout"+i);
                facts[phase+"Printed"+i]=raw;
                marks[i]=tapped?raw:"D"+Value(note)+":THRU";
            }
            string rim=String.Join("/",rims);
            facts["bm02Rim"]=rim;
            facts[phase+"Marks"]=String.Join(",",marks);
            Check(rim==(compound?"35,30,7/90,30,10":depth?"35,30,6.8/90,30,6.8":fine?"35,30,8.8/90,30,10.5":left?"35,30,8.5/90,30,6.8":"35,30,5/90,30,6.8") &&
                facts[phase+"Marks"]==(compound?"M6:C1X45,M6:CB10Z5":depth?"M8,M8:Z16/D6.8:Z20/TIP118":fine?"M10X1.25,M12X1.5":left?"M10-LH,M8":tapped?"M6,M8":"D5:THRU,D6.8:THRU"),phase+"MarkRoles");
            facts[phase+"References"]="verified";
            return views.Positions().Concat(new[]{rim,sheet,facts[phase+"Marks"],stamp??""}).Concat(linked)
                .Concat(views.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(doc.GetPathName())+" ","@drawing ")))
                .ToArray();
        }
    }
}
