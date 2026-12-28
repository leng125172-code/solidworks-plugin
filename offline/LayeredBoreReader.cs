using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using static SWOffline.Layout.BoreGeometry;

namespace SWOffline.Layout {
    // The solid is removed stock. Its cap normals point out of the plug,
    // opposite the corresponding surfaces of the finished part.
    internal static class LayeredBoreReader {
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("H26 "+reason);
        }
        static bool Close(double a,double b)=>Math.Abs(a-b)<1e-6;
        static bool Measure(double actual,double expected)=>expected>0 &&
            Math.Abs(actual-expected)<=Math.Max(.00001,expected*1e-7);

        internal static BoreGeometry Read(IBody2 cut,double[] min,double[] size){
            Need(cut!=null && cut.IsTemporaryBody() && min!=null && size!=null &&
                min.Length==3 && size.Length==3 && min.All(Point.Finite) &&
                size.All(x=>Point.Finite(x) && x>0),"缺少临时切除体或毛坯边界。");
            var faces=((object[])cut.GetFaces()).Cast<IFace2>().ToArray();
            var cylinders=faces.Where(f=>((ISurface)f.GetSurface()).IsCylinder()).ToArray();
            var cones=faces.Where(f=>((ISurface)f.GetSurface()).IsCone()).ToArray();
            if(cylinders.Length==0 && cones.Length==0)return null;
            var flats=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane()).ToArray();
            // Slots and windows have trimmed arcs and straight or inclined walls.
            // ReadCut checks those walls and rejects any intersecting full circle.
            if(flats.Any(f=>!Close(Math.Abs(((double[])f.Normal)[2]),1)))return null;
            bool taper=cones.Length==1 && cylinders.Length==0 && flats.Length==2;
            bool compound=cones.Length==2 && cylinders.Length==2 && flats.Length==1;
            bool pointed=compound || (cones.Length==1 && flats.Length==1);
            bool sink=cones.Length==1 && cylinders.Length==1 && flats.Length==2;
            Need(faces.Length==cylinders.Length+flats.Length+cones.Length &&
                (cones.Length!=0?taper || compound || sink || (pointed && cylinders.Length==1):
                flats.Length==cylinders.Length+1),
                "孔壁、钻尖或台肩不完整，请核对相交或多级孔。");
            double thickness=Mm(size[2]);
            (double X,double Y,double Z,double D)[] Rings(IFace2 face){
                var edges=((object[])face.GetEdges()).Cast<IEdge>().ToArray();
                Need(edges.Length>=1 && edges.Length<=2 && face.GetLoopCount()==edges.Length,
                    "孔口或台肩环数异常。");
                return edges.Select(e=>{
                    var curve=(ICurve)e.GetCurve();
                    Need(e.GetStartVertex()==null && e.GetEndVertex()==null && curve.IsCircle(),
                        "孔壁缺少完整圆边，不能确认孔口或孔底。");
                    var p=(double[])curve.CircleParams;
                    Need(p.Length>=7 && p.All(Point.Finite) && Close(p[3],0) && Close(p[4],0) &&
                        Close(Math.Abs(p[5]),1) && p[6]>0,"孔口非轴向或直径无效。");
                    return (X:Mm(p[0]-min[0]),Y:Mm(p[1]-min[1]),Z:Mm(p[2]-min[2]),D:Mm(2*p[6]));
                }).ToArray();
            }
            var walls=cylinders.Select(f=>{
                var rings=Rings(f);
                Need(rings.Length==2,"孔壁应有上下两个完整圆边。");
                var a=rings[0];var b=rings[1];
                var axis=(double[])((ISurface)f.GetSurface()).CylinderParams;
                Need(axis.Length>=7 && axis.All(Point.Finite) && Close(axis[3],0) && Close(axis[4],0) &&
                    Close(Math.Abs(axis[5]),1) && Mm(axis[0]-min[0])==a.X && Mm(axis[1]-min[1])==a.Y &&
                    Mm(2*axis[6])==a.D && a.X==b.X && a.Y==b.Y && a.D==b.D && a.Z!=b.Z &&
                    Measure(f.GetArea()*1e6,Math.PI*a.D*Math.Abs(a.Z-b.Z)),"孔壁轴线、直径、层高或面积不一致。");
                return new Wall(a.X,a.Y,a.D,a.Z,b.Z);
            }).OrderBy(w=>w.Low).ToArray();
            double low=taper?0:walls.First().Low,high=taper?thickness:walls.Last().High;
            bool front=high==thickness,rear=low==0;
            Need(low>=0 && high<=thickness && (front || rear) &&
                (walls.Length<=1 || (compound?front!=rear && walls[0].High<walls[1].Low:
                    front && rear && Enumerable.Range(1,walls.Length-1).All(i=>walls[i-1].High==walls[i].Low))),
                "孔未到达板面或孔壁层次不明确，请核对加工面和孔底。");
            double[] ConeData(IFace2 face,double cx,double cy){
                var p=((ISurface)face.GetSurface()).ConeParams2 as double[];
                Need(p!=null && p.Length==11 && p.All(Point.Finite) &&
                    Close(p[3],0) && Close(p[4],0) && Close(Math.Abs(p[5]),1) &&
                    Mm(p[0]-min[0])==cx && Mm(p[1]-min[1])==cy &&
                    p[6]>=0 && Math.Abs(p[7])>0 && Math.Abs(p[7])<Math.PI/2,
                    "锥面轴向、中心或半角异常。");
                return p;
            }
            (AxialProfiles.Ring Small,AxialProfiles.Ring Big,double Angle) Frustum(IFace2 cone){
                var rims=Rings(cone).OrderBy(r=>r.D).ToArray();
                Need(rims.Length==2 && rims[0].X==rims[1].X && rims[0].Y==rims[1].Y &&
                    rims[0].D>0,"锥段缺少两个完整同轴圆边。");
                var small=rims[0];var big=rims[1];
                var data=ConeData(cone,small.X,small.Y);
                double angle=Math.Abs(data[7]),h=Math.Abs(big.Z-small.Z),dr=(big.D-small.D)/2;
                double dz=((data[2]-min[2])*1000-small.Z)*Math.Sign(big.Z-small.Z);
                Need(h>1e-6 && dr>1e-6 && Close(h*Math.Sin(angle),dr*Math.Cos(angle)) &&
                    Close(Math.Abs(small.D/2*Math.Cos(angle)+dz*Math.Sin(angle)),data[6]*1000*Math.Cos(angle)) &&
                    Measure(cone.GetArea()*1e6,Math.PI/2*(small.D+big.D)*Math.Sqrt(h*h+dr*dr)),
                    "锥面位置、夹角或面积与两圆边不符。");
                return (new AxialProfiles.Ring(small.X,small.Y,small.Z,small.D),
                    new AxialProfiles.Ring(big.X,big.Y,big.Z,big.D),angle);
            }
            (double Diameter,double Angle) JoinedCone(IFace2 cone,Wall wall,double join,double mouth){
                var f=Frustum(cone);
                Need(f.Small.X==wall.X && f.Small.Y==wall.Y && f.Small.Diameter==wall.D &&
                    f.Small.Z==join && f.Big.Z==mouth && wall.High-wall.Low>1e-6,
                    "锥段缺少与直壁相接的完整同轴圆边。");
                return (f.Big.Diameter,f.Angle);
            }
            BoreGeometry bore;
            if(taper){
                var f=Frustum(cones[0]);
                Need(Math.Min(f.Small.Z,f.Big.Z)==0 && Math.Max(f.Small.Z,f.Big.Z)==thickness,
                    "贯穿锥孔的两道圆边必须分别位于正反板面。");
                var profile=AxialProfiles.Classify(thickness,0,new[]{new AxialProfiles.Wall(f.Big,f.Small)}).Single();
                bore=ForCallout(profile,true);
                Need(bore.Size.Type==Kind.Taper && bore.Size.Face==(f.Big.Z==0?Side.Rear:Side.Front) &&
                    bore.Size.Outer==f.Big.Diameter && bore.Size.Pilot==f.Small.Diameter &&
                    Close(Math.Atan(profile.Profile.Taper/2),f.Angle),"贯穿锥孔大端朝向、直径或锥度不符。");
            }else if(sink){
                // The cylindrical pilot reaches the face opposite the countersink.
                Need(front!=rear,"沉头通孔的圆柱段必须仅到达一个板面。");
                var wall=walls[0];
                double join=front?low:high,mouth=front?0:thickness;
                var funnel=JoinedCone(cones[0],wall,join,mouth);
                var outer=new AxialProfiles.Ring(wall.X,wall.Y,mouth,funnel.Diameter);
                var ring=new AxialProfiles.Ring(wall.X,wall.Y,join,wall.D);
                var exit=new AxialProfiles.Ring(wall.X,wall.Y,front?thickness:0,wall.D);
                var profile=AxialProfiles.Classify(thickness,0,new[]{
                    new AxialProfiles.Wall(outer,ring),new AxialProfiles.Wall(ring,exit)}).Single();
                bore=ForCallout(profile,true);
                Need(bore.Size.Type==Kind.Countersink && bore.Size.Face==(front?Side.Rear:Side.Front) &&
                    bore.Size.Outer==funnel.Diameter && bore.Size.Pilot==wall.D && Close(bore.Size.Depth,Math.Abs(mouth-join)) &&
                    Close(profile.Profile.EntryAngle*Math.PI/360,funnel.Angle),"沉头通孔加工面、直径、深度或夹角不符。");
            }else if(pointed){
                Need(front!=rear,"钻尖盲孔必须仅有一个加工面。");
                var wall=front?walls.First():walls.Last();
                var head=front?walls.Last():walls.First();
                var ordered=cones.OrderBy(f=>f.GetLoopCount()).ToArray();
                var cone=ordered[0];
                var rim=Rings(cone);
                double join=front?low:high;
                Need(rim.Length==1 && rim[0].X==wall.X && rim[0].Y==wall.Y &&
                    rim[0].D==wall.D && rim[0].Z==join,"钻尖未接合完整的圆柱孔壁。");
                var data=ConeData(cone,wall.X,wall.Y);
                // A parent cone alone does not prove the trimmed face contains
                // its apex. Probe both ends in model coordinates and verify the
                // actual plug extremum independently of the surface parameters.
                double[] Closest(double z){
                    var p=cone.GetClosestPointOn(data[0],data[1],z) as double[];
                    Need(p!=null && p.Length>=3 && p.Take(3).All(Point.Finite),"钻尖实测点无效。");
                    return Enumerable.Range(0,3).Select(k=>Mm(p[k]-min[k])).ToArray();
                }
                var ring=new AxialProfiles.Ring(wall.X,wall.Y,join,wall.D);
                var tip=AxialProfiles.DrillTip(ring,0,thickness,cone.GetArea()*1e6,
                    Closest(min[2]),Closest(min[2]+size[2]));
                double apex=tip.B.Z,h=(front?1:-1)*(join-apex);
                double angle=Math.Abs(data[7]);
                Need(h>1e-6 && apex>1e-6 && thickness-apex>1e-6 &&
                    Close(h*Math.Sin(angle),wall.D/2*Math.Cos(angle)) &&
                    Close(Math.Abs((data[2]-min[2])*1000-apex)*Math.Sin(angle),data[6]*1000*Math.Cos(angle)),
                    "实际钻尖方向、锥高或锥面半角不符。");
                Need(cut.GetExtremePoint(0,0,front?-1:1,out double x,out double y,out double zTip) &&
                    Close((x-min[0])*1000,wall.X) && Close((y-min[1])*1000,wall.Y) &&
                    Close((zTip-min[2])*1000,apex),"切除体最深点不在实测钻尖。");
                var entry=new AxialProfiles.Ring(head.X,head.Y,front?thickness:0,head.D);
                AxialProfiles.Wall[] chain;
                double shoulderAngle=0;
                if(compound){
                    double big=front?head.Low:head.High,small=front?wall.High:wall.Low;
                    var transition=JoinedCone(ordered[1],wall,small,big);
                    Need(head.X==wall.X && head.Y==wall.Y && head.D==transition.Diameter &&
                        head.High-head.Low>1e-6,"锥肩未连接同轴的大径入口直壁。");
                    shoulderAngle=transition.Angle;
                    var a=new AxialProfiles.Ring(head.X,head.Y,big,head.D);
                    var b=new AxialProfiles.Ring(wall.X,wall.Y,small,wall.D);
                    chain=new[]{new AxialProfiles.Wall(entry,a),new AxialProfiles.Wall(a,b),
                        new AxialProfiles.Wall(b,ring),tip};
                }else chain=new[]{new AxialProfiles.Wall(entry,ring),tip};
                var profile=AxialProfiles.Classify(thickness,0,chain).Single();
                bore=ForCallout(profile,true);
                Need(bore.Size.Type==(compound?Kind.Shoulder:Kind.Blind) && bore.Size.Face==(front?Side.Front:Side.Rear) &&
                    Close(bore.Size.TipHeight,h) && Close(bore.Size.Depth,high-low) &&
                    bore.Size.Depth>1e-6,"钻尖盲孔直壁深度或加工面不符。");
                if(compound)Need(bore.Size.Pilot==wall.D && bore.Size.Outer==head.D &&
                    Close(profile.Profile.ShoulderAngle*Math.PI/360,shoulderAngle) &&
                    Close(profile.Profile.TipAngle*Math.PI/360,angle) &&
                    Measure(profile.RemovedVolume,bore.Size.RemovedVolume(thickness)),
                    "锥底台肩盲孔两段直径、锥肩夹角、钻尖夹角或切除体积不符。");
            }else if(walls.Length>2){
                var first=walls.First();var last=walls.Last();
                Need(walls.All(w=>w.X==first.X && w.Y==first.Y && w.High-w.Low>1e-6),
                    "阶梯孔的各段直壁必须同轴且具有有效层高。");
                var profile=AxialProfiles.Classify(thickness,0,walls.Select(w=>new AxialProfiles.Wall(
                    new AxialProfiles.Ring(w.X,w.Y,w.Low,w.D),new AxialProfiles.Ring(w.X,w.Y,w.High,w.D)))).Single();
                bore=ForCallout(profile,true);
                Need(bore.Size.Type==Kind.Stepped && bore.Size.Steps.Length==walls.Length &&
                    bore.Size.Face==(first.D>last.D?Side.Rear:Side.Front) &&
                    bore.Size.Outer==Math.Max(first.D,last.D) && bore.Size.Pilot==Math.Min(first.D,last.D),
                    "多级阶梯贯穿孔的层数、方向或两端直径不一致。");
            }else{
                var bores=BoreGeometry.Classify(0,thickness,walls);
                Need(bores.Length==1,"单个切除体存在多个孔轴。");
                bore=bores[0];
                if(front && rear)
                    Need(bore.Size.Type==(walls.Length==1?Kind.Through:Kind.Counterbore),
                        "贯穿孔或圆柱沉孔的层次不符。");
                else
                    Need(bore.Size.Type==Kind.Blind && bore.Size.Face==(front?Side.Front:Side.Rear) &&
                        bore.Size.TipHeight==0 && Close(bore.Size.Depth,high-low) &&
                        bore.Size.Depth>1e-6 && thickness-bore.Size.Depth>1e-6,
                        "平底盲孔的加工面、深度或余厚不符。");
            }
            bool conicalMouth=sink || taper;
            double radius=conicalMouth?bore.Size.Outer/2:walls.Max(w=>w.D)/2;
            Need(bore.X>radius && bore.Y>radius && bore.X+radius<Mm(size[0]) && bore.Y+radius<Mm(size[1]),
                "孔口与毛坯边界相交或相切。");
            var caps=flats.Select(f=>(Face:f,Edges:Rings(f))).OrderBy(c=>c.Edges[0].Z).ToArray();
            for(int i=0;i<caps.Length;i++){
                var cap=caps[i];
                bool shoulder=i>0 && i<caps.Length-1;
                // For a front blind hole the lower cap is the actual floor.
                // For a rear blind hole the upper cap is the floor.
                double z=conicalMouth?(i==0?0:thickness):pointed?(front?thickness:0):i==0?low:walls[i-1].High;
                var diameters=conicalMouth?new[]{(i==0)==(bore.Size.Face==Side.Rear)?bore.Size.Outer:bore.Size.Pilot}:
                    walls.Where(w=>w.Low==z || w.High==z).Select(w=>w.D).OrderBy(d=>d).ToArray();
                double area=Math.PI/4*(Math.Pow(diameters.Last(),2)-(shoulder?Math.Pow(diameters.First(),2):0));
                int normal=pointed?(front?1:-1):i==0?-1:shoulder && bore.Size.Face==Side.Front?-1:1;
                var n=(double[])cap.Face.Normal;
                Need(cap.Edges.All(r=>r.X==bore.X && r.Y==bore.Y && r.Z==z) &&
                    cap.Edges.Select(r=>r.D).OrderBy(d=>d).SequenceEqual(diameters) &&
                    Close(n[0],0) && Close(n[1],0) && Close(n[2],normal) && Measure(cap.Face.GetArea()*1e6,area),
                    "孔端面或台肩的朝向、层高、环径及面积不符。");
            }
            var mass=cut.GetMassProperties(1) as double[];
            Need(mass!=null && mass.Length>=4 && Measure(mass[3]*1e9,bore.Size.RemovedVolume(thickness)),
                "独立孔的实际切除体积与孔径、孔深或台肩尺寸不符。");
            return bore;
        }
    }
}
