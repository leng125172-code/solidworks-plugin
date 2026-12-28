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
        internal static string Label(IDisplayDimension d){
            var shot=DisplayReader.Read(d);
            if(d.GetOverride() || !d.IsHoleCallout() || shot.Issues.Any() || ((IAnnotation)d.GetAnnotation()).IsDangling())
                throw new InvalidDataException("B10 孔注读取失败或关联悬空。");
            return String.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","").Replace("x","X").Replace("×","X");
        }
        internal static bool IsOpening(IEdge edge,BoreGeometry bore,double faceZ){
            var curve=(ICurve)edge.GetCurve();
            if(!curve.IsCircle() || edge.GetStartVertex()!=null)return false;
            var c=(double[])curve.CircleParams;
            var s=bore.Size;
            return Mm(c[0])==bore.X && Mm(c[1])==bore.Y && Mm(c[2])==faceZ &&
                Mm(c[6]*2)==(s.HasMouth?s.Outer:s.Pilot);
        }
        static IBody2 Body(IView view)=>(IBody2)((object[])((IPartDoc)view.ReferencedDocument).GetBodies2(0,false))[0];
        internal static double FaceZ(IBody2 body,Spec s){
            var z=((object[])body.GetVertices()).Cast<IVertex>().Select(p=>Mm(((double[])p.GetPoint())[2]));
            return s.Face==Side.Rear?z.Min():z.Max();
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
            var qty=count>1?count+" x ":"";
            if(qty.Length>0 && bore.Size.HasMouth){
                int above=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
                var definition=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                if(String.IsNullOrEmpty(definition))throw new InvalidDataException("B13 缺少上行孔注定义。");
                note.SetText(above,qty+definition);
                qty="";
            }
            var supplement=Supplement(bore.Size);
            if(supplement.Length>0){
                int lower=(int)swDimensionTextParts_e.swDimensionTextCalloutBelow;
                var prefixText="";
                if(!String.IsNullOrWhiteSpace(note.GetText(lower))){
                    // Keep the original native pilot/depth variables on a two-line tap.
                    var definition=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                    if((bore.Size.Purpose!=HoleDesign.Use.Thread && bore.Size.Purpose!=HoleDesign.Use.Pin) ||
                        String.IsNullOrWhiteSpace(definition) ||
                        !definition.Contains("<") || definition==note.GetText(lower))
                        throw new InvalidDataException("H20 孔注下行已有内容，无法安全保留原有定义。");
                    prefixText=definition+" ";
                }
                if(bore.Size.Purpose==HoleDesign.Use.Pin || bore.Size.Purpose==HoleDesign.Use.Thread){
                    var upper=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    if(!ValidDefinition(bore.Size,upper,prefixText+supplement))
                        throw new InvalidDataException("H41 螺纹或销孔缺少关联变量，请核对原生孔定义和模板。");
                }
                note.SetText(lower,prefixText+supplement);
            }
            var prefix=qty+(bore.Size.Face==Side.Rear?"反面 ":"");
            if(prefix.Length>0){
                var slot=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                note.SetText(slot,prefix+note.GetText(slot));
            }
            doc.ForceRebuild3(false);

            return note;
        }
        static IGrouping<Spec,BoreGeometry>[] Groups(IView view,SlotDimensions opening,BoreGeometry[] scheduled){
            var all=scheduled??opening?.Bores??BoreReader.Read(view);
            // Only the scheduled path owns creation and verification of the
            // separate section dimensions for a multi-shoulder bore.
            if(scheduled==null && all.Any(b=>b.Size.NeedsSection))
                throw new InvalidDataException("H37 轴剖孔缺少逐孔设计依据。");
            return NoteGroups(all);
        }
        internal static int Fill(IModelDoc2 doc,IView view,double[] bounds,double w,double h,double gap,SheetZones zones=null,SlotDimensions opening=null,BoreGeometry[] scheduled=null){
            var groups=Groups(view,opening,scheduled);
            var existing=PlateCoordinates.All(view);
            var matched=Inspect(view,groups,existing,false);
            if(existing.Any(d=>!d.IsHoleCallout() && d.Type2==(int)swDimensionType_e.swDiameterDimension))
                throw new InvalidDataException("B17 已有直径标注，请核对后手动补充孔注。");
            // All associations were checked. No placement, rebuild or second
            // traversal of the same native drawing is needed for a no-op.
            if(matched.Count==groups.Length)return 0;
            var layout=new PlateViews((IDrawingDoc)doc,allowSections:scheduled?.Any(b=>b.Size.NeedsSection)==true);
            var neighbors=ViewEnvelope.Others(layout,view);
            var fixedItems=layout.All.SelectMany(PlateCoordinates.All).ToList();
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
            int added=0;
            foreach(var group in groups.OrderBy(g=>g.Key.Face).ThenBy(g=>g.Min(b=>b.X))){
                if(matched.Contains(group.Key))continue;
                var b=group.OrderBy(q=>q.X).ThenByDescending(q=>q.Y).First();
                var px=x+(b.X*.001-midX)*scale;
                var py=y+(b.Y*.001-midY)*scale;
                // Keep the lower and right ordinate rails clear of note text.
                var left=px<x;
                var above=py>=y;
                var cx=x+(left?-1:1)*(rx+.045);
                var cy=y+(above?1:-1)*(ry+.016);
                if(opening!=null && b.Size.Type==Kind.Through)cy=py;
                if(b.Size.Face==Side.Rear){cx=px+(left?-.016:.016);cy=y+ry+(scale>1.5 ? .026 : .038);}
                // Approach from outside the plate width, below the overall
                // dimension and above the top of the right ordinate rail.
                if(opening!=null && b.Size.Face==Side.Rear && !left && above){
                    cx=x+rx+.033;
                    cy=y+ry+.011;
                }
                var note=Add(doc,view,b,group.Count(),cx,cy);
                if(CalloutPlacement.TryPlace(doc,note,fixedItems,outline,w*1000,h*1000,gap,out var tries,zones,neighbors)==CalloutPlacement.Result.NeedsReview)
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
            bool definitions=expectedGroups.Any(g=>g.Key.Purpose!=HoleDesign.Use.Plain ||
                g.Key.Type==Kind.Countersink);
            var notes=dimensions.Where(d=>d.IsHoleCallout()).Select(d=>new {
                Dimension=d,Text=Label(d),
                Above=definitions?d.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition):null,
                Below=definitions?d.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition):null
            }).ToList();
            var matched=new HashSet<Spec>();
            foreach(var group in expectedGroups){
                var found=notes.Where(n=>LabelMatches(group.Key,group.Count(),n.Text,n.Above,n.Below)).ToArray();
                if(!complete && found.Length==0)continue;
                if(found.Length!=1)throw new InvalidDataException("B14 孔注与孔型或数量不匹配。");
                if(group.Key.Type==Kind.Countersink){
                    if(!SinkDefinitions(found[0].Above,found[0].Below))
                        throw new InvalidDataException("H36 锥形沉头的孔径、大径或夹角未保留原生变量。");
                }
                var z=FaceZ(body,group.Key);
                var targets=((IAnnotation)found[0].Dimension.GetAnnotation()).GetAttachedEntities3() as object[];
                if(targets==null || targets.Length!=1 || !(targets[0] is IEdge edge) || !group.Any(b=>IsOpening(edge,b,z)))
                    throw new InvalidDataException("B15 孔注未关联到正确加工面的孔口。");
                notes.Remove(found[0]);
                matched.Add(group.Key);
            }
            if(notes.Count>0)throw new InvalidDataException("B16 孔注重复或无匹配。");
            return matched;
        }
    }
}
