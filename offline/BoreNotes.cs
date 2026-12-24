using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    internal static class BoreNotes {
        static string Num(double n)=>n.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture);
        static string Expected(Spec s,int count){
            var side=s.Face==Side.Rear?"反面":"";
            var label=(count>1?count+"X":"")+(s.Type==Kind.Blind?side:"")+"<MOD-DIAM>"+Num(s.Pilot);
            if(s.Type==Kind.Blind)return label+"<HOLE-DEPTH>"+Num(s.Depth);
            label+="贯穿";
            if(s.Type==Kind.Counterbore)label+=side+"<HOLE-SPOT><MOD-DIAM>"+Num(s.Outer)+"<HOLE-DEPTH>"+Num(s.Depth);
            return label;
        }
        internal static string Label(IDisplayDimension d){
            var shot=DisplayReader.Read(d);
            if(!d.IsHoleCallout() || shot.Issues.Any() || ((IAnnotation)d.GetAnnotation()).IsDangling())
                throw new InvalidDataException("B10 孔注读取失败或关联悬空。");
            return String.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","").ToUpperInvariant();
        }
        static bool IsOpening(IEdge edge,BoreGeometry bore,double faceZ){
            var curve=(ICurve)edge.GetCurve();
            if(!curve.IsCircle() || edge.GetStartVertex()!=null)return false;
            var c=(double[])curve.CircleParams;
            var s=bore.Size;
            return Mm(c[0])==bore.X && Mm(c[1])==bore.Y && Mm(c[2])==faceZ &&
                Mm(c[6]*2)==(s.Type==Kind.Counterbore?s.Outer:s.Pilot);
        }
        static IBody2 Body(IView view)=>(IBody2)((object[])((IPartDoc)view.ReferencedDocument).GetBodies2(0,false))[0];
        static double FaceZ(IBody2 body,Spec s){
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
            if(qty.Length>0 && bore.Size.Type==Kind.Counterbore){
                int above=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
                var definition=note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                if(String.IsNullOrEmpty(definition))throw new InvalidDataException("B13 缺少上行孔注定义。");
                note.SetText(above,qty+definition);
                qty="";
            }
            var prefix=qty+(bore.Size.Face==Side.Rear?"反面 ":"");
            if(prefix.Length>0){
                var slot=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                note.SetText(slot,prefix+note.GetText(slot));
            }
            doc.ForceRebuild3(false);

            return note;
        }
        internal static int Fill(IModelDoc2 doc,IView view,double[] bounds,double w,double h,double gap){
            var groups=BoreReader.Read(view).GroupBy(b=>b.Size).ToArray();
            Verify(view,false);
            var existing=PlateCoordinates.All(view);
            if(existing.Any(d=>!d.IsHoleCallout() && d.Type2==(int)swDimensionType_e.swDiameterDimension))
                throw new InvalidDataException("B17 已有直径标注，请核对后手动补充孔注。");
            var layout=new PlateViews((IDrawingDoc)doc);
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
                if(existing.Any(d=>d.IsHoleCallout() && Label(d)==Expected(group.Key,group.Count())))continue;
                var b=group.OrderBy(q=>q.X).ThenByDescending(q=>q.Y).First();
                var px=x+(b.X*.001-midX)*scale;
                var py=y+(b.Y*.001-midY)*scale;
                // Keep the lower and right ordinate rails clear of note text.
                var left=px<x;
                var above=py>=y;
                var cx=x+(left?-1:1)*(rx+.045);
                var cy=y+(above?1:-1)*(ry+.016);
                if(b.Size.Face==Side.Rear){cx=px+(left?-.016:.016);cy=y+ry+(scale>1.5 ? .026 : .038);}
                var note=Add(doc,view,b,group.Count(),cx,cy);
                if(CalloutPlacement.TryPlace(doc,note,fixedItems,outline,w*1000,h*1000,gap,out var tries)==CalloutPlacement.Result.NeedsReview)
                    throw new InvalidDataException("B18 孔注空间不足，请核对孔中心 X="+Num(b.X)+" Y="+Num(b.Y)+" mm。");
                fixedItems.Add(note);
                added++;
            }
            Verify(view);
            return added;
        }
        internal static void Verify(IView view,bool complete=true){
            var body=Body(view);
            var notes=PlateCoordinates.All(view).Where(d=>d.IsHoleCallout()).ToList();
            foreach(var group in BoreReader.Read(view).GroupBy(b=>b.Size)){
                var z=FaceZ(body,group.Key);
                var found=notes.Where(n=>Label(n)==Expected(group.Key,group.Count())).ToArray();
                if(!complete && found.Length==0)continue;
                if(found.Length!=1)throw new InvalidDataException("B14 孔注与孔型或数量不匹配。");
                var targets=((IAnnotation)found[0].GetAnnotation()).GetAttachedEntities3() as object[];
                if(targets==null || !targets.OfType<IEdge>().Any(e=>group.Any(b=>IsOpening(e,b,z))))
                    throw new InvalidDataException("B15 孔注未关联到正确加工面的孔口。");
                notes.Remove(found[0]);
            }
            if(notes.Count>0)throw new InvalidDataException("B16 孔注重复或无匹配。");
        }
    }
}
