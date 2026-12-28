using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kind=SWOffline.Layout.SlotProfile.Kind;

namespace SWOffline.Layout {
    // Edges are from the checked section face, in distance-along-cut and
    // stock Z. A displayed value alone cannot identify either witness.
    internal sealed class LayeredDepthMarks {
        internal readonly int Site,First,Second;
        internal readonly double Value,Z;
        internal readonly string Role;
        // Bore depth is already specified by the native hole callout.
        internal bool Reference=>Role=="web" || Site<0;
        const double Tol=1e-5;
        static bool Near(double a,double b)=>Math.Abs(a-b)<Tol;
        internal static bool SameEdge(Point a,Point b,Point[] target){
            bool Same(Point p,Point q)=>Near(p.X,q.X) && Near(p.Y,q.Y);
            return target!=null && target.Length==2 && ((Same(a,target[0]) && Same(b,target[1])) ||
                (Same(a,target[1]) && Same(b,target[0])));
        }
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G66 剖面基准、槽底、台肩或余厚边无法唯一确认。");
        }
        LayeredDepthMarks(int site,string role,int first,int second,double value,Point[][] edges){
            Site=site;Role=role;First=first;Second=second;Value=value;
            double from=edges[first][0].Y,to=edges[second][0].Y;
            Need(first!=second && value>Tol && Near(Math.Abs(to-from),value));
            Z=(from+to)/2;
        }

