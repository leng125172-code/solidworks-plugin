using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Equal diameters are not evidence of a design pattern. Bind by actual mouth.
    internal static class LayeredBoreNotes {
        internal static bool OnBack(BoreGeometry b)=>
            (b.Size.Type==BoreGeometry.Kind.Blind || b.Size.SectionOnly) &&
            b.Size.Face==BoreGeometry.Side.Rear;
        internal static int Apply(IModelDoc2 doc,PlateViews views,IBody2 body,BoreGeometry[] holes,
                                  bool create,SheetZones zones,double gap){
            IView DrawingView(BoreGeometry b)=>OnBack(b)?views.Back:views.Main;
            var z=holes.Select(b=>BoreNotes.FaceZ(body,b.Size)).ToArray();
            bool[] Inspect(){
                // Section-only bores are proved by their axial marks.
                // Treat an extra hole callout on one of them as a duplicate.
                var seen=holes.Select(b=>b.Size.SectionOnly).ToArray();
                foreach(var v in views.All)
                foreach(var d in PlateCoordinates.All(v)){
                    if(!d.IsHoleCallout()){
                        if(d.Type2==(int)swDimensionType_e.swDiameterDimension)
                            throw new InvalidDataException("H27 组合板已有直径尺寸，请核对重复标注。");
                        continue;
                    }
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    var edges=(refs??Array.Empty<object>()).OfType<IEdge>().ToArray();
                    var ids=Enumerable.Range(0,holes.Length).Where(i=>edges.Any(e=>BoreNotes.IsOpening(e,holes[i],z[i]))).ToArray();
                    if(d.GetOverride() || refs==null || refs.Length!=1 ||
                        edges.Length!=1 || ids.Length!=1 || v!=DrawingView(holes[ids[0]]) || seen[ids[0]])
                        throw new InvalidDataException("H28 组合板孔注重复、合并、改写或加工面关联不明。");
                    var size=holes[ids[0]].Size;
                    bool special=size.NeedsDefinition;
                    string Definition(swDimensionTextParts_e part)=>special?d.GetText((int)part):null;
                    var upper=Definition(swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                    var lower=Definition(swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                    if(size.Purpose==HoleDesign.Use.Thread)
                        lower=BoreGeometry.LowerDefinition(upper,Definition(swDimensionTextParts_e.swDimensionTextPrefixDefinition),lower);
                    if(size.Type==BoreGeometry.Kind.Countersink && !BoreGeometry.SinkDefinitions(upper,lower))
                        throw new InvalidDataException($"H36 组合板 H{ids[0]+1} 沉头孔径、大径或夹角缺少原生变量。");
                    var label=BoreNotes.Label(d);
                    if(!BoreGeometry.LabelMatches(size,1,label,upper,lower) &&
                       !BoreNotes.ReadCut(d,edges[0],upper,lower).Matches(size,1,label,upper,lower))
                        throw new InvalidDataException($"H28 组合板 H{ids[0]+1} 孔注、设计规格或原生关联变量不符。");
                    seen[ids[0]]=true;
                }
                return seen;
            }
            var present=Inspect();
            if(present.All(p=>p))return 0;
            if(!create)throw new InvalidDataException("H29 组合板缺少孔注 "+
                string.Join("、",Enumerable.Range(0,holes.Length).Where(i=>!present[i]).Select(i=>"H"+(i+1))));
            var fixedItems=views.All.SelectMany(PlateCoordinates.All).ToList();
            double w=0,h=0;
            ((ISheet)((IDrawingDoc)doc).GetCurrentSheet()).GetSize(ref w,ref h);
            int warnings=0;
            foreach(var hole in holes.Where((b,i)=>!present[i])){
                var view=DrawingView(hole);
                var neighbors=ViewEnvelope.Others(views,view);
                var box=new ViewEnvelope(view);
                var m=(double[])view.ModelToViewTransform.ArrayData;
                double x=m[9]+hole.X*.001*m[0]*m[12];
                double y=m[10]*1000+hole.Y*m[4]*m[12];
                double rail=y>=(box.Top+box.Bottom)/2?box.Top+20:box.Bottom-20;
                var note=BoreNotes.Add(doc,view,hole,1,x,rail*.001);
                if(CalloutPlacement.TryPlace(doc,note,fixedItems,box.Box,w*1000,h*1000,gap,out var tries,zones,neighbors)
                    ==CalloutPlacement.Result.NeedsReview)warnings++;
                fixedItems.Add(note);
            }
            if(!Inspect().All(p=>p))throw new InvalidDataException("H29 新建后未能复核全部孔注。");
            return warnings;
        }
    }
}
