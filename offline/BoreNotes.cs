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
        internal static void Verify(IView view){
            var body=Body(view);
            var notes=PlateCoordinates.All(view).Where(d=>d.IsHoleCallout()).ToList();
            foreach(var group in BoreReader.Read(view).GroupBy(b=>b.Size)){
                var z=FaceZ(body,group.Key);
                var found=notes.Where(n=>Label(n)==Expected(group.Key,group.Count())).ToArray();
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
