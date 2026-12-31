using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    internal static class BoreNotes {
        static string Num(double n)=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
        internal static string Expected(Spec s,int count)=>BoreGeometry.Expected(s,count);
        internal static string Label(IDisplayDimension d)=>Label(d,DisplayReader.Read(d));
        static string Label(IDisplayDimension d,DisplayReader.Snapshot shot){
            if(d.GetOverride() || !d.IsHoleCallout() || shot.Issues.Any() || ((IAnnotation)d.GetAnnotation()).IsDangling())
                throw new InvalidDataException("B10 孔注读取失败或关联悬空。");
            return String.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","").Replace("x","X").Replace("×","X");
        }
        internal static CutCallout ReadCut(IDisplayDimension d,IEdge rim,string upper,string lower){
            // A geometric cut can have a separate lower qualifier. Its exact
            // content is checked by CutCallout against the bound profile.
            if((lower??"").Contains("<hw-") || (upper??"").Contains("<hw-") ||
               !d.IsHoleCallout() || d.GetOverride() || d.ShowParenthesis)return default;
            var faces=rim.GetTwoAdjacentFaces2() as object[];
            if(faces==null || faces.Length!=2)return default;
            var wall=faces.OfType<IFace2>().SingleOrDefault(f=>{
                var surface=(ISurface)f.GetSurface();
                return surface.IsCylinder() || surface.IsCone();
            });
            bool conical=wall!=null && ((ISurface)wall.GetSurface()).IsCone();
            var owner=wall?.GetFeature() as IFeature;
            var type=owner?.GetTypeName2();
            if(type=="ICE")type=owner.GetTypeName();
            bool stock=type=="Boss" || type=="BossExtrude" || type=="Extrusion";
            if(!stock && type!="Cut" && type!="CutExtrude")return default;
            var variables=d.GetHoleCalloutVariables();
            if(variables!=null && (!(variables is Array list) || list.Length!=0))return default;
            return new CutCallout(Mm(d.GetDimension2(0).SystemValue),
                d.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition),
                d.GetText((int)swDimensionTextParts_e.swDimensionTextSuffixDefinition),stock,conical);
        }
        // Snapshot only numeric data during one read. Never retain a COM
        // object across feature edits, rebuilds or a configuration switch.
        internal static Func<BoreGeometry,double,bool> OpeningMatcher(IEdge edge){
            var curve=(ICurve)edge.GetCurve();
            if(!curve.IsCircle() || edge.GetStartVertex()!=null)return (b,z)=>false;
            var c=(double[])curve.CircleParams;
            double x=Mm(c[0]),y=Mm(c[1]),height=Mm(c[2]),diameter=Mm(c[6]*2);
            return (b,z)=>x==b.X && y==b.Y && height==z &&
                diameter==(b.Size.HasMouth?b.Size.Outer:b.Size.Pilot);
        }
        internal static bool IsOpening(IEdge edge,BoreGeometry bore,double faceZ)=>
            OpeningMatcher(edge)(bore,faceZ);
        static IBody2 Body(IView view)=>(IBody2)((object[])((IPartDoc)view.ReferencedDocument).GetBodies2(0,false))[0];
        internal static Func<Spec,double> FaceHeights(IBody2 body){
            var z=((object[])body.GetVertices()).Cast<IVertex>().Select(p=>Mm(((double[])p.GetPoint())[2])).ToArray();
            double rear=z.Min(),front=z.Max();
            return s=>s.Face==Side.Rear?rear:front;
        }
        internal static double FaceZ(IBody2 body,Spec s)=>FaceHeights(body)(s);
        internal static IEdge[] RearMouths(IView view,BoreGeometry[] bores){
            var body=Body(view);
            var heights=FaceHeights(body);
            var rims=((object[])body.GetEdges()).Cast<IEdge>().Select(e=>(edge:e,match:OpeningMatcher(e))).ToArray();
            return bores.Select(b=>{
                var matches=rims.Where(r=>r.match(b,heights(b.Size))).ToArray();
                if(matches.Length!=1)throw new InvalidDataException("B19 无法核实唯一的反面孔口。");
                return matches[0].edge;
            }).ToArray();
        }
        static double? BlindSource(IEdge edge,Spec size,string definition){
            if(size.Type!=Kind.Through || !(definition??"").Contains("<hw-threaddepth>"))return null;
            var faces=edge.GetTwoAdjacentFaces2() as object[];
            var wall=faces?.OfType<IFace2>().SingleOrDefault(f=>((ISurface)f.GetSurface()).IsCylinder());
            var feature=wall?.GetFeature() as IFeature;
            var data=feature?.GetDefinition() as IWizardHoleFeatureData2;
            if(data==null || !ModelHoleSchedule.BlindOverrun(data,size))
                throw new InvalidDataException("H41 无法核对盲孔向导、实际贯穿及全厚攻丝依据。");
            return Mm(data.ThreadDepth);
        }
        internal static IDisplayDimension Add(IModelDoc2 doc,IView view,BoreGeometry bore,int count,double x,double y){
            var body=Body(view);
            var z=FaceZ(body,bore.Size);
            var edge=((object[])body.GetEdges()).Cast<IEdge>().Single(e=>IsOpening(e,bore,z));
            doc.ClearSelection2(true);
            IDisplayDimension note;
            try{
                if(!view.SelectEntity(edge,false))throw new InvalidDataException("B11 无法选择孔口边。");
                note=(IDisplayDimension)((IDrawingDoc)doc).AddHoleCallout2(x,y,0);
                if(note==null)throw new InvalidDataException("B12 无法创建原生孔注。");
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            CutCallout Source(string upper,string lower){
                var refs=((IAnnotation)note.GetAnnotation()).GetAttachedEntities3() as object[];
                if(refs?.Length!=1 || !(refs[0] is IEdge rim) || !IsOpening(rim,bore,z))
                    throw new InvalidDataException("B15 重建后无法核对孔注所关联的孔口。");
                return ReadCut(note,rim,upper,lower);
            }
            if(bore.Size.Compound){
                string Def(swDimensionTextParts_e part)=>note.GetText((int)part)??"";
                var top=Def(swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                var center=Def(swDimensionTextParts_e.swDimensionTextPrefixDefinition);
                var bottom=Def(swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                if(!(top+center+bottom).Contains("<hw-threaddesc>")){
                    if(!Source(top,bottom).CompoundSource(bore.Size,top,bottom,Label(note)))
                        throw new InvalidDataException($"H52 X={bore.X} Y={bore.Y} 组合孔入口尺寸或类型与设计不符。");
                    throw new InvalidDataException($"H49 X={bore.X} Y={bore.Y} 孔口标注未关联下段螺纹，请核对组合孔。");
                }
                if(center.Length!=0 || Def(swDimensionTextParts_e.swDimensionTextSuffixDefinition).Length!=0 ||
                   !LabelMatches(bore.Size,count,Label(note),top,bottom))
                    throw new InvalidDataException($"H50 X={bore.X} Y={bore.Y} 无法核实同一孔注的入口尺寸和螺纹关联。");
                return note;
            }
            if(bore.Size.SectionOnly){
                if(count!=1)throw new InvalidDataException("H46 多个复杂孔需要分别关联孔口。");
                // Keep SOLIDWORKS' own multi-row definition and driven value.
                // Design qualifiers are checked again against the bound
                // section before review, and after reopening the drawing.
                var extra=ProfileSuffix(bore.Size);
                if(bore.Size.Type==Kind.Taper){
                    var upper=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    var lower=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                    if(!Source(upper,lower).TaperSource(bore.Size,upper,lower))
                        throw new InvalidDataException("H46 无法核实锥孔的大端原生直径及贯穿状态。");
                    var suffix=note.GetText((int)swDimensionTextParts_e.swDimensionTextSuffixDefinition);
                    note.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,
                        (bore.Size.Face==Side.Rear?"反面 ":"")+"锥孔 <MOD-DIAM>");
                    note.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix,
                        " / <MOD-DIAM>"+Num(bore.Size.Pilot)+" "+suffix);
                    note.SetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelow,extra);
                }else if(extra.Length>0){
                    int part=(int)swDimensionTextParts_e.swDimensionTextSuffix;
                    note.SetText(part,note.GetText((int)swDimensionTextParts_e.swDimensionTextSuffixDefinition)+extra);
                }
                if(bore.Size.Face==Side.Rear && bore.Size.Type!=Kind.Taper){
                    int part=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                    note.SetText(part,"反面 "+note.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition));
                }
                doc.ForceRebuild3(false);
                return note;
            }
            var qty=count>1?count+" x ":"";
            if(qty.Length>0 && bore.Size.HasMouth){
                int above=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
                var definition=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                if(String.IsNullOrEmpty(definition))throw new InvalidDataException("B13 缺少上行孔注定义。");
                note.SetText(above,qty+definition);
                qty="";
            }
            var supplement=Supplement(bore.Size);
            if(bore.Size.Purpose==HoleDesign.Use.Thread){
                int below=(int)swDimensionTextParts_e.swDimensionTextCalloutBelow;
                int belowDef=(int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition;
                var above=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                int central=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                var native=note.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition);
                if(bore.Size.LeftHand && !BoundTap(bore.Size))
                    throw new InvalidDataException($"H41 X={bore.X} Y={bore.Y} 无法验证左旋螺纹等级、孔型或深度。");
                if(BoundTap(bore.Size)){
                    if(!String.IsNullOrWhiteSpace(note.GetText(belowDef)) ||
                       !String.IsNullOrWhiteSpace(note.GetText(below)))
                        throw new InvalidDataException($"H41 X={bore.X} Y={bore.Y} 原生孔注下行已有内容。");
                    (string above,string center) compact;
                    try{compact=PlateTapRows(bore.Size,count,above,native,note.GetText(central),
                        BlindSource(edge,bore.Size,native));}
                    catch(InvalidDataException ex){
                        throw new InvalidDataException($"H41 X={bore.X} Y={bore.Y} "+ex.Message.Substring(4),ex);
                    }
                    note.SetText((int)swDimensionTextParts_e.swDimensionTextCalloutAbove,compact.above);
                    note.SetText(central,compact.center);
                    doc.ForceRebuild3(false);
                    var head=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    var centerDefinition=note.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition);
                    var tail=note.GetText(belowDef);
                    if(!String.IsNullOrWhiteSpace(tail) || !PlateTapMatches(bore.Size,count,
                       NormalizeTap(Label(note)),head,LowerDefinition(head,centerDefinition,tail)))
                        throw new InvalidDataException($"H41 X={bore.X} Y={bore.Y} 螺纹规格或深度与关联定义不符。");
                    return note;
                }
                if(!String.IsNullOrWhiteSpace(native) && String.IsNullOrWhiteSpace(note.GetText(belowDef)) &&
                    String.IsNullOrWhiteSpace(note.GetText(below)) && ValidDefinition(bore.Size,above,native+supplement)){
                    bool swap=count==1 && bore.Size.Face!=Side.Rear && native.Contains("<hw-threaddesc>");
                    if(swap){
                        var rows=ThreadRows(bore.Size,above,native,note.GetText(central));
                        note.SetText((int)swDimensionTextParts_e.swDimensionTextCalloutAbove,rows.thread);
                        note.SetText(central,rows.pilot);
                    }else{
                        var explicitPitch=CenterTap(bore.Size,above,native,note.GetText(central));
                        if(explicitPitch!=null)note.SetText(central,explicitPitch);
                        if(supplement.Length>0)note.SetText(below,supplement);
                    }
                    doc.ForceRebuild3(false);
                    above=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    var combined=note.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition)+note.GetText(belowDef);
                    if((swap && !(above??"").Contains("<hw-threaddesc>")) ||
                       !LabelMatches(bore.Size,1,Label(note),above,combined))
                        throw new InvalidDataException($"H41 X={bore.X} Y={bore.Y} TapCenter 螺纹主行与设计不符。");
                    supplement="";
                }
            }
            if(supplement.Length>0){
                int lower=(int)swDimensionTextParts_e.swDimensionTextCalloutBelow;
                var prefixText="";
                if(!String.IsNullOrWhiteSpace(note.GetText(lower))){
                    // Keep native diameter and depth variables when appending design text.
                    var definition=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                    if(!bore.Size.NeedsDefinition ||
                        String.IsNullOrWhiteSpace(definition) ||
                        !definition.Contains("<") || definition==note.GetText(lower))
                        throw new InvalidDataException("H20 孔注下行已有内容，无法安全保留原有定义。");
                    prefixText=definition+" ";
                }
                if(bore.Size.NeedsDefinition){
                    var upper=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    var lowerDef=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                    var cut=prefixText=="" && bore.Size.Purpose!=HoleDesign.Use.Thread?
                        Source(upper,lowerDef):default;
                    if(cut.PinSource(bore.Size,upper,lowerDef) || cut.DrillCut(bore.Size,1,upper,lowerDef,false)){
                        int suffix=(int)swDimensionTextParts_e.swDimensionTextSuffix;
                        note.SetText(suffix,note.GetText(suffix)+supplement);
                        supplement="";
                    }else if(!cut.FlatSource(bore.Size,upper,lowerDef) &&
                             !ValidDefinition(bore.Size,upper,prefixText+supplement)){
                        string location=$"X={bore.X} Y={bore.Y}";
#if !ENGINEER_BUILD
                        string Tokens(string value)=>String.Join(",",System.Text.RegularExpressions.Regex
                            .Matches(value??"",@"<(?:hw-|MOD-|HOLE-)[a-zA-Z0-9_-]+>")
                            .Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Value));
                        location+=$" {bore.Size.Type}/{bore.Size.Purpose} A={Tokens(upper)} B={Tokens(prefixText)}";
#endif
                        throw new InvalidDataException("H41 "+location+" 钻尖盲孔、螺纹孔或销孔缺少关联变量，请核对原生孔定义和模板。");
                    }
                }
                if(supplement.Length>0)note.SetText(lower,prefixText+supplement);
            }
            var prefix=qty+(bore.Size.Face==Side.Rear?"反面 ":"");
            if(prefix.Length>0){
                var slot=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                note.SetText(slot,prefix+note.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition));
            }
            doc.ForceRebuild3(false);

            return note;
        }
        // An opposite-face cut can yield just the recess. Keep the driven
        // outer diameter and native depth suffix. A geometric cut has no
        // Wizard pilot variable: validate its second row against the actual
        // coaxial wall both here and during every subsequent inspection.
        static void CompleteRearCut(IModelDoc2 doc,IView view,BoreGeometry bore,IDisplayDimension note){
            var target=((IAnnotation)note.GetAnnotation()).GetAttachedEntities3() as object[];
            if(target?.Length!=1 || !(target[0] is IEdge rim))return;
            string Above()=>note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
            string Below()=>note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
            var cut=ReadCut(note,rim,Above(),Below());
            if(!cut.RearMouth(bore.Size,Label(note),Above(),Below()))return;
            var body=Body(view);
            var profile=BoreReader.ReadProfiles(body).Single(h=>h.X==bore.X && h.Y==bore.Y).Profile;
            string row=RearPilotRow(bore.Size,profile);
            if(!IsOpening(rim,bore,FaceZ(body,bore.Size)))
                throw new InvalidDataException("H47 反面沉孔未关联到背面孔口。");
            note.SetText((int)swDimensionTextParts_e.swDimensionTextCalloutAbove,row);
            note.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,"反面 <HOLE-SPOT> <MOD-DIAM>");
            doc.ForceRebuild3(false);
            var updated=((IAnnotation)note.GetAnnotation()).GetAttachedEntities3() as object[];
            var rebuilt=Body(view);
            if(updated?.Length!=1 || !(updated[0] is IEdge current) ||
               !IsOpening(current,bore,FaceZ(rebuilt,bore.Size)))
                throw new InvalidDataException("H47 重建后反面沉孔引用发生变化。");
            var written=ReadCut(note,current,Above(),Below());
            if(!written.Matches(bore.Size,1,Label(note),Above(),Below()))
                throw new InvalidDataException($"H47 X={bore.X} Y={bore.Y} 无法核实同一孔注中的贯穿孔与反面沉孔。");
        }
        static IGrouping<Spec,BoreGeometry>[] Groups(IView view,SlotDimensions opening,BoreGeometry[] scheduled){
            var all=scheduled??opening?.Bores??BoreReader.Read(view);
            // Complex bores always require design binding, including on a
            // sheet where the full profile is carried by the mouth callout.
            if(scheduled==null && all.Any(b=>b.Size.NeedsSection))
                throw new InvalidDataException("H37 轴剖孔缺少逐孔设计依据。");
            return scheduled==null?NoteGroups(all):PlateGroups(all);
        }
        static PlateRims ProjectRims(IView view,IGrouping<Spec,BoreGeometry>[] groups)=>
            groups.Any(g=>g.Key.SectionOnly || CalloutSearch.FrontCompound(g.Key))?
            new PlateRims(groups.SelectMany(g=>g),(double[])view.ModelToViewTransform.ArrayData):null;
        internal static int Fill(IModelDoc2 doc,IView view,double[] bounds,double w,double h,double gap,SheetZones zones=null,SlotDimensions opening=null,BoreGeometry[] scheduled=null){
            var groups=Groups(view,opening,scheduled);
            var existing=PlateCoordinates.All(view);
            var matched=Inspect(view,groups,existing,false);
            if(existing.Any(d=>!d.IsHoleCallout() && d.Type2==(int)swDimensionType_e.swDiameterDimension))
                throw new InvalidDataException("B17 已有直径标注，请核对后手动补充孔注。");
            // All associations were checked. No placement, rebuild or second
            // traversal of the same native drawing is needed for a no-op.
            if(matched.Count==groups.Length)return 0;
            var layout=new PlateViews((IDrawingDoc)doc,allowBack:DrillLayout.NeedsRear(scheduled),allowSections:scheduled?.Any(b=>b.Size.NeedsSection)==true);
            var neighbors=ViewEnvelope.Others(layout,view);
            var pairs=CompoundNotes.Pairs(view,existing);
            var sourceIds=CompoundNotes.Sources(pairs);
            var otherNotes=pairs.ToList();
            var fixedItems=layout.All.SelectMany(PlateCoordinates.All)
                .Where(d=>sourceIds.Count==0 || !sourceIds.Contains(d.GetNameForSelection())).ToList();
            // GetOutline includes existing dimensions. Derive the plate envelope
            // from the model so leaders stay on the nearest side of the plate.
            var corners=((object[])Body(view).GetVertices()).Cast<IVertex>()
                .Select(p=>(double[])p.GetPoint()).ToArray();
            var pos=(double[])view.Position;
            var scale=view.ScaleDecimal;
            double x=pos[0],y=pos[1];
            double midX=(corners.Max(p=>p[0])+corners.Min(p=>p[0]))/2;
            double midY=(corners.Max(p=>p[1])+corners.Min(p=>p[1]))/2;
            double rx=(corners.Max(p=>p[0])-midX)*scale;
            double ry=(corners.Max(p=>p[1])-midY)*scale;
            var outline=new Footprint(new Point(x*1000,y*1000),rx*2000,ry*2000,0);
            // Fan the top row out in X order. Sending the two right-hand
            // features to the same corner can reverse their leaders.
            var fan=scheduled?.Length>1 && SheetPlan.ThreeViewPlate(scheduled);
            var rows=new int[2,2];
            var topY=fan?scheduled.Max(q=>q.Y):0;
            var lifted=opening==null && !fan && CalloutSearch.LiftLeftRow(groups,midX*1000,midY*1000,
                corners.Max(p=>p[1])*1000,scale);
            var rims=lifted?new PlateRims(groups.SelectMany(g=>g),(double[])view.ModelToViewTransform.ArrayData):
                ProjectRims(view,groups);
            int added=0;
            foreach(var group in groups.OrderBy(g=>g.Key.Compound).ThenBy(g=>g.Key.Face).ThenBy(g=>g.Min(b=>b.X))){
                if(matched.Contains(group.Key))continue;
                var b=group.OrderBy(q=>q.X).ThenByDescending(q=>q.Y).First();
                var px=x+(b.X*.001-midX)*scale;
                var py=y+(b.Y*.001-midY)*scale;
                // Keep the lower and right ordinate rails clear of note text.
                var left=px<x;
                var above=py>=y;
                var cx=x+(left?-1:1)*(rx+.045);
                var cy=y+(above?1:-1)*(ry+.016);
                if(fan && b.Y==topY && above && b.Size.Face!=Side.Rear){
                    cx=px+(px-x)*.55;
                    cy+=Math.Abs(px-x)<rx/2?.012:0;
                }
                if(fan && b.Size.SectionOnly && !left){
                    cx=x+rx+.057;
                    cy=py+(b.Size.Type==Kind.Stepped?.019:b.Size.Type==Kind.Taper?.006:-.006);
                }
                if(opening!=null && b.Size.Type==Kind.Through)cy=py;
                if(b.Size.Face==Side.Rear){cx=px+(left?-.016:.016);cy=y+ry+(scale>1.5 ? .026 : .038);}
                // Approach from outside the plate width, below the overall
                // dimension and above the top of the right ordinate rail.
                if(opening!=null && b.Size.Face==Side.Rear && !left && above){
                    cx=x+rx+.033;
                    cy=y+ry+.011;
                }
                // Reserve the lateral margin for both rows of the rear callout.
                if(b.Size.Type==Kind.Counterbore && b.Size.Face==Side.Rear &&
                   left && DrillLayout.NeedsRear(scheduled)){
                    cx=x-rx-.016;
                    cy=py+.008;
                }
                if(fan && group.Count()==1 && SheetPlan.GridLanding(scheduled,b,rx*1000,ry*1000) is Point target){
                    cx=x+target.X*.001;
                    cy=y+target.Y*.001;
                }
                // Single-line through notes around the same corner can share
                // an initial elbow. Separate those rows before CAD sizes the
                // leaders, then check their actual extents after the rebuild.
                bool singleRow=b.Size.Type==Kind.Through &&
                    (b.Size.Purpose==HoleDesign.Use.Plain || BoundTap(b.Size));
                if(lifted){
                    // Count preserved notes too. A partial drawing keeps its
                    // existing associations and does not collapse the free rows.
                    int rank=groups.Count(g=>g.First().X<b.X);
                    double room=(corners.Max(p=>p[1])*1000-b.Y)*scale;
                    cy=py+CalloutSearch.ShelfMm(rank,groups.Length,groups.Any(g=>g.Key.Compound),room)*.001;
                }else if(singleRow && !fan && opening==null && b.Size.Face==Side.Both){
                    int row=rows[left?0:1,above?0:1]++;
                    cy+=(above?1:-1)*CalloutSearch.RowOffsetMm(row)*.001;
                }
                var axis=b.Size.Compound?rims.Center(b):new Point(px*1000,py*1000);
                int neighborHits=0,lowerHits=0;
                var trace=b.Size.Compound?new CompoundPlacement.Trace():null;
                bool HitsRim(IList<Footprint> lines){
                    if(rims?.Hit(b.X,b.Y,lines)!=null){neighborHits++;return true;}
                    if(lifted && CalloutSearch.FallsBelowRow(lines,axis,b.Size,scale)){
                        if(trace!=null && lowerHits==0)
                            trace.Lowest=CompoundPlacement.Trace.Unit(lines.Where(l=>CalloutSearch.BelowRow(l,axis,b.Size.Outer*scale/2))
                                .Min(l=>l.Low(false))-axis.Y).ToString();
                        lowerHits++;return true;
                    }
                    return false;
                }
                if(b.Size.Compound){
                    if(group.Count()!=1)throw new InvalidDataException("H53 同规格组合孔数量关联未核实。");
                    bool aimed=false;
                    try{
                        var pair=CompoundNotes.Create(doc,view,b,cx,cy,rims,lifted,trace);
                        void Aim(){if(lifted)aimed=CompoundPlacement.Aim(doc,pair,rims,b,trace);}
                        Aim();
                        CompoundPlacement.Place(doc,pair,fixedItems,otherNotes,outline,w*1000,h*1000,gap,zones,neighbors,HitsRim,Aim,box=>trace.Bounds(box,axis));
                        if(lifted && !aimed)
                            throw new InvalidDataException("B18 组合孔上半圆引线未核实。"+trace.Summary());
                        CompoundNotes.Check(pair,b);
                        otherNotes.Add(pair);
                    }catch(InvalidDataException ex) when(ex.Message.StartsWith("H53 ",StringComparison.Ordinal) ||
                        ex.Message.StartsWith("B18 ",StringComparison.Ordinal)){
                        string why=ex.Message.StartsWith("B18 ",StringComparison.Ordinal) && (neighborHits+lowerHits)>0?
                            $" 邻孔({neighborHits}) 下跨({lowerHits}) 调整箭头({(aimed?1:0)})"+trace.Summary():"";
                        throw new InvalidDataException(ex.Message.Substring(0,4)+$"X={b.X} Y={b.Y} "+ex.Message.Substring(4)+why,ex);
                    }
                    added++;
                    continue;
                }
                var note=Add(doc,view,b,group.Count(),cx,cy);
                if(group.Count()==1 && !b.Size.Compound && b.Size.Type==Kind.Counterbore && b.Size.Face==Side.Rear &&
                    !String.IsNullOrWhiteSpace(b.Size.Basis))
                    CompleteRearCut(doc,view,b,note);
                if(CalloutPlacement.TryPlace(doc,note,fixedItems,outline,w*1000,h*1000,gap,out var tries,zones,neighbors,HitsRim,separateRows:singleRow,compounds:otherNotes)==CalloutPlacement.Result.NeedsReview)
                    throw new InvalidDataException("B18 孔注空间不足，请核对孔中心 X="+Num(b.X)+" Y="+Num(b.Y)+" mm。");
                fixedItems.Add(note);
                added++;
            }
            Verify(view,true,opening,scheduled);
            return added;
        }
        internal static void Verify(IView view,bool complete=true,SlotDimensions opening=null,BoreGeometry[] scheduled=null){
            Inspect(view,Groups(view,opening,scheduled),PlateCoordinates.All(view),complete);
        }
        static HashSet<Spec> Inspect(IView view,IEnumerable<IGrouping<Spec,BoreGeometry>> groups,
                                     IEnumerable<IDisplayDimension> dimensions,bool complete){
            var body=Body(view);
            // Snapshot labels once per inspection. Only managed keys escape
            // this method. A post-write verification always starts fresh.
            var expectedGroups=groups.ToArray();
            var rims=ProjectRims(view,expectedGroups);
            bool definitions=expectedGroups.Length>0;
            var pairs=CompoundNotes.Pairs(view,dimensions);
            var sourceIds=CompoundNotes.Sources(pairs);
            var paired=new HashSet<Spec>();
            var height=BoreNotes.FaceHeights(body);
            foreach(var pair in pairs){
                var hits=expectedGroups.Where(g=>g.Key.Compound && g.Count()==1 &&
                    CompoundNotes.At(pair,g.Single(),height(g.Key))).ToArray();
                if(hits.Length!=1 || !paired.Add(hits[0].Key))
                    throw new InvalidDataException("H53 组合合注重复或与模型不符。");
                var bore=hits[0].Single();
                CompoundNotes.Check(pair,bore);
                var arrow=((IAnnotation)pair.Note.GetAnnotation()).GetLeaderPointsAtIndex(0) as double[];
                if(rims==null || !rims.Leader(bore,arrow,out _,out _,out _))
                    throw new InvalidDataException($"H48 X={bore.X} Y={bore.Y} 组合孔箭头未落在加工面外圆。");
                var mark=new Mark(pair.Mouth,DisplayReader.ReadNote(pair.Note));
                if(mark.Review.Count!=0 || rims?.Hit(bore.X,bore.Y,mark.Lines)!=null)
                    throw new InvalidDataException($"H48 X={bore.X} Y={bore.Y} 组合孔引线或显示需复核。");
            }
            var notes=dimensions.Where(d=>d.IsHoleCallout() &&
                (sourceIds.Count==0 || !sourceIds.Contains(d.GetNameForSelection()))).Select(d=>{
                if(((IAnnotation)d.GetAnnotation()).Visible==(int)swAnnotationVisibilityState_e.swAnnotationHidden)
                    throw new InvalidDataException("H53 有未核实的隐藏孔注，不能代替可见的孔注。");
                var shot=DisplayReader.Read(d);
                var text=Label(d,shot);
                var targets=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                if(targets==null || targets.Length!=1 || !(targets[0] is IEdge edge) ||
                    edge.GetStartVertex()!=null || !(edge.GetCurve() is ICurve curve) || !curve.IsCircle())
                    throw new InvalidDataException("B15 孔注未关联到完整孔口圆边。");
                var c=(double[])curve.CircleParams;
                if(rims!=null){
                    var mark=new Mark(shot);
                    if(mark.Review.Count!=0)throw new InvalidDataException("H48 请核对孔注显示数据。");
                    var hit=rims.Hit(Mm(c[0]),Mm(c[1]),mark.Lines);
                    if(hit!=null)
                        throw new InvalidDataException($"H48 X={Mm(c[0])} Y={Mm(c[1])} 引线穿过或紧贴 X={hit.X} Y={hit.Y} 孔口。");
                }
                var upper=definitions?d.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition):null;
                var lower=definitions?d.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition):null;
                var central=definitions?d.GetText((int)swDimensionTextParts_e.swDimensionTextPrefixDefinition):null;
                if(expectedGroups.Any(g=>g.Key.Compound && g.Any(b=>b.X==Mm(c[0]) && b.Y==Mm(c[1]))) &&
                   (!String.IsNullOrEmpty(central) ||
                    !String.IsNullOrEmpty(d.GetText((int)swDimensionTextParts_e.swDimensionTextSuffixDefinition)) ||
                    d.ShowParenthesis))
                    throw new InvalidDataException($"H50 X={Mm(c[0])} Y={Mm(c[1])} 组合孔注含额外前后缀或参考尺寸。");
                lower=LowerDefinition(upper,central,lower);
                return (Mm(c[0]),Mm(c[1]),Mm(c[2]),Mm(c[6]*2),text,upper,lower,ReadCut(d,edge,upper,lower));
            }).ToArray();
            if(notes.Length==0 && !complete)return paired;
            var z=((object[])body.GetVertices()).Cast<IVertex>().Select(v=>Mm(((double[])v.GetPoint())[2])).ToArray();
            var rest=expectedGroups.Where(g=>!paired.Contains(g.Key)).ToArray();
            paired.UnionWith(MatchNativeNotes(rest,notes,z.Max(),z.Min(),complete));
            return paired;
        }
    }
}
