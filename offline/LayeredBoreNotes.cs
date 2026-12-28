using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Equal diameters are not evidence of a design pattern. Bind by actual mouth.
    internal static class LayeredBoreNotes {
        internal static int Apply(IModelDoc2 doc,PlateViews views,IBody2 body,BoreGeometry[] holes,
                                  bool create,SheetZones zones,double gap){
            var z=holes.Select(b=>BoreNotes.FaceZ(body,b.Size)).ToArray();
            bool[] Inspect(){
                var seen=new bool[holes.Length];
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
                    if(v!=views.Main || d.GetOverride() || edges.Length!=1 || ids.Length!=1 || seen[ids[0]] ||
                        BoreNotes.Label(d)!=BoreNotes.Expected(holes[ids[0]].Size,1))
                        throw new InvalidDataException("H28 组合板孔注重复、合并、改写或加工面关联不明。");
                    seen[ids[0]]=true;
                }
                return seen;
            }
            var present=Inspect();
            if(present.All(p=>p))return 0;
            if(!create)throw new InvalidDataException("H29 组合板缺少孔注。");
            var neighbors=ViewEnvelope.Others(views,views.Main);
            var fixedItems=views.All.SelectMany(PlateCoordinates.All).ToList();
            double w=0,h=0;
            ((ISheet)((IDrawingDoc)doc).GetCurrentSheet()).GetSize(ref w,ref h);
            var box=new ViewEnvelope(views.Main);
            var m=(double[])views.Main.ModelToViewTransform.ArrayData;
            int warnings=0;
            foreach(var hole in holes.Where((b,i)=>!present[i])){
                double x=m[9]+hole.X*.001*m[0]*m[12];
                double y=m[10]*1000+hole.Y*m[4]*m[12];
                double rail=y>=(box.Top+box.Bottom)/2?box.Top+20:box.Bottom-20;
                var note=BoreNotes.Add(doc,views.Main,hole,1,x,rail*.001);
                if(CalloutPlacement.TryPlace(doc,note,fixedItems,box.Box,w*1000,h*1000,gap,out var tries,zones,neighbors)
                    ==CalloutPlacement.Result.NeedsReview)warnings++;
                fixedItems.Add(note);
            }
            if(!Inspect().All(p=>p))throw new InvalidDataException("H29 新建后未能复核全部孔注。");
            return warnings;
        }
    }
}
