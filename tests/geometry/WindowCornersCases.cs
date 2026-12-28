using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class WindowCornersCases {
    internal static void Run(Action<bool,string> assert){
        const double left=18,right=72,bottom=12,top=38,thickness=8;
        bool Near(double x,double y)=>Math.Abs(x-y)<1e-6;
        // Traverse clockwise starting with the upper-left arc. Construct the
        // rails from the tangent endpoints so mismatched fillets shift both.
        Edge[] Loop(double[] r){
            Edge Arc(double x,double y,int sx,int sy,double radius){
                var c=new Point(x-sx*radius,y-sy*radius);
                var u=new Point(sx*radius,0);var v=new Point(0,sy*radius);
                var mid=c+(u+v)*(1/Math.Sqrt(2));
                return sx==sy?new Edge(c+v,c+u,c,Math.PI/2,mid):new Edge(c+u,c+v,c,Math.PI/2,mid);
            }
            var a=new[]{Arc(left,top,-1,1,r[0]),Arc(right,top,1,1,r[1]),
                Arc(right,bottom,1,-1,r[2]),Arc(left,bottom,-1,-1,r[3])};
            return a.SelectMany((e,i)=>new[]{e,new Edge(e.B,a[(i+1)%4].A)}).ToArray();
        }
        double Area(double[] r)=>(right-left)*(top-bottom)-(1-Math.PI/4)*r.Sum(x=>x*x);
        LayeredPlate Plate(Edge[] loop,double[] r){
            var layer=new SlotProfile.Layer(0,thickness,loop,90);
            var volume=Area(r)*thickness;
            return new LayeredPlate(90,50,thickness,90*50*thickness-volume,
                new[]{new LayeredPlate.Void(volume,new[]{layer})});
        }
        foreach(var r in new[]{new[]{3d,5,7,4},new[]{18d,4,8,6},new[]{3d,5,3,5},new[]{3d,3,3,6.5},new[]{4d,4,4,4}}){
            var edges=Loop(r);
            var uniform=r.Distinct().Count()==1;
            Edge Reverse(Edge e)=>new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid);
            var shuffled=new[]{4,1,7,0,6,3,2,5}.Select(i=>i%3==0?Reverse(edges[i]):edges[i]).ToArray();
            foreach(var loop in new[]{edges,edges.Reverse().Select(Reverse).ToArray(),shuffled}){
                var shape=new WindowCorners(loop);
                assert(Near(shape.Left,left) && Near(shape.Right,right) && Near(shape.Top,top) &&
                    Near(shape.Bottom,bottom) && Near(shape.Area,Area(r)),"X12 extents and exact corner losses");
                assert(shape.Uniform==uniform && shape.Radii.Length==4 && shape.Arcs.Length==4,
                    "X12 group only four equal corners");
                for(int i=0;i<4;i++)
                    assert(Near(shape.Radii[i],r[i]) && shape.Arcs[i].Same(edges[i*2]),"X12 clockwise from top left");
                var plate=Plate(loop,r);
                assert(plate.Matches(Plate(edges,r)) && !plate.NeedsBack,"X12 reordered through contour");
                var sizes=LayeredWidths.Read(plate);
                assert(sizes.Length==2 && sizes.Any(s=>s.Axis=='X' && Near(s.Value,54)) &&
                    sizes.Any(s=>s.Axis=='Y' && Near(s.Value,26)),"X12 actual flat widths");
                assert(LayeredLocations.Read(plate).Select(m=>m.Value).SequenceEqual(new[]{18d,12}) &&
                    LayeredSections.Read(plate).Length==0,"X12 lower left rails, no unnecessary section");
                var groups=LayeredRadius.Read(plate);
                assert(groups.Length==(uniform?1:4),"X12 radial mark count");
                if(uniform)continue;
                for(int i=0;i<4;i++){
                    var g=groups[i];
                    var region=g.TextRegion(new Point(0,0),1);
                    assert(region.W>0 && region.H>0 && (region.Center.X<0)==(i==0 || i==3) &&
                        (region.Center.Y>0)==(i<2),"X12 segregated text quadrants");
                    var label="R"+r[i].ToString(CultureInfo.InvariantCulture);
                    assert(g.Corners.Length==1 && g.Corners[0].Same(edges[i*2]) && Near(g.Radius,r[i]),
                        "X12 reference belongs to the correct corner");
                    assert(g.Matches(label) && !g.Matches("4-"+label) && !g.Matches("4-"+label+"贯穿") &&
                        !g.Matches("R99"),"X12 individual radius text");
                }
            }
        }
        var nominal=new[]{3d,5,7,4};
        var swapped=new[]{5d,3,7,4};
        assert(!Plate(Loop(nominal),nominal).Matches(Plate(Loop(swapped),swapped)),
            "X12 a corner swap changes the model despite identical removed volume");
        void Reject(string name,Action<Edge[]> mutate){
            var e=Loop(nominal);
            mutate(e);
            try{new WindowCorners(e);}
            catch(InvalidDataException){assert(true,name);return;}
            throw new Exception("X12 invalid contour accepted: "+name);
        }
        Reject("duplicate arc",e=>e[2]=e[0]);
        Reject("broken top rail",e=>e[1]=new Edge(e[1].A+new Point(.1,0),e[1].B));
        Reject("diagonal rail",e=>e[1]=new Edge(e[1].A,e[5].B));
        Reject("wrong sweep",e=>e[0]=new Edge(e[0].A,e[0].B,e[0].Center,Math.PI,e[0].Mid));
        Reject("opposite midpoint",e=>e[0]=new Edge(e[0].A,e[0].B,e[0].Center,e[0].Sweep,e[0].Center*2-e[0].Mid));
        Reject("shifted centre",e=>e[0]=new Edge(e[0].A,e[0].B,e[0].Center+new Point(.01,0),e[0].Sweep,e[0].Mid));
    }
}
