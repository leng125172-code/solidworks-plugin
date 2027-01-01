using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // All coordinates of the returned layers are local to the stock minimum.
    // Operations2 consumes BOTH operands. Never supply the referenced document body.
    internal static class LayeredReader {
        static void Need(bool ok,string detail){
            if(!ok)throw new InvalidDataException("G50 "+detail);
        }
        static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        static double[] Pos(object vertex)=> (double[])((IVertex)vertex).GetPoint();
        static IEdge[] Edges(IFace2 f)=>((object[])f.GetEdges()).Cast<IEdge>().ToArray();
        static IFace2[] Faces(IBody2 b)=>((object[])b.GetFaces()).Cast<IFace2>().ToArray();
        static double Volume(IBody2 body){
            var mass=(double[])body.GetMassProperties(1);
            Need(mass!=null && mass.Length>=4 && mass[3]>0,"切除体体积不可读。");
            return mass[3]*1e9;
        }
        internal static double[] Bounds(IBody2 body,int sign){
            return Enumerable.Range(0,3).Select(i=>{
                double x=0,y=0,z=0;
                Need(body.GetExtremePoint(i==0?sign:0,i==1?sign:0,i==2?sign:0,out x,out y,out z),"缺少板件边界。");
                return new[]{x,y,z}[i];
            }).ToArray();
        }
        static bool Horizontal(IFace2 f)=>((ISurface)f.GetSurface()).IsPlane() && Near(Math.Abs(((double[])f.Normal)[2]),1);

        // Inspect each entrance separately. A single ordinary rounded through
        // window keeps its ordinary workflow unless a hole needs axial sections.
        // The temporary stock difference below proves depth and wall geometry.
        static bool WindowCandidate(IFace2[] faces,IFace2[] round,double[] min,double[] max,bool scheduled,out bool roundOpening,ArcSlotRoute arcSlots){
            double bottom=min[2],top=max[2];
            bool notch=false;
            var openings=new WindowEntrances();
            foreach(var face in faces.Where(Horizontal)){
                if(!(face.GetLoops() is object[] loops))continue;
                foreach(var loop in loops.Cast<ILoop2>()){
                    if(!(loop.GetEdges() is object[] raw) || raw.Length==0)continue;
                    var edges=raw.Cast<IEdge>().ToArray();
                    var curves=edges.Select(e=>(ICurve)e.GetCurve()).ToArray();
                    // A blind floor has an outer loop, a shoulder may have both.
                    if(edges.Length==1 && edges[0].GetStartVertex()==null && curves[0].IsCircle()){
                        openings.ObserveRing(((double[])curves[0].CircleParams)[2],bottom,top,!loop.IsOuter());
                        continue;
                    }
                    if(loop.IsOuter()){
                        // A through U cut appears on the outer loops only.
                        // Blind floors are not stock entrance planes.
                        if(!notch && curves.Any(c=>c.IsCircle()) &&
                            edges.All(e=>e.GetStartVertex()!=null && e.GetEndVertex()!=null)){
                            double plane=Pos(edges[0].GetStartVertex())[2];
                            if(Math.Abs(plane-bottom)<1e-9 || Math.Abs(plane-top)<1e-9){
                                Point Local(double[] p)=>new Point((p[0]-min[0])*1000,(p[1]-min[1])*1000);
                                Point A(IEdge e)=>Local(Pos(e.GetStartVertex()));
                                Point B(IEdge e)=>Local(Pos(e.GetEndVertex()));
                                var railsAtEdge=edges.Where((e,i)=>curves[i].IsLine()).Select(e=>new Edge(A(e),B(e))).ToArray();
                                var arcs=edges.Where((e,i)=>curves[i].IsCircle())
                                    .Select(e=>(edge:e,data:(double[])((ICurve)e.GetCurve()).CircleParams))
                                    .Where(x=>x.data!=null && x.data.Length>=7 && WindowContour.AxialCylinder(x.data)).ToArray();
                                notch=arcs.Any(cap=>{
                                    var c=Local(cap.data);
                                    var r=cap.data[6]*1000;
                                    return EdgeNotch.FromRim((max[0]-min[0])*1000,(max[1]-min[1])*1000,railsAtEdge,c,r,
                                        ()=>arcs.Where(x=>{
                                            var d=Local(x.data)-c;
                                            return d.Dot(d)<1e-12 && Near(x.data[6]*1000,r);
                                        }).Select(x=>ArcSlotReader.Segment(x.edge,Pos(x.edge.GetStartVertex()),
                                            Pos(x.edge.GetEndVertex()),x.data,min)).ToArray());
                                });
                            }
                        }
                        continue;
                    }
                    if(curves.Any(c=>!c.IsCircle() && !c.IsLine()))continue;
                    if(edges.Any(e=>e.GetStartVertex()==null))continue;
                    double z=Pos(edges[0].GetStartVertex())[2];
                    bool back=Math.Abs(z-bottom)<1e-9;
                    if(!back && Math.Abs(z-top)>=1e-9)continue;
                    var radii=curves.Where(c=>c.IsCircle()).Select(c=>((double[])c.CircleParams)[6]*1000).ToArray();
                    int lines=curves.Length-radii.Length;
                    if(lines==0 && curves.Length>=4 && edges.All(e=>e.GetEndVertex()!=null))
                        ArcSlotReader.Observe(arcSlots,back,curves,min);
                    openings.Observe(back,lines,radii);
                    if(lines==2 && radii.Length>=2){
                        var rails=edges.Where((e,i)=>curves[i].IsLine()).Select(e=>{
                            Need(e.GetEndVertex()!=null,"槽边端点缺失。");
                            var a=Pos(e.GetStartVertex());var b=Pos(e.GetEndVertex());
                            return new Point((b[0]-a[0])*1000,(b[1]-a[1])*1000);
                        }).ToArray();
                        openings.ObserveRails(rails,radii.Length);
                    }
                }
            }
            roundOpening=openings.HasRoundOpening;
            return notch || arcSlots.HasMouth || openings.Route(faces.Any(f=>((ISurface)f.GetSurface()).IsCone()),round.Select(f=>{
                var c=(double[])((ISurface)f.GetSurface()).CylinderParams;
                return (c[0]*1000,c[1]*1000,c[6]*1000);
            }),scheduled);
        }

        // Hole-only plates and ordinary unscheduled through-slot plates retain their paths.
        static bool Candidate(IBody2 body,bool scheduled,out double[] min,out double[] max,out bool roundOpening,out ArcSlotRoute arcSlots){
            var faces=Faces(body);
            var round=faces.Where(f=>{
                var s=(ISurface)f.GetSurface();
                return s.IsCylinder() && Near(Math.Abs(((double[])s.CylinderParams)[5]),1);
            }).ToArray();
            min=Bounds(body,-1);max=Bounds(body,1);
            double bottom=min[2],top=max[2];
            arcSlots=new ArcSlotRoute();
            bool window=WindowCandidate(faces,round,min,max,scheduled,out roundOpening,arcSlots);
            if(!window && !round.SelectMany(Edges).Any(e=>((ICurve)e.GetCurve()).IsCircle() &&
                e.GetStartVertex()!=null && Pos(e.GetStartVertex())[2]>bottom+1e-9 &&
                Pos(e.GetStartVertex())[2]<top-1e-9))return false;
            // A split counterbore also has arc vertices inside the plate.
            // Require a corresponding interior straight rail before diverting it.
            if(!window && !faces.Any(f=>((ISurface)f.GetSurface()).IsPlane() &&
                Near(((double[])f.Normal)[2],0) && Edges(f).Any(e=>{
                    if(!((ICurve)e.GetCurve()).IsLine() || e.GetStartVertex()==null || e.GetEndVertex()==null)return false;
                    var a=Pos(e.GetStartVertex());var b=Pos(e.GetEndVertex());
                    return a[2]>bottom+1e-9 && a[2]<top-1e-9 && Math.Abs(a[2]-b[2])<1e-9;
                })))return false;
            return true;
        }

        // Unsealed documents need only the entrance checks. Avoid constructing
        // temporary solids in the general read-only review command.
        internal static bool Candidate(IBody2 body,bool scheduled,out bool roundOpening)=>
            Candidate(body,scheduled,out _,out _,out roundOpening,out _);
        internal static LayeredPlate Read(ISldWorks app,IBody2 body,bool scheduled=false){
            if(!Candidate(body,scheduled,out var min,out var max,out _,out var arcSlots))return null;
            var size=max.Zip(min,(a,b)=>a-b).ToArray();
            double volume=Volume(body);
            var modeler=(IModeler)app.GetModeler();
            var stock=modeler.CreateBodyFromBox3(new[]{(min[0]+max[0])/2,(min[1]+max[1])/2,min[2],
                0d,0d,1d,size[0],size[1],size[2]});
            var tool=body.Copy() as IBody2;
            Need(stock!=null && tool!=null && !ReferenceEquals(tool,body) && stock.IsTemporaryBody() &&
                tool.IsTemporaryBody() && stock.Check2()==0 && tool.Check2()==0,"无法建立安全的板件临时副本。");
            int error=0;
            var result=stock.Operations2((int)swBodyOperationType_e.SWBODYCUT,tool,out error) as object[];
            Need(error==0 && result!=null && result.Length>0 && result.All(o=>o is IBody2 b && b.IsTemporaryBody()),
                "临时毛坯差集失败，请核对实体。");
            if(arcSlots.HasMouth){
                var measured=ArcSlotReader.ReadCuts(arcSlots,result.Cast<IBody2>().ToArray(),min,size);
                if(result.Length!=1 || measured.Length!=1 || !measured[0].CanMarkSector)
                    throw new InvalidDataException(ArcSlotRoute.Review(measured));
                return LayeredPlate.FromArc(size[0]*1000,size[1]*1000,size[2]*1000,volume,measured[0]);
            }
            var cuts=new List<LayeredPlate.Void>();
            var bores=new List<BoreGeometry>();
            foreach(IBody2 solid in result){
                var bore=LayeredBoreReader.Read(solid,min,size);
                if(bore==null)cuts.Add(ReadCut(solid,min,size));else bores.Add(bore);
            }
            return new LayeredPlate(size[0]*1000,size[1]*1000,size[2]*1000,volume,cuts.ToArray(),bores.ToArray());
        }

        static LayeredPlate.Void ReadCut(IBody2 cut,double[] min,double[] size){
            var origin=new Point(min[0]*1000,min[1]*1000);
            double width=size[0]*1000,thickness=size[2]*1000;
            double Z(object v){
                var z=(Pos(v)[2]-min[2])*1000;
                return Near(z,0)?0:Near(z,thickness)?thickness:z;
            }
            Edge Trim(IEdge e){
                var t=SlotDimensions.Trim(e);
                return new Edge(t.A-origin,t.B-origin,t.Center-origin,t.Sweep,t.Mid-origin);
            }
            var faces=Faces(cut);
            Need(faces.SelectMany(Edges).All(e=>e.GetStartVertex()!=null && e.GetEndVertex()!=null),
                "混有独立圆孔，请核对孔槽组合。");
            var flats=faces.Where(Horizontal).OrderBy(f=>Z(Edges(f)[0].GetStartVertex())).ToArray();
            var walls=faces.Except(flats).ToArray();
            Need(flats.Length==2 || flats.Length==3,"槽底或台肩数量异常。");
            var levels=flats.Select(f=>Z(Edges(f)[0].GetStartVertex())).ToArray();
            Need(flats.First().GetLoopCount()==1 && flats.Last().GetLoopCount()==1 &&
                (flats.Length!=3 || flats[1].GetLoopCount()==2),"切除体端面或台肩轮廓异常。");
            var layers=new List<SlotProfile.Layer>();
            bool slope=walls.Any(f=>((ISurface)f.GetSurface()).IsPlane() && !Near(((double[])f.Normal)[2],0));
            if(slope){
                Need(flats.Length==2 && walls.Length==4 && walls.All(f=>((ISurface)f.GetSurface()).IsPlane() &&
                    Edges(f).Length==4 && Edges(f).All(e=>((ICurve)e.GetCurve()).IsLine())),
                    "仅支持直线斜壁的双端燕尾槽。");
                var bottom=new SlotProfile.Layer(levels[0],levels[0],Edges(flats[0]).Select(Trim).ToArray(),width);
                var top=new SlotProfile.Layer(levels[1],levels[1],Edges(flats[1]).Select(Trim).ToArray(),width);
                Need(walls.Count(f=>Near(Math.Abs(((double[])f.Normal)[0]),1))==2 &&
                    walls.Count(f=>Near(((double[])f.Normal)[0],0))==2,"燕尾槽端面不是正交截面。");
                // Read the middle section from actual straight wall generators.
                var mid=new List<Edge>();
                foreach(var wall in walls){
                    var pts=Edges(wall).Where(e=>!Near(Z(e.GetStartVertex()),Z(e.GetEndVertex()))).Select(e=>{
                        var a=Pos(e.GetStartVertex());var b=Pos(e.GetEndVertex());
                        Need(Near(Math.Abs(a[2]-b[2])*1000,levels[1]-levels[0]),"斜壁未贯通上下边界。");
                        return new Point((a[0]+b[0])*500,(a[1]+b[1])*500)-origin;
                    }).ToArray();
                    Need(pts.Length==2,"斜壁截线异常。");
                    mid.Add(new Edge(pts[0],pts[1]));
                }
                double z=levels.Average();
                layers.Add(bottom);layers.Add(new SlotProfile.Layer(z,z,mid.ToArray(),width));layers.Add(top);
            }else{
                // Three planar walls close the two rails and the stock lip.
                // Include the unsplit case (one cylindrical face) too.
                int planes=walls.Count(f=>((ISurface)f.GetSurface()).IsPlane());
                bool notchWalls=levels.Length==2 && walls.Length>=4 && planes==3;
                bool blindCorners=levels.Length==2 && (levels[0]==0)!=(levels[1]==thickness) &&
                    walls.Length>=8 && planes==4;
                var groups=Enumerable.Range(1,levels.Length-1).Select(i=>new List<Edge>()).ToArray();
                foreach(var wall in walls){
                    var surface=(ISurface)wall.GetSurface();
                    Need(surface.IsPlane() || (surface.IsCylinder() && Near(Math.Abs(((double[])surface.CylinderParams)[5]),1)),
                        "槽壁并非直壁。");
                    var edges=Edges(wall);
                    var ends=edges.Where(e=>Near(Z(e.GetStartVertex()),Z(e.GetEndVertex())))
                        .OrderBy(e=>Z(e.GetStartVertex())).ToArray();
                    Need(ends.Length>=2 && edges.Length==ends.Length+2,"槽壁边数异常。");
                    double low=Z(ends.First().GetStartVertex()),high=Z(ends.Last().GetStartVertex());
                    int index=Array.FindIndex(levels,z=>Near(z,low));
                    Need(index>=0 && index<groups.Length && Near(levels[index+1],high) &&
                        ends.All(e=>Near(Z(e.GetStartVertex()),low) || Near(Z(e.GetStartVertex()),high)),
                        "无法确定槽壁所在层。");
                    Edge ReadRim(double z){
                        var rim=ends.Where(e=>Near(Z(e.GetStartVertex()),z)).ToArray();
                        if(surface.IsPlane()){
                            Need(rim.Length==1 && ((ICurve)rim[0].GetCurve()).IsLine(),"平直槽壁边界不符。");
                            return Trim(rim[0]);
                        }
                        Point XY(double[] p)=>new Point(p[0]*1000,p[1]*1000)-origin;
                        var pieces=rim.Select(e=>{
                            var curve=(ICurve)e.GetCurve();
                            Need(curve.IsCircle(),"圆柱槽壁存在非圆边界。");
                            if(notchWalls || blindCorners)return ArcSlotReader.Segment(e,Pos(e.GetStartVertex()),
                                Pos(e.GetEndVertex()),(double[])curve.CircleParams,min);
                            var data=e.GetCurveParams3();
                            var mid=(double[])curve.Evaluate2((data.UMinValue+data.UMaxValue)/2,0);
                            return new Edge(XY(Pos(e.GetStartVertex())),XY(Pos(e.GetEndVertex())),
                                XY((double[])curve.CircleParams),0,XY(mid));
                        }).ToArray();
                        if(!notchWalls && !blindCorners)return SlotFragments.Join(pieces);
                        Need(WindowContour.AxialCylinder((double[])surface.CylinderParams),"槽壁圆柱轴不符。");
                        return SlotFragments.JoinTrimmed(pieces);
                    }
                    var lower=ReadRim(low);
                    Need(lower.Same(ReadRim(high)),"槽壁的上下轮廓不同。");
                    var delta=lower.Sweep==0?lower.B-lower.A:lower.A-lower.Center;
                    double area=Math.Sqrt(delta.Dot(delta))*(lower.Sweep==0?1:lower.Sweep)*(high-low);
                    Need(Math.Abs(wall.GetArea()*1e6-area)<=Math.Max(1e-5,area*1e-7),"直壁面积与层高不符。");
                    groups[index].Add(lower);
                }
                for(int i=0;i<groups.Length;i++){
                    var boundary=groups[i].ToArray();
                    if(notchWalls)boundary=EdgeNotch.WallBoundary(boundary);
                    if(blindCorners)boundary=WindowCorners.JoinWalls(boundary);
                    layers.Add(new SlotProfile.Layer(levels[i],levels[i+1],boundary,width,size[1]*1000));
                }
                if(flats.Length==3)
                    Need(Near(flats[1].GetArea()*1e6,Math.Abs(layers[1].Area-layers[0].Area)),"台肩面积不符。");
            }
            return new LayeredPlate.Void(Volume(cut),layers.ToArray());
        }
    }
}
