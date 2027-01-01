using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Validate an unrotated rectangular plate from its projected and solid edges.
    internal sealed class SlotDimensions {
        readonly IView view;
        readonly IEdge[] sides;
        internal readonly IEdge[] Holes;
        internal readonly BoreGeometry[] Bores=Array.Empty<BoreGeometry>();
        internal bool Stepped=>Bores.Any(b=>b.Size.Type!=BoreGeometry.Kind.Through);
        internal bool Rear=>Bores.Any(b=>b.Size.Face==BoreGeometry.Side.Rear);
        internal bool IsWindow=>outline.ArcCount==4;
        internal IEdge[] Locations(int axis)=>IsWindow?sides.Where(e=>Near(P(e.GetStartVertex())[axis],P(e.GetEndVertex())[axis])).Concat(Holes).ToArray():Ends.Concat(Holes).ToArray();
        internal bool Matches(IView source,IEdge[] rims)=>ReferenceEquals(source,view) && Holes.SequenceEqual(rims);
        readonly WindowContour outline;
        readonly WindowContour[] contours;
        readonly IEdge[][] rails;
        internal int Count=>contours.Length;
        internal readonly IEdge[] Ends,Datum,Far;
        static void Check(bool ok,string error){
            if(!ok)throw new InvalidDataException(error);
        }
        static double[] P(object vertex)=>(double[])((IVertex)vertex).GetPoint();
        static Point XY(double[] p)=>new Point(p[0]*1000,p[1]*1000);
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-8;
        internal static WindowContour.Edge Trim(IEdge edge){
            var crv=(ICurve)edge.GetCurve();
            var a=XY(P(edge.GetStartVertex()));var b=XY(P(edge.GetEndVertex()));
            if(crv.IsLine())return new WindowContour.Edge(a,b);
            Check(crv.IsCircle(),"S02 请核对非圆弧槽端。");
            var circle=(double[])crv.CircleParams;
            var center=XY(circle);
            var offset=a-center;
            var other=b-center;
            Check(Near(Math.Abs(circle[5]),1) && Near(offset.Dot(offset),other.Dot(other)),"W02 圆角不是正投影。");
            if(Math.Abs(offset.Dot(other))<1e-7 && offset.Dot(offset)>1e-6){
                var mid=center+(offset+other)*(1/Math.Sqrt(2));
                var hit=(double[])edge.GetClosestPointOn(mid.X*.001,mid.Y*.001,circle[2]);
                Check(hit!=null && Near(hit[0],mid.X*.001) && Near(hit[1],mid.Y*.001),"W03 圆角不是内窗四分之一圆。");
                return new WindowContour.Edge(a,b,center,Math.PI/2,mid);
            }
            Check(Near((a.X+b.X)/2,center.X) && Near((a.Y+b.Y)/2,center.Y),
                "S03 槽端并非正投影半圆。");
            // Test both possible midpoints against the bounded edge, not the
            // underlying periodic curve, whose parameter interval may wrap.
            var normal=new Point(-offset.Y,offset.X);
            var mids=new[]{center+normal,center-normal}.Where(q=>{
                var hit=(double[])edge.GetClosestPointOn(q.X*.001,q.Y*.001,circle[2]);
                return hit!=null && Near(hit[0],q.X*.001) && Near(hit[1],q.Y*.001);
            }).ToArray();
            Check(mids.Length==1,"S16 无法判定槽端方向。");
            return new WindowContour.Edge(a,b,center,Math.PI,mids[0]);
        }
        internal SlotDimensions(IView v,IEdge[] edges){
            view=v;
            var model=(IModelDoc2)v.ReferencedDocument;
            Check(model is IPartDoc && model.ConfigurationManager.ActiveConfiguration.Name==v.ReferencedConfiguration,
                "S04 活动配置与视图不符。");
            var bodies=(object[])((IPartDoc)model).GetBodies2(0,false);
            Check(bodies.Length==1,"S05 仅支持单实体。");
            var body=(IBody2)bodies[0];
            var pts=((object[])body.GetVertices()).Cast<IVertex>().Select(p=>P(p)).ToArray();
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            Holes=edges.Where(e=>e.GetStartVertex()==null && ((ICurve)e.GetCurve()).IsCircle()).ToArray();
            edges=edges.Except(Holes).ToArray();
            // Each closed slot adds four edges per rim, two planar and two round walls.
            // One rounded window has the same counts as two slots, but one connected rim.
            int innerEdges=edges.Length-4;
            int planes=faces.Count(f=>((ISurface)f.GetSurface()).IsPlane());
            bool composite=innerEdges==8 && planes>10;
            Check(innerEdges>=4 && innerEdges%4==0 && pts.Length==2*edges.Length &&
                (composite || (faces.Length==6+innerEdges+Holes.Length &&
                faces.Count(f=>((ISurface)f.GetSurface()).IsCylinder())==innerEdges/2+Holes.Length &&
                planes==6+innerEdges/2)),
                "S06 请复核盲槽、复合槽或其他特征。支持轴向通槽配普通孔或单个四圆角通窗配圆孔。");
            var lo=Enumerable.Range(0,3).Select(k=>pts.Min(p=>p[k])).ToArray();
            var hi=Enumerable.Range(0,3).Select(k=>pts.Max(p=>p[k])).ToArray();
            Check(pts.All(p=>Near(p[2],lo[2]) || Near(p[2],hi[2])) && edges.All(e=>e.GetStartVertex()!=null &&
                e.GetEndVertex()!=null && Near(P(e.GetStartVertex())[2],hi[2]) && Near(P(e.GetEndVertex())[2],hi[2])),
                "S07 槽底或可见面不确定。");
            IEdge Boundary(int k,double at){
                var matches=edges.Where(e=>((ICurve)e.GetCurve()).IsLine() && Near(P(e.GetStartVertex())[k],at)
                    && Near(P(e.GetEndVertex())[k],at) &&
                    Near(Math.Abs(P(e.GetStartVertex())[1-k]-P(e.GetEndVertex())[1-k]),hi[1-k]-lo[1-k])).ToArray();
                Check(matches.Length==1,"S08 外轮廓需完整矩形。");
                return matches[0];
            }
            Datum=new[]{Boundary(0,lo[0]),Boundary(1,lo[1])};
            Far=new[]{Boundary(0,hi[0]),Boundary(1,hi[1])};
            var inner=edges.Except(Datum).Except(Far).ToArray();
            var trims=inner.Select(Trim).ToArray();
            var loops=WindowContour.Split(trims);
            var profiles=loops.Select(ids=>ids.Select(i=>trims[i]).ToArray()).ToArray();
            contours=profiles.Select(t=>new WindowContour(t)).ToArray();
            outline=contours[0];
            Check((IsWindow && Count==1) || (!composite && contours.All(c=>c.ArcCount==2)),
                "S09 请确认开窗或轴向腰形通槽，多槽暂不支持沉孔。");
            rails=loops.Select(ids=>ids.Where(i=>trims[i].Sweep==0).Select(i=>inner[i]).ToArray()).ToArray();
            Ends=inner.Where(e=>((ICurve)e.GetCurve()).IsCircle()).ToArray();
            sides=inner.Except(Ends).ToArray();
            // Even one slot needs an independent lower rim. A translated exit
            // can have the same projected area and removed volume as the entry.
            var bottom=((object[])body.GetEdges()).Cast<IEdge>().Where(e=>e.GetStartVertex()!=null &&
                e.GetEndVertex()!=null && Near(P(e.GetStartVertex())[2],lo[2]) && Near(P(e.GetEndVertex())[2],lo[2]))
                .Select(Trim).ToArray();
            var top=trims.Concat(Datum.Concat(Far).Select(Trim)).ToArray();
            Check(WindowContour.MatchingRims(top,bottom),"W04 上下槽或窗边不一致。");
            Check(faces.All(f=>{
                var surface=(ISurface)f.GetSurface();
                if(surface.IsCylinder())return WindowContour.AxialCylinder(surface.CylinderParams as double[]);
                double z=Math.Abs(((double[])f.Normal)[2]);
                return Near(z,0)||Near(z,1);
            }),"W05 非直壁轮廓需人工确认。");
            var layers=profiles.Select(t=>new SlotProfile.Layer(0,(hi[2]-lo[2])*1000,t,hi[0]*1000)).ToArray();
            var layer=layers[0];
            var mass=(double[])body.GetMassProperties(1);
            double removed=((hi[0]-lo[0])*(hi[1]-lo[1])*(hi[2]-lo[2])-mass[3])*1e9;
            if(composite){
                Bores=BoreReader.Read(v,true);
                Holes=BoreReader.Openings(Holes,Bores);
                removed-=Bores.Sum(b=>b.Size.RemovedVolume(layer.High));
            }else if(Holes.Length>0){
                new ThroughHoles(v,Holes,this);
                foreach(var hole in Holes){
                    var c=(double[])((ICurve)hole.GetCurve()).CircleParams;
                    Check(Near(c[2],hi[2]) && Near(Math.Abs(c[5]),1),"S17 孔口方向不符。");
                    removed-=Math.PI*c[6]*c[6]*(hi[2]-lo[2])*1e9;
                }
            }
            removed-=layers.Skip(1).Sum(other=>other.Area)*layer.High;
            Check(new SlotProfile(layer.High,removed,layer).Type==SlotProfile.Kind.Through,"S10 槽未贯穿。");
        }
        SlotSpace Context(IModelDoc2 doc,double gap,SheetZones zones,out Mark[] fixedMarks,IDisplayDimension skip=null){
            var drawing=(IDrawingDoc)doc;
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            var neighbors=new List<Footprint>();
            var marks=new List<Mark>();
            var sheet=(IView)drawing.GetFirstView();
            bool found=false,skipped=false;
            var skipName=skip?.GetNameForSelection();
            Check(skip==null || !string.IsNullOrWhiteSpace(skipName),"S17 标注名称无法核对。");
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView()){
                bool own=v.Name==view.Name;
                if(own)found=true;
                else neighbors.Add(new ViewEnvelope(v).Box);
                foreach(var d in PlateCoordinates.All(v)){
                    if(own && skip!=null && d.GetNameForSelection()==skipName){
                        Check(!skipped,"S17 当前视图中有同名标注。");
                        skipped=true;
                        continue;
                    }
                    marks.Add(new Mark(d,DisplayReader.Read(d)));
                }
            }
            Check(found && (skip==null || skipped),"S17 找不到槽或开窗所属视图或标注。");
            fixedMarks=marks.ToArray();
            return new SlotSpace(w*1000,h*1000,gap,zones,neighbors.ToArray());
        }
        static bool Clear(Mark mark,SlotSpace space,Mark[] others,double gap,bool? vertical){
            return mark.Review.Count==0 && space.Fits(mark.Text,mark.Lines) &&
                others.All(m=>m.Review.Count==0 && !mark.TextHits(m,gap) &&
                    !mark.Crosses(m,gap) && !m.Crosses(mark,gap) &&
                    (!vertical.HasValue || (!mark.WidthLineHits(m,vertical.Value,gap) &&
                                            !mark.LeaderHitsDimension(m,gap))));
        }
        bool Radius(ISldWorks app,IModelDoc2 doc,bool create,double gap,SheetZones zones){
            IDisplayDimension prior=null;
            foreach(var d in PlateCoordinates.All(view)){
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=(ann.GetAttachedEntities3() as object[])?.OfType<IEdge>().ToArray()??Array.Empty<IEdge>();
                bool arc=Ends.Any(a=>refs.Any(e=>app.IsSame(e,a)==1));
                if(!arc){
                    Check(d.Type2!=(int)swDimensionType_e.swRadialDimension,"W06 已有半径关联不明确。");
                    Check(!sides.Any(s=>refs.Any(e=>app.IsSame(e,s)==1)) || d.Type2==1 || d.Type2==7 || d.Type2==8,
                        "W07 开窗已有独立尺寸，请人工复核。");
                    continue;
                }
                Check(prior==null && d.Type2==(int)swDimensionType_e.swRadialDimension && !ann.IsDangling() &&
                    !d.GetOverride() && Near(d.GetDimension2(0).SystemValue,outline.Radius*.001),"W08 圆角尺寸重复、失效或被覆盖。");
                var shot=DisplayReader.Read(d);
                var label=string.Concat(shot.Text.Select(t=>t.Text)).Replace(" ","");
                Check(shot.Issues.Count==0 && label=="4-R"+(outline.Radius).ToString("0.########",System.Globalization.CultureInfo.InvariantCulture)+"贯穿",
                    "W09 需核对四处等半径及贯穿说明。");
                prior=d;
            }
            if(prior!=null){
                var existingSpace=Context(doc,gap,zones,out var others,prior);
                Check(Clear(new Mark(prior,DisplayReader.Read(prior)),existingSpace,others,gap,null),
                    "W13 已有开窗圆角标注冲突或无法核对，请人工检查。");
                return false;
            }
            Check(create,"W10 缺少关联圆角半径。");
            var corner=Ends.OrderBy(e=>((double[])((ICurve)e.GetCurve()).CircleParams)[0])
                .ThenByDescending(e=>((double[])((ICurve)e.GetCurve()).CircleParams)[1]).First();
            var math=(IMathUtility)app.GetMathUtility();
            var point=(IMathPoint)math.CreatePoint(new[]{(outline.Left+outline.Right)*.0005,(outline.Bottom+outline.Top)*.0005,0.0});
            var pos=(double[])((IMathPoint)point.MultiplyTransform(view.ModelToViewTransform)).ArrayData;
            var space=Context(doc,gap,zones,out var fixedMarks);
            IDisplayDimension dim;
            doc.ClearSelection2(true);
            try{
                Check(view.SelectEntity(corner,false),"W11 圆角选择失败。");
                dim=(IDisplayDimension)doc.AddRadialDimension2(pos[0],pos[1],0);
                Check(dim!=null,"W12 原生半径创建失败。");
                dim.ArcExtensionLineOrOppositeSide=false;
                int prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                dim.SetText(prefix,"4-"+dim.GetText(prefix));
                dim.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
                dim.SetBrokenLeader2(false,(int)swDisplayDimensionLeaderText_e.swBrokenLeaderHorizontalText);
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            // Keep the text in the straight-sided band. Re-read native leader
            // geometry after each move, since the solver can reroute it.
            var center=new Point(pos[0]*1000,pos[1]*1000);
            double w=(outline.Right-outline.Left)*view.ScaleDecimal;
            double h=(outline.Top-outline.Bottom-2*outline.Radius)*view.ScaleDecimal;
            var annNew=(IAnnotation)dim.GetAnnotation();
            foreach(int offset in new[]{0,8,-8,4,-4,12,-12,16,-16}){
                if(Math.Abs(offset)>=h/2)continue;
                if(offset!=0){
                    if(!annNew.SetPosition2(pos[0],pos[1]+offset*.001,0))continue;
                    doc.ForceRebuild3(false);
                }
                var mark=new Mark(DisplayReader.Read(dim));
                if(mark.Text.All(t=>t.Inside(center,w,h,gap)) && Clear(mark,space,fixedMarks,gap,null)){
                    Radius(app,doc,false,gap,zones);
                    return true;
                }
            }
            throw new InvalidDataException("W13 窗内圆角文字与尺寸线无法避让，请人工调整。");
        }
        internal bool Width(ISldWorks app,IModelDoc2 doc,bool create,double gap=0){
            return ApplyWidths(app,doc,create,gap)>0;
        }
        internal int ApplyWidths(ISldWorks app,IModelDoc2 doc,bool create,double gap,SheetZones zones=null){
            if(IsWindow)return Radius(app,doc,create,gap,zones)?1:0;
            int added=0;
            for(int i=0;i<Count;i++)
                if(OneWidth(app,doc,create,contours[i],rails[i],gap,zones))added++;
            return added;
        }
        bool OneWidth(ISldWorks app,IModelDoc2 doc,bool create,WindowContour shape,IEdge[] pair,double gap,SheetZones zones){
            var horizontal=shape.Right-shape.Left>shape.Top-shape.Bottom;
            var width=shape.Radius*.002;
            bool found=false;
            var existing=PlateCoordinates.All(view).ToArray();
            IDisplayDimension current=null;
            foreach(var d in existing){
                var ann=(IAnnotation)d.GetAnnotation();
                var refs=ann.GetAttachedEntities3() as object[];
                var n=pair.Count(s=>refs!=null && refs.OfType<IEdge>().Any(e=>app.IsSame(s,e)==1));
                if(n==0)continue;
                Check(n==2 && !found && !ann.IsDangling() && !d.GetOverride() && Near(d.GetDimension2(0).SystemValue,width),
                    "S11 槽边已有尺寸，请核对重复或失效标注。");
                var text=DisplayReader.Read(d);
                Check(text.Issues.Count==0 && string.Concat(text.Text.Select(t=>t.Text)).Replace(" ","")==
                    (width*1000).ToString("0.########",System.Globalization.CultureInfo.InvariantCulture)+"贯穿","S12 槽宽缺少贯穿说明。");
                current=d;found=true;
            }
            var space=Context(doc,gap,zones,out var fixedMarks,current);
            if(found){
                var mark=new Mark(current,DisplayReader.Read(current));
                Check(Clear(mark,space,fixedMarks,gap,horizontal),"S16 已有槽宽标注冲突或无法核对，请人工检查。");
                return false;
            }
            Check(create,"S13 未找到关联槽宽。");
            var bounds=new ViewEnvelope(view);
            var math=(IMathUtility)app.GetMathUtility();
            var center=(IMathPoint)math.CreatePoint(new[]{(shape.Left+shape.Right)*.0005,(shape.Top+shape.Bottom)*.0005,0.0});
            var at=(double[])((IMathPoint)center.MultiplyTransform(view.ModelToViewTransform)).ArrayData;
            int axis=horizontal?0:1;
            double low=(horizontal?bounds.Left-24:bounds.Bottom-10)-at[axis]*1000;
            double high=(horizontal?bounds.Right+24:bounds.Top+10)-at[axis]*1000;
            var offsets=shape.WidthOffsets(contours,view.ScaleDecimal,low,high,gap);
            Check(offsets.Length>0,"S17 并排槽宽无法避让，请增加首尾槽之间的图面空间。");
            double first=at[axis]+offsets[0]*.001;
            doc.ClearSelection2(true);
            try{
                Check(view.SelectEntity(pair[0],false) && view.SelectEntity(pair[1],true),"S14 槽边选择失败。");
                var d=current=(IDisplayDimension)(horizontal?doc.AddVerticalDimension2(first,at[1],0):
                    doc.AddHorizontalDimension2(at[0],first,0));
                Check(d!=null && Near(d.GetDimension2(0).SystemValue,width),"S15 槽宽尺寸无效。");
                d.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            var anchor=(IAnnotation)current.GetAnnotation();
            var origin=(double[])anchor.GetPosition();
            bool clear=false;
            foreach(double offset in offsets){
                double delta=(offset-offsets[0])*.001;
                if(delta!=0){
                    if(!anchor.SetPosition2(origin[0]+(horizontal?delta:0),origin[1]+(horizontal?0:delta),origin[2]))continue;
                    doc.ForceRebuild3(false);
                }
                var mark=new Mark(current,DisplayReader.Read(current));
                if(Clear(mark,space,fixedMarks,gap,horizontal)){
                    clear=true;break;
                }
            }
            Check(clear,Count==1?"S17 槽宽无法避让，请调整视图或保留区。":"S17 并排槽宽无法避让，请人工调整尺寸或增加视图外侧空间。");
            OneWidth(app,doc,false,shape,pair,gap,zones);
            return true;
        }
    }
}
