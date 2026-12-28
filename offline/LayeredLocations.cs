using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    // Physical coordinates stay positive on both faces. Projecting the rear
    // view reverses paper X only. Keep all targets until association checking.
    internal sealed class LayeredLocations {
        internal readonly int Site,Axis;
        internal readonly bool Back;
        internal readonly double Value;
        internal readonly Edge Edge;
        LayeredLocations(int site,bool back,int axis,Edge edge,double limit){
            Site=site;Back=back;Axis=axis;Edge=edge;
            var p=edge.Sweep==0?edge.A:edge.Center;
            Value=axis==0?p.X:p.Y;
            if(!(Value>1e-6 && Value<limit-1e-6))
                throw new InvalidDataException("G59 槽定位超出板内范围。");
        }
        internal static LayeredLocations[] Read(LayeredPlate plate){
            var targets=new List<LayeredLocations>();
            var lengths=LayeredLengths.Read(plate);
            for(int i=0;i<plate.Sites.Length;i++){
                var site=plate.Sites[i];
                void Add(Layer layer,bool back){
                    void X(Edge e)=>targets.Add(new LayeredLocations(i,back,0,e,plate.Width));
                    void Y(Edge e)=>targets.Add(new LayeredLocations(i,back,1,e,plate.Height));
                    if(layer.Arcs==1 || layer.Arcs==2){
                        var span=lengths.Single(s=>s.Site==i && s.Back==back);
                        if(!span.Open)X(span.First);
                        Y(span.First);
                        return;
                    }
                    Edge Side(bool vertical,double at){
                        double Coord(Point p)=>vertical?p.X:p.Y;
                        var hits=layer.Boundary.Where(e=>e.Sweep==0 &&
                            Math.Abs(Coord(e.A)-at)<1e-6 && Math.Abs(Coord(e.B)-at)<1e-6).ToArray();
                        if(hits.Length!=1)throw new InvalidDataException("G59 无法唯一识别轮廓定位边。");
                        return hits[0];
                    }
                    if(site.Type!=Kind.Dovetail)X(Side(true,layer.Center.X-layer.Length/2));
                    Y(Side(false,layer.Center.Y-layer.Width/2));
                    if(site.Type==Kind.Through && layer.Arcs==0){
                        X(Side(true,layer.Center.X+layer.Length/2));
                        Y(Side(false,layer.Center.Y+layer.Width/2));
                    }
                }
                if(site.Type!=Kind.RearBlind)Add(site.Layers.Last(),false);
                if(site.Type==Kind.RearBlind || site.Type==Kind.Opposed || site.Type==Kind.Stepped)
                    Add(site.Layers.First(),true);
            }
            return targets.ToArray();
        }
    }
}
