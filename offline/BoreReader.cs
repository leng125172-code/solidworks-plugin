using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    internal static class BoreReader {
        static void Require(bool ok,string error){
            if(!ok)throw new InvalidDataException(error);
        }
        internal static BoreGeometry[] Read(IView view){
            var matrix=(double[])view.ModelToViewTransform.ArrayData;
            Require(matrix[9]>0 && new[]{0,4,8}.All(i=>Math.Abs(matrix[i]-1)<1e-9),
                "B02 仅可从未旋转的正视图判断加工面。");
            var doc=(IModelDoc2)view.ReferencedDocument;
            Require(doc is IPartDoc && doc.ConfigurationManager.ActiveConfiguration.Name==view.ReferencedConfiguration,
                "B03 请先解析当前零件配置。");
            var bodies=(object[])((IPartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody,false);
            Require(bodies!=null && bodies.Length==1,"B04 仅支持单实体板。");
            var body=(IBody2)bodies[0];
            var corners=((object[])body.GetVertices()).Cast<IVertex>()
                .Select(v=>((double[])v.GetPoint()).Select(Mm).ToArray()).ToArray();
            Require(corners.Length==8 && Enumerable.Range(0,3).All(k=>corners.Select(p=>p[k]).Distinct().Count()==2),
                "B05 仅支持矩形外轮廓。");
            double lo=corners.Min(p=>p[2]),hi=corners.Max(p=>p[2]);
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            var cylinders=faces.Where(f=>((ISurface)f.GetSurface()).IsCylinder()).ToArray();
            var planes=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane()).ToArray();
            Require(planes.Length+cylinders.Length==faces.Length,"B06 存在锥面或曲面，需人工核对。");
            var walls=cylinders.Select(f=>{
                var edges=((object[])f.GetEdges()).Cast<IEdge>().ToArray();
                Require(edges.Length==2 && edges.All(e=>e.GetStartVertex()==null && ((ICurve)e.GetCurve()).IsCircle()),
                    "B07 孔壁并非两个完整圆边。");
                var rings=edges.Select(e=>(double[])((ICurve)e.GetCurve()).CircleParams).ToArray();
                var a=rings[0];var b=rings[1];
                Require(rings.All(c=>Math.Abs(Math.Abs(c[5])-1)<1e-8) &&
                    new[]{0,1,6}.All(k=>Mm(a[k])==Mm(b[k])),"B08 非同轴圆柱孔。");
                return new Wall(Mm(a[0]),Mm(a[1]),Mm(2*a[6]),Mm(a[2]),Mm(b[2]));
            });
            var bores=Classify(lo,hi,walls);
            Require(planes.Length==6+bores.Count(b=>b.Size.Type!=Kind.Through),"B09 台阶面或孔底数量不符。");
            return bores;
        }
    }
}
