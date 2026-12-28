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
        internal static IEdge[] Openings(IEdge[] visible,BoreGeometry[] bores,
            BoreGeometry[] targets=null,IBody2 body=null){
            double[] Circle(IEdge e)=>(double[])((ICurve)e.GetCurve()).CircleParams;
            bool Matches(IEdge e,BoreGeometry b){
                var c=Circle(e);
                var d=Mm(2*c[6]);
                return Mm(c[0])==b.X && Mm(c[1])==b.Y && b.Size.HasDiameter(d);
            }
            Require(visible.All(e=>bores.Any(b=>Matches(e,b))),"B20 可见边与模型孔位不一致。");
            return (targets??bores).Select(b=>{
                if(body!=null && (b.Size.Type==Kind.Blind || b.Size.Type==Kind.Shoulder)){
                    double z=BoreNotes.FaceZ(body,b.Size);
                    var openings=visible.Where(e=>BoreNotes.IsOpening(e,b,z)).ToArray();
                    Require(openings.Length==1,"B19 盲孔加工面孔口不唯一或不可见，请核对视图方向。");
                    return openings[0];
                }
                var rim=visible.Where(e=>Matches(e,b)).OrderByDescending(e=>Circle(e)[6]).FirstOrDefault();
                Require(rim!=null,"B19 孔位不可见，请核对背视图。");
                return rim;
            }).ToArray();
        }
        internal static BoreGeometry[] Read(IView view,bool window=false){
            var matrix=(double[])view.ModelToViewTransform.ArrayData;
            Require(matrix[9]>0 && new[]{0,4,8}.All(i=>Math.Abs(matrix[i]-1)<1e-9),
                "B02 仅可从未旋转的正视图判断加工面。");
            var doc=(IModelDoc2)view.ReferencedDocument;
            Require(doc is IPartDoc && doc.ConfigurationManager.ActiveConfiguration.Name==view.ReferencedConfiguration,
                "B03 请先解析当前零件配置。");
            var bodies=(object[])((IPartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody,false);
            Require(bodies!=null && bodies.Length==1,"B04 仅支持单实体板。");
            var body=(IBody2)bodies[0];
            return ReadProfiles(body,window).Select(h=>ForCallout(h,!window)).ToArray();
        }
        internal static AxialProfiles[] ReadProfiles(IBody2 body,bool window=false){
            var corners=((object[])body.GetVertices()).Cast<IVertex>()
                .Select(v=>((double[])v.GetPoint()).Select(Mm).ToArray()).ToArray();
            Require(corners.Length>=8,"B05 缺少板件角点。");
            double lo=corners.Min(p=>p[2]),hi=corners.Max(p=>p[2]);
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            var cylinders=faces.Where(f=>((ISurface)f.GetSurface()).IsCylinder()).ToArray();
            var cones=faces.Where(f=>((ISurface)f.GetSurface()).IsCone()).ToArray();
            var planes=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane()).ToArray();
            Require(planes.Length+cylinders.Length+cones.Length==faces.Length,"B06 存在其他曲面，需人工核对。");
            var rims=cylinders.Select(f=>((object[])f.GetEdges()).Cast<IEdge>().ToArray()).ToArray();
            // SlotDimensions checks the two matching rounded contours before this call.
            var arcs=rims.Where(es=>es.Length==4 && es.All(e=>e.GetStartVertex()!=null) &&
                es.Count(e=>((ICurve)e.GetCurve()).IsCircle())==2 &&
                es.Count(e=>((ICurve)e.GetCurve()).IsLine())==2).ToArray();
            Require(arcs.Length==(window?4:0),"B21 窗壁圆弧数量不符。");
            AxialProfiles.Wall ReadWall(IEdge[] edges,bool cone){
                Require(edges.Length==2 && edges.All(e=>e.GetStartVertex()==null && ((ICurve)e.GetCurve()).IsCircle()),
                    "B07 孔壁缺少完整圆边，请核对钻尖或相交结构。");
                var rings=edges.Select(e=>{
                    var c=(double[])((ICurve)e.GetCurve()).CircleParams;
                    Require(Math.Abs(Math.Abs(c[5])-1)<1e-8,"B08 非轴向孔壁。");
                    return new AxialProfiles.Ring(Mm(c[0]),Mm(c[1]),Mm(c[2]),Mm(2*c[6]));
                }).ToArray();
                Require((rings[0].Diameter!=rings[1].Diameter)==cone,"B08 孔壁直径与曲面不符。");
                return new AxialProfiles.Wall(rings[0],rings[1]);
            }
            AxialProfiles.Wall Cone(IFace2 f){
                var edges=((object[])f.GetEdges()).Cast<IEdge>().ToArray();
                if(edges.Length!=1 || window)return ReadWall(edges,true);
                var curve=(ICurve)edges[0].GetCurve();
                Require(edges[0].GetStartVertex()==null && curve!=null && curve.IsCircle(),
                    "H30 不能确认完整钻尖圆边。");
                var c=(double[])curve.CircleParams;
                Require(Math.Abs(Math.Abs(c[5])-1)<1e-8,"H30 非轴向钻尖。");
                double[] Closest(double z)=>(f.GetClosestPointOn(c[0],c[1],z*.001) as double[])?.Take(3).Select(Mm).ToArray();
                var rim=new AxialProfiles.Ring(Mm(c[0]),Mm(c[1]),Mm(c[2]),Mm(2*c[6]));
                return AxialProfiles.DrillTip(rim,lo,hi,f.GetArea()*1e6,Closest(lo),Closest(hi));
            }
            var walls=rims.Except(arcs).Select(es=>ReadWall(es,false)).Concat(cones.Select(Cone)).ToArray();
            // Some kernels expose an apex vertex. No unrelated internal
            // vertex may be discarded to satisfy the eight-corner test.
            var stock=corners.Where(p=>!walls.Any(w=>w.B.Diameter==0 && p[0]==w.B.X &&
                p[1]==w.B.Y && p[2]==w.B.Z)).ToArray();
            Require(window?stock.Length==24:stock.Length==8 && stock.Select(p=>(p[0],p[1],p[2])).Distinct().Count()==8 &&
                Enumerable.Range(0,3).All(k=>stock.Select(p=>p[k]).Distinct().Count()==2),"B05 仅支持矩形外轮廓。");
            double? removed=null;
            if(!window){
                double Span(int i)=>corners.Max(p=>p[i])-corners.Min(p=>p[i]);
                var mass=(double[])body.GetMassProperties(1);
                Require(mass!=null && mass.Length>3 && mass[3]>0,"H23 不能确定实体体积。");
                removed=Span(0)*Span(1)*Span(2)-mass[3]*1e9;
            }
            var profiles=AxialProfiles.Classify(hi,lo,walls,removed);
            int shoulders=profiles.Sum(h=>{
                var p=h.Profile;
                var chain=p.Walls;
                return (p.Through || p.TipAngle>0?0:1)+Enumerable.Range(1,chain.Length-1)
                    .Count(i=>chain[i-1].B!=chain[i].A);
            });
            Require(planes.Length==(window?10:6)+shoulders,"B09 台阶面或孔底数量不符。");
            // Keep the original entity enumeration order for existing coordinates.
            var bySite=profiles.ToDictionary(h=>(h.X,h.Y));
            return walls.Select(w=>(w.A.X,w.A.Y)).Distinct().Select(k=>bySite[k]).ToArray();
        }
    }
}
