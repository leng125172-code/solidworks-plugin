using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Plain through holes only. Thread intent still requires operator confirmation.
    internal sealed class ThroughHoles {
        const double Tolerance=1e-8;
        readonly IEdge[] holes;
        readonly IView view;

        static double[] Circle(IEdge e)=>(double[])((ICurve)e.GetCurve()).CircleParams;
        static bool Near(double a,double b)=>Math.Abs(a-b)<Tolerance;
        // Model and drawing edges can have different COM identities. Match
        // only a complete circle at the same XYZ with the same normal axis.
        static bool SameRim(IEdge a,IEdge b){
            if(!((ICurve)a.GetCurve()).IsCircle() || a.GetStartVertex()!=null)return false;
            var c=Circle(a);var d=Circle(b);
            return Near(c[0],d[0]) && Near(c[1],d[1]) && Near(c[2],d[2]) &&
                Near(Math.Abs(c[5]),1) && Near(c[6],d[6]);
        }
        static void Require(bool ok,string message){
            if(!ok)throw new InvalidDataException(message);
        }
        internal ThroughHoles(IView source,IEdge[] visible,SlotDimensions slot=null){
            view=source;holes=visible;
            var doc=(IModelDoc2)view.ReferencedDocument;
            Require(doc.ConfigurationManager.ActiveConfiguration.Name==view.ReferencedConfiguration,
                "H01 请先激活工程图引用的零件配置。");
            var bodies=(object[])((IPartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody,false);
            Require(bodies!=null && bodies.Length==1,"H02 仅支持单实体板件。");
            var solid=(IBody2)bodies[0];
            var corners=((object[])solid.GetVertices()).Cast<IVertex>().Select(p=>((double[])p.GetPoint())[2]).ToArray();
            var faces=((object[])solid.GetFaces()).Cast<IFace2>().ToList();
            var walls=faces.Where(f=>((ISurface)f.GetSurface()).IsCylinder()).ToList();
            if(slot!=null){
                Require(slot.Matches(source,visible),"H16 孔槽组合与视图不一致。");
                walls=walls.Where(f=>((object[])f.GetEdges()).Cast<IEdge>().All(e=>e.GetStartVertex()==null)).ToList();
                Require(walls.Count==holes.Length,"H17 孔壁数不符。");
            }else Require(corners.Length==8 && corners.Max()-corners.Min()>Tolerance &&
                faces.Count==6+holes.Length && walls.Count==holes.Length &&
                faces.Count(f=>((ISurface)f.GetSurface()).IsPlane())==6,
                "H03 存在阶梯、沉孔、盲孔或额外特征，不能按普通通孔合并。");
            foreach(var edge in holes){
                var c=Circle(edge);
                var wall=walls.SingleOrDefault(f=>((object[])f.GetEdges()).OfType<IEdge>().Any(e=>SameRim(e,edge)));
                Require(wall!=null,"H04 可见圆与实体孔壁不一致。");
                walls.Remove(wall);
                var rims=((object[])wall.GetEdges()).Cast<IEdge>().ToList();
                Require(rims.Count==2 && rims.All(e=>((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()==null),
                    "H05 "+rims.Count+" 孔壁边界异常，需手工核对。");
                var ends=rims.Select(Circle).ToList();
                Require(ends.All(r=>Near(r[0],c[0]) && Near(r[1],c[1]) && Near(r[6],c[6]) && Near(Math.Abs(r[5]),1)) &&
                    Near(ends.Min(r=>r[2]),corners.Min()) && Near(ends.Max(r=>r[2]),corners.Max()),
                    "H06 孔壁未贯穿板厚。");
            }
        }

        static string VisibleText(IDisplayDimension d){
            var shot=DisplayReader.Read(d);
            Require(shot.Issues.Count==0,"H07 孔注显示不完整。");
            return BoreGeometry.PlainThroughText(String.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","").ToUpperInvariant());
        }
        static string Expected(double diameter,int quantity){
            var mm=(diameter*1000).ToString("0.########",System.Globalization.CultureInfo.InvariantCulture);
            return (quantity==1?"":quantity+"X")+"<MOD-DIAM>"+mm+"贯穿";
        }
        // Re-evaluate all groups from model edges before export. Wrong counts,
        // unknown formats, detached annotations and repeated labels block export.
        internal void Verify(bool complete){
            var notes=PlateCoordinates.All(view).Where(d=>d.IsHoleCallout()).ToList();
            foreach(var group in holes.GroupBy(e=>Math.Round(Circle(e)[6],10))){
                var diameter=2*group.Key;
                var matching=notes.Where(d=>Near(d.GetDimension2(0).SystemValue,diameter)).ToArray();
                if(!complete && matching.Length==0)continue;
                Require(matching.Length==1,"H08 存在漏标或重复的通孔标注。");
                var d0=matching[0];
                var ann=(IAnnotation)d0.GetAnnotation();
                var targets=ann.GetAttachedEntities3() as object[];
                Require(!d0.GetOverride() && !d0.ShowParenthesis && !ann.IsDangling() &&
                    targets!=null && targets.Length==1 && targets[0] is IEdge rim && group.Any(e=>SameRim(rim,e)),
                    "H09 "+(targets==null?"null":String.Join(",",targets.Select(t=>t is IEdge?"edge":"other")))+" 孔注与对应孔边的关联无法确认。");
                // Report stale quantities before checking the callout definition, which also embeds the count.
                var shown=VisibleText(d0);
                if(shown!=Expected(diameter,group.Count())){
                    var code=System.Text.RegularExpressions.Regex.IsMatch(shown,@"\A(?:[1-9][0-9]*X)?<MOD-DIAM>[0-9]+(?:\.[0-9]+)?贯穿\z")?
                        shown.Replace("<MOD-DIAM>","Ø"):"格式不符";
                    throw new InvalidDataException($"H10 实际孔注为 {code}，请核对直径 {diameter*1000} mm 的 {group.Count()} 个孔。");
                }
                var plain=new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,BoreGeometry.Mm(diameter),0,0);
                var upper=d0.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                var lower=d0.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                Require(BoreGeometry.ValidDefinition(plain,upper,lower) ||
                    BoreNotes.ReadCut(d0,(IEdge)targets[0],upper,lower).Matches(plain,group.Count(),BoreNotes.Label(d0),upper,lower),
                    "H41 通孔直径或贯穿状态未保留原生变量。");
                notes.Remove(d0);
            }
            Require(notes.Count==0,"H11 存在无法匹配的孔注。");
        }

        internal int Fill(IModelDoc2 doc,double[] bounds,double width,double height,double gap,SheetZones zones=null,bool compact=false){
            Verify(false);
            var layout=new PlateViews((IDrawingDoc)doc);
            var neighbors=ViewEnvelope.Others(layout,view);
            var existing=PlateCoordinates.All(view);
            var fixedItems=layout.All.SelectMany(PlateCoordinates.All).ToList();
            Require(!fixedItems.Any(d=>!d.IsHoleCallout() && d.Type2==(int)swDimensionType_e.swDiameterDimension),
                "H12 已有直径尺寸，请核对后手动补充孔注。");
            var groups=holes.GroupBy(e=>Math.Round(Circle(e)[6],10)).OrderByDescending(g=>g.Key).ToList();
            var x=(bounds[0]+bounds[2])/2;
            var y=(bounds[1]+bounds[3])/2;
            var outline=new Footprint(new Point(x*1000,y*1000),(bounds[2]-bounds[0])*1000,(bounds[3]-bounds[1])*1000,0);
            int added=0,singles=0,sets=0;
            foreach(var group in groups){
                if(existing.Any(d=>d.IsHoleCallout() && Near(d.GetDimension2(0).SystemValue,group.Key*2)))continue;
                var edge=group.OrderBy(e=>Circle(e)[0]).ThenBy(e=>Circle(e)[1]).First();
                IDisplayDimension note;
                doc.ClearSelection2(true);
                try {
                    Require(view.SelectEntity(edge,false),"H13 无法定位孔边。");
                    // Start distinct diameters on separate rows. Keep all seeds
                    // in the original search area and recheck after rebuilding.
                    int row=group.Count()==1?singles++:sets++;
                    double offset=(group.Count()==1?.027:-.015)-CalloutSearch.RowOffsetMm(row)*.001;
                    note=(IDisplayDimension)((IDrawingDoc)doc).AddHoleCallout2(bounds[0]-(compact?.018:.030),y+offset,0);
                    Require(note!=null && note.IsHoleCallout(),"H14 无法创建原生孔注。");
                } finally {doc.ClearSelection2(true);}
                doc.ForceRebuild3(false);
                if(group.Count()>1 && VisibleText(note)==Expected(group.Key*2,1)){
                    int prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                    note.SetText(prefix,group.Count()+" x "+note.GetText(prefix));
                    doc.ForceRebuild3(false);
                }
                Require(CalloutPlacement.TryPlace(doc,note,fixedItems,outline,width*1000,height*1000,gap,out var tries,zones,neighbors,separateRows:true)
                    !=CalloutPlacement.Result.NeedsReview,"H15 无法避让孔注，请先调整视图空白。");
                fixedItems.Add(note);
                added++;
            }
            Verify(true);
            return added;
        }
    }
}
