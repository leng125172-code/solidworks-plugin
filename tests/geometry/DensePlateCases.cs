using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class DensePlateCases {
    internal static void Run(Action<bool,string> assert){
        const double width=140,height=90,thickness=16;
        double unit=1/Math.Sqrt(2);
        var normal=new Point(-unit,unit);
        Cut Through(params Edge[] edges){
            var layer=new Layer(0,thickness,edges,width);
            return new Cut(layer.Area*thickness,new[]{layer});
        }
        Cut Slot(Point a,Point b,double radius){
            var delta=b-a;
            var u=delta*(radius/Math.Sqrt(delta.Dot(delta)));
            var v=new Point(-u.Y,u.X);
            return Through(new Edge(a+v,b+v),new Edge(b+v,b-v,b,Math.PI,b+u),
                new Edge(b-v,a-v),new Edge(a-v,a+v,a,Math.PI,a-u));
        }
        Cut Parallel(double distance)=>Slot(new Point(24,24)+normal*distance,new Point(56,56)+normal*distance,4);
        Edge Corner(double x,double y,int sx,int sy){
            var c=new Point(x,y);
            return new Edge(c+new Point(0,10*sy),c+new Point(10*sx,0),c,Math.PI/2,
                c+new Point(sx,sy)*(10*unit));
        }
        var window=Through(new Edge(new(90,20),new(110,20)),Corner(110,30,1,-1),
            new Edge(new(120,30),new(120,50)),Corner(110,50,1,1),
            new Edge(new(110,60),new(90,60)),Corner(90,50,-1,1),
            new Edge(new(80,50),new(80,30)),Corner(90,30,-1,-1));
        BoreGeometry Hole(Point p)=>new BoreGeometry{X=p.X,Y=p.Y,
            Size=new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,4,0,0)};
        LayeredPlate Build(Cut[] cuts,params BoreGeometry[] holes){
            double solid=width*height*thickness-cuts.Sum(c=>c.Volume)-holes.Sum(h=>h.Size.RemovedVolume(thickness));
            return new LayeredPlate(width,height,thickness,solid,cuts,holes);
        }
        void Reject(string label,Cut[] cuts,params BoreGeometry[] holes){
            try{Build(cuts,holes);}
            catch(InvalidDataException e) when(e.Message.StartsWith("G51 ",StringComparison.Ordinal)){
                assert(true,label);return;
            }
            assert(false,label);
        }

        // Both R4 slots span the same diagonal range. Their normal gap is 1 mm.
        var first=Parallel(0);
        var second=Parallel(9);
        var pair=Build(new[]{first,second});
        assert(pair.Sites.Length==2 && pair.Matches(Build(new[]{second,first})),
            "X16 overlapping boxes, parallel slots with positive web");
        Reject("tangent parallel sides",new[]{first,Parallel(8)});
        Reject("parallel sides cut into one another",new[]{first,Parallel(7.9)});
        Reject("crossing slots",new[]{first,Slot(new(24,56),new(56,24),4)});
        Reject("narrow slot completely enclosed",new[]{first,Slot(new(32,32),new(48,48),2)});
        Reject("small slot inside window",new[]{window,Slot(new(90,30),new(110,50),2)});

        // Both hole centres lie inside the relevant box. The R2 hole at (81,21)
        // clears the R10 corner centred at (90,30) by 9*sqrt(2)-12 mm.
        var nearSlot=Hole(new(50,30));
        var nearCorner=Hole(new(81,21));
        assert(Build(new[]{first},nearSlot).Bores.Length==1,"X16 bore in free diagonal corner");
        assert(Build(new[]{window},nearCorner).Bores.Length==1,"X16 bore outside trimmed corner");
        var dense=Build(new[]{window,second,first},nearSlot,nearCorner);
        assert(dense.Sites.Length==3 && dense.Bores.Length==2 &&
            dense.Matches(Build(new[]{first,second,window},nearCorner,nearSlot)),
            "X16 preserve both bores, two slots and rounded window in either order");
        var middle=new Point(40,40);
        var lowerLeft=new Point(90,30);
        Reject("hole tangent to oblique side",new[]{first},Hole(middle+normal*6));
        Reject("hole crosses oblique side",new[]{first},Hole(middle+normal*5.9));
        Reject("hole inside oblique slot",new[]{first},Hole(middle));
        Reject("hole tangent to circular cap",new[]{first},Hole(new Point(56,56)+new Point(unit,unit)*6));
        Reject("hole tangent to window fillet",new[]{window},Hole(lowerLeft-new Point(unit,unit)*12));
        Reject("hole intersects window fillet",new[]{window},Hole(lowerLeft-new Point(unit,unit)*11.9));
        Reject("hole inside rounded window",new[]{window},Hole(new(100,40)));
        Reject("hole tangent to straight side",new[]{window},Hole(new(78,40)));
    }
}