        internal static LayeredDepthMarks[] Read(LayeredPlate plate,LayeredSections cut,Point[][] edges){
            Need(plate!=null && cut!=null && edges!=null && edges.Length>0 &&
                edges.All(e=>e!=null && e.Length==2));
            var depths=LayeredDepths.Read(plate);
            var result=new List<LayeredDepthMarks>();
            var horizontal=Enumerable.Range(0,edges.Length).Where(i=>Near(edges[i][0].Y,edges[i][1].Y)).ToArray();
            // Pick the piece incident on a particular corner, independent of
            // loop winding, face order and extra collinear split vertices.
            int At(double z,double t,int direction,bool corner=true){
                var hits=horizontal.Where(i=>{
                    var e=edges[i];
                    if(!Near(e[0].Y,z) || !Near(e[1].Y,z))return false;
                    double a=(e[0].X-t)*direction,b=(e[1].X-t)*direction;
                    double lo=Math.Min(a,b),hi=Math.Max(a,b);
                    return (corner?Near(lo,0):lo<Tol) && hi>Tol;
                }).ToArray();
                Need(hits.Length==1);
                return hits[0];
            }
            foreach(int id in cut.Targets){
                var bands=cut.Voids.Where(b=>b.Site==id).OrderBy(b=>b.Low).ToArray();
                Need(bands.Length>0);
                var top=bands.Last();var low=bands.First();
                double stock=plate.Thickness;
                void Add(string role,int first,int second,double value)=>
                    result.Add(new LayeredDepthMarks(id,role,first,second,value,edges));
                int Front()=>At(stock,top.Left,-1);
                int Rear()=>At(0,low.Left,-1);
                int Floor()=>At(top.Low,top.Left,1);
                int Ceiling()=>At(low.High,low.Left,1);
                if(id<0){
                    // A chord passing through a nearby counterbore may have
                    // two tiers as well. Only accept its actual axial plane.
                    Need(~id<plate.Bores.Length);
                    var bore=plate.Bores[~id];
                    var spec=bore.Size;
                    var axis=(cut.End-cut.Start)*(1/cut.Length);
                    var delta=new Point(bore.X,bore.Y)-cut.Start;
                    double center=delta.Dot(axis);
                    bool rear=spec.Face==BoreGeometry.Side.Rear;
                    double z=rear?spec.Depth:stock-spec.Depth;
                    bool Full(LayeredSections.Band band,double diameter)=>
                        Near(band.Left,center-diameter/2) && Near(band.Right,center+diameter/2) &&
                        Near(band.TopLeft,band.Left) && Near(band.TopRight,band.Right);
                    Need((rear || spec.Face==BoreGeometry.Side.Front) &&
                        Math.Abs(delta.X*axis.Y-delta.Y*axis.X)<=1e-6);
                    if(spec.SectionOnly){
                        var expected=LayeredSections.AxialBands(id,center,spec,stock);
                        Need(cut.MixedAxialBores.Contains(~id) && bands.Length==expected.Length &&
                            bands.Zip(expected,(a,b)=>
                                Near(a.Low,b.Low) && Near(a.High,b.High) && Near(a.Left,b.Left) &&
                                Near(a.Right,b.Right) && Near(a.TopLeft,b.TopLeft) &&
                                Near(a.TopRight,b.TopRight)).All(ok=>ok));
                        continue;
                    }
                    if(spec.Type==BoreGeometry.Kind.Countersink){
                        // The depth witness uses a vertex at the pilot junction.
                        var cone=rear?low:top;
                        Need(cut.MixedAxialBores.Contains(~id) && bands.Length==2 &&
                            Near(low.Low,0) && Near(low.High,z) && Near(top.Low,z) && Near(top.High,stock) &&
                            Full(rear?top:low,spec.Pilot) &&
                            Near(cone.Left,center-(rear?spec.Outer:spec.Pilot)/2) &&
                            Near(cone.Right,center+(rear?spec.Outer:spec.Pilot)/2) &&
                            Near(cone.TopLeft,center-(rear?spec.Pilot:spec.Outer)/2) &&
                            Near(cone.TopRight,center+(rear?spec.Pilot:spec.Outer)/2));
                        continue;
                    }
                    if(spec.TipHeight>0){
                        // The cylindrical depth lives in the native callout.
                        // The web references the actual apex, never a fictitious floor.
                        var tip=rear?top:low;
                        var wall=rear?low:top;
                        Need(cut.MixedAxialBores.Contains(~id) && bands.Length==2 && Full(wall,spec.Pilot) &&
                            Near(wall.Low,rear?0:z) && Near(wall.High,rear?z:stock) &&
                            Near(tip.Low,rear?z:z-spec.TipHeight) && Near(tip.High,rear?z+spec.TipHeight:z) &&
                            Near(rear?tip.TopLeft:tip.Left,center) && Near(rear?tip.TopRight:tip.Right,center) &&
                            Near(rear?tip.Left:tip.TopLeft,wall.Left) && Near(rear?tip.Right:tip.TopRight,wall.Right));
                        continue;
                    }
                    if(spec.Type==BoreGeometry.Kind.Blind){
                        Need(bands.Length==1 && Full(low,spec.Pilot) &&
                            Near(low.Low,rear?0:z) && Near(low.High,rear?z:stock));
                        Add(rear?"rear":"front",rear?Rear():Front(),rear?Ceiling():Floor(),spec.Depth);
                        if(rear)Add("web",Ceiling(),At(stock,center,1,false),stock-spec.Depth);
                        else Add("web",At(0,center,1,false),Floor(),stock-spec.Depth);
                        continue;
                    }
                    Need(spec.Type==BoreGeometry.Kind.Counterbore && bands.Length==2 &&
                        Near(low.Low,0) && Near(low.High,z) && Near(top.Low,z) && Near(top.High,stock) &&
                        Full(rear?low:top,spec.Outer) && Full(rear?top:low,spec.Pilot));
                    Add("shoulder",rear?Rear():Front(),rear?Ceiling():Floor(),spec.Depth);
                    continue;
                }
                var targets=depths.Where(dep=>dep.Site==id).ToArray();
                Need(targets.Length==1 && bands.Length==targets[0].Layers.Length);
                var d=targets[0];
                switch(d.Type){
                    case Kind.FrontBlind:
                        Add("front",Front(),Floor(),d.FrontDepth);
                        Add("web",At(0,(top.Left+top.Right)/2,1,false),Floor(),d.Web);
                        break;
                    case Kind.RearBlind:
                        Add("rear",Rear(),Ceiling(),d.RearDepth);
                        Add("web",Ceiling(),At(stock,(low.Left+low.Right)/2,1,false),d.Web);
                        break;
                    case Kind.Opposed:
                        Add("front",Front(),Floor(),d.FrontDepth);
                        Add("rear",Rear(),Ceiling(),d.RearDepth);
                        Add("web",Ceiling(),Floor(),d.Web);
                        break;
                    case Kind.Stepped:
                        Need(low.Left>top.Left+Tol && low.Right<top.Right-Tol);
                        Add("shoulder",Front(),Floor(),d.ShoulderDepth);
                        break;
                    case Kind.Tee:
                        int bottom=At(low.Low,low.Left,1);
                        Add("front",Front(),bottom,d.FrontDepth);
                        Add("neck",Front(),At(top.Low,top.Left,-1),d.ShoulderDepth);
                        Add("web",At(0,(low.Left+low.Right)/2,1,false),bottom,d.Web);
                        break;
                    default:throw new InvalidDataException("G66 缺少剖面定位规则。");
                }
            }
            return result.ToArray();
        }
    }
}
