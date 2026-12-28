using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    // One Void per connected solid of stock minus part, in stock-local mm.
    // Opposed blind cuts have separate volumes even when their projections coincide.
    internal sealed class LayeredPlate {
        internal sealed class Void {
            internal readonly double Volume;
            internal readonly Layer[] Layers;
            internal Void(double volume,Layer[] layers){
                Volume=volume;
                Layers=layers?.ToArray();
            }
        }
        internal readonly SlotProfile[] Sites;
        internal readonly BoreGeometry[] Bores;
        internal BoreGeometry[] ModelBores(double[] origin)=>Bores.Select(b=>new BoreGeometry{
            X=BoreGeometry.Mm(origin[0]+b.X*.001),Y=BoreGeometry.Mm(origin[1]+b.Y*.001),Size=b.Size
        }).ToArray();
        internal readonly double Width,Height,Thickness;
        internal bool NeedsBack=>Bores.Any(b=>b.Size.Face==BoreGeometry.Side.Rear) || Sites.Any(s=>s.Type==Kind.RearBlind || s.Type==Kind.Opposed || s.Type==Kind.Stepped);
        internal bool Matches(LayeredPlate other){
            bool Same(Layer a,Layer b)=>Near(a.Low,b.Low) && Near(a.High,b.High) &&
                a.Boundary.Length==b.Boundary.Length && a.Boundary.All(e=>b.Boundary.Count(e.Same)==1);
            return other!=null && Near(Width,other.Width) && Near(Height,other.Height) && Near(Thickness,other.Thickness) &&
                Bores.Length==other.Bores.Length && Bores.Zip(other.Bores,(a,b)=>Near(a.X,b.X) && Near(a.Y,b.Y)
                    && a.Size.Equals(b.Size)).All(v=>v) &&
                Sites.Length==other.Sites.Length && Sites.Zip(other.Sites,(a,b)=>a.Type==b.Type &&
                    a.Layers.Length==b.Layers.Length && a.Layers.Zip(b.Layers,Same).All(s=>s)).All(s=>s);
        }
        const double Tol=1e-6;
        static bool Near(double a,double b)=>Math.Abs(a-b)<=Tol;
        static void Require(bool ok,string message){
            if(!ok)throw new InvalidDataException("G51 "+message);
        }

        static SlotProfile Read(double thickness,double volume,Layer[] layers){
            Require(layers!=null && layers.Length>0 && layers.All(l=>l!=null &&
                Point.Finite(l.Area) && l.Area>0 && l.Width>Tol && l.Length>Tol &&
                (l.High==l.Low || l.High-l.Low>Tol)),"切除体截面或层高无效。");
            try{return new SlotProfile(thickness,volume,layers);}
            catch(InvalidDataException e){
                throw new InvalidDataException("G51 请核对单个切除体的轮廓、层次、加工面及体积。",e);
            }
        }

        // Bounds include every layer, including the wider foot of the dovetail.
        // A stadium is the segment between arc centres expanded by its radius.
        readonly struct Bounds {
            readonly double left,right,bottom,top;
            internal Bounds(SlotProfile profile,double width,double height){
                left=bottom=double.PositiveInfinity;
                right=top=double.NegativeInfinity;
                foreach(var l in profile.Layers){
                    double radians=l.Degrees*Math.PI/180;
                    double dx=l.Arcs==2?l.Radius+l.Pitch*Math.Abs(Math.Cos(radians))/2:l.Length/2;
                    double dy=l.Arcs==2?l.Radius+l.Pitch*Math.Abs(Math.Sin(radians))/2:l.Width/2;
                    double x0=l.Center.X-(l.Open?l.Radius:dx),x1=l.Open?x0+l.Length:l.Center.X+dx;
                    double y0=l.Center.Y-dy,y1=l.Center.Y+dy;
                    Require(y0>Tol && height-y1>Tol,"槽或窗口接触板件上下边。");
                    if(profile.Type==Kind.Dovetail)
                        Require(Near(x0,0) && Near(x1,width),"燕尾槽必须沿 X 双端贯通。");
                    else if(l.Open)
                        Require(x0>Tol && Near(x1,width) && profile.Type==Kind.Through,
                            "请核对右侧开口位置及贯穿状态。");
                    else Require(x0>Tol && width-x1>Tol,"封闭轮廓与板边相交或相切。");
                    left=Math.Min(left,x0);right=Math.Max(right,x1);
                    bottom=Math.Min(bottom,y0);top=Math.Max(top,y1);
                }
            }
            internal bool Clear(double x,double y,double radius){
                double dx=Math.Max(0,Math.Max(left-x,x-right));
                double dy=Math.Max(0,Math.Max(bottom-y,y-top));
                return dx*dx+dy*dy>(radius+Tol)*(radius+Tol);
            }
            internal bool Overlaps(Bounds b)=>right+Tol>=b.left && b.right+Tol>=left &&
                top+Tol>=b.bottom && b.top+Tol>=bottom;
        }

        internal LayeredPlate(double width,double height,double thickness,double solidVolume,Void[] cuts)
            :this(width,height,thickness,solidVolume,cuts,Array.Empty<BoreGeometry>()){}

        internal LayeredPlate(double width,double height,double thickness,double solidVolume,Void[] cuts,BoreGeometry[] bores){
            double stock=width*height*thickness;
            Width=width;Height=height;Thickness=thickness;
            Require(width>Tol && height>Tol && thickness>Tol && Point.Finite(stock) &&
                solidVolume>0 && solidVolume<stock && cuts!=null && cuts.Length>0 &&
                cuts.All(c=>c!=null && Point.Finite(c.Volume) && c.Volume>0),"板件外形或切除体数据缺失。");
            Require(bores!=null && bores.All(b=>b!=null),"孔数据不完整。");
            Bores=bores.Select(b=>new BoreGeometry{X=b.X,Y=b.Y,Size=b.Size})
                .OrderByDescending(b=>b.Y).ThenBy(b=>b.X).ToArray();
            double Radius(BoreGeometry b)=>Math.Max(b.Size.Pilot,b.Size.Outer)/2;
            for(int i=0;i<Bores.Length;i++){
                var b=Bores[i];var s=b.Size;double r=Radius(b);
                Require(s.Pilot>Tol && ((s.Type==BoreGeometry.Kind.Through && s.Face==BoreGeometry.Side.Both &&
                    s.Outer==0 && s.Depth==0) || (s.Type==BoreGeometry.Kind.Counterbore &&
                    (s.Face==BoreGeometry.Side.Front || s.Face==BoreGeometry.Side.Rear) &&
                    s.Outer>s.Pilot+Tol && s.Depth>Tol && s.Depth<thickness-Tol)),"请核对通孔、台肩直径和加工面。");
                Require(b.X>r+Tol && b.Y>r+Tol && width-b.X>r+Tol && height-b.Y>r+Tol &&
                    Bores.Take(i).All(a=>Math.Pow(a.X-b.X,2)+Math.Pow(a.Y-b.Y,2)>Math.Pow(Radius(a)+r+Tol,2)),
                    "孔口与板边或其他孔相交，请核对 H"+(i+1));
            }
            double removed=cuts.Sum(c=>c.Volume)+Bores.Sum(b=>b.Size.RemovedVolume(thickness));
            Require(removed<stock && Math.Abs(stock-solidVolume-removed)<=Math.Min(.005,removed*1e-7),
                "切除总体积与板件实体不符，请核对漏项或重复切除。");
            var profiles=cuts.Select(c=>Read(thickness,c.Volume,c.Layers)).ToArray();
            foreach(var p in profiles){
                Require(p.Type!=Kind.Opposed,"相向盲槽须提供独立的正反面切除体。");
                if(p.Type==Kind.Stepped){
                    var lower=p.Layers[0];var upper=p.Layers[1];
                    Require(upper.Length-lower.Length>Tol && upper.Width-lower.Width>Tol,
                        "阶梯槽的上层必须完整包围下层。");
                }
            }
            var boxes=profiles.Select(p=>new Bounds(p,width,height)).ToArray();
            foreach(var b in Bores)
                Require(boxes.All(box=>box.Clear(b.X,b.Y,Radius(b))),"孔口与槽窗投影范围重合，请核对。");
            var paired=new bool[cuts.Length];
            var sites=new List<SlotProfile>();
            for(int i=0;i<profiles.Length;i++){
                var a=profiles[i];
                for(int j=i+1;j<profiles.Length;j++){
                    if(!boxes[i].Overlaps(boxes[j]))continue;
                    var b=profiles[j];
                    Require(!paired[i] && !paired[j] &&
                        ((a.Type==Kind.FrontBlind && b.Type==Kind.RearBlind) ||
                         (a.Type==Kind.RearBlind && b.Type==Kind.FrontBlind)),
                        "多个槽或窗口的投影相交，无法唯一分组。");
                    var pair=Read(thickness,cuts[i].Volume+cuts[j].Volume,new[]{a.Layers[0],b.Layers[0]});
                    Require(pair.Type==Kind.Opposed,"正反面切除体之间未保留可核实的余厚。");
                    sites.Add(pair);
                    paired[i]=paired[j]=true;
                }
                if(!paired[i])sites.Add(a);
            }
            Sites=sites.OrderByDescending(p=>Math.Round(p.Layers[0].Center.Y,6))
                .ThenBy(p=>p.Layers[0].Center.X).ToArray();
        }
    }
}
