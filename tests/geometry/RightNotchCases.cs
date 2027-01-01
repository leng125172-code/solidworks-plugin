using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class RightNotchCases {
    internal static void Run(Action<bool,string> assert){
        // TC-SLOT-03. Use independent areas so a wrong semicircle or a missing
        // corner cannot pass by deriving the stock volume from the reader.
        const double width=150,height=160,t=16,stock=width*height*t;
        var tip=new Edge(new Point(122,135),new Point(122,145),new Point(122,140),Math.PI,new Point(117,140));
        var lower=new Edge(tip.A,new Point(width,135));
        var upper=new Edge(tip.B,new Point(width,145));
        var closure=new Edge(lower.B,upper.B); // removed stock only, never a dimension reference
        Cut Notch(double low=0,double high=t)=>new Cut((28*10+12.5*Math.PI)*(high-low),
            new[]{new Layer(low,high,new[]{closure,upper,tip,lower},width)});
        Cut Pocket(double x=57,double y=49,double low=10,double high=t){
            Edge Corner(int sx,int sy){
                var c=new Point(x+18+15*sx,y+11+8*sy);
                var a=new Point(3*sx,0);var b=new Point(0,3*sy);
                return new Edge(c+a,c+b,c,Math.PI/2,c+(a+b)*(1/Math.Sqrt(2)));
            }
            var tl=Corner(-1,1);var tr=Corner(1,1);var bl=Corner(-1,-1);var br=Corner(1,-1);
            var edges=new[]{tl,tr,bl,br,new Edge(tl.B,tr.B),new Edge(bl.B,br.B),
                new Edge(tl.A,bl.A),new Edge(tr.A,br.A)};
            return new Cut((36*22-9*(4-Math.PI))*(high-low),new[]{new Layer(low,high,edges,width)});
        }
        LayeredPlate Plate(params Cut[] cuts)=>new LayeredPlate(width,height,t,stock-cuts.Sum(c=>c.Volume),cuts);
        void CheckNotch(LayeredPlate p){
            var site=p.Sites.Single(s=>s.Layers.Single().Open);
            var size=LayeredWidths.Read(p).Single(s=>s.Site==0);
            var length=LayeredLengths.Read(p).Single();
            var location=LayeredLocations.Read(p).Single(d=>d.Site==0);
            assert(site.Type==Kind.Through && site.Depth==16 && site.Web==0,"B03 through stock");
            assert(size.Axis=='Y' && size.Value==10 && !size.Back &&
                ((size.A.Same(lower) && size.B.Same(upper)) || (size.A.Same(upper) && size.B.Same(lower))),
                "B03 width uses actual rails");
            assert(length.Open && !length.Back && length.Axis=='X' && length.Value==33 &&
                length.First.Same(tip) && length.Second.Equals(default(Edge)),"B03 stock to arc extreme");
            assert(location.Axis==1 && location.Value==140 && !location.Back && location.Edge.Same(tip),
                "B03 only Y at the semicircle centre");
        }
        void CheckPocket(LayeredPlate p){
            int i=p.Sites.Length-1;
            var site=p.Sites[i];
            var radius=LayeredRadius.Read(p).Single();
            var sides=LayeredWidths.Read(p).Where(d=>d.Site==i).OrderBy(d=>d.Axis).ToArray();
            var locations=LayeredLocations.Read(p).Where(d=>d.Site==i).OrderBy(d=>d.Axis).ToArray();
            assert(site.Type==Kind.FrontBlind && site.Depth==6 && site.Web==10,"R3 front depth and web");
            assert(!radius.Back && !radius.Through && radius.Corners.Length==4 && radius.Matches("4-R3") &&
                !radius.Matches("4-R3贯穿") && !radius.Matches("4-R4"),"R3 blind corner group");
            assert(sides.Length==2 && sides[0].Axis=='X' && sides[0].Value==36 &&
                sides[1].Axis=='Y' && sides[1].Value==22,"R3 rectangle spans");
            assert(locations.Length==2 && locations[0].Axis==0 && locations[0].Value==57 &&
                locations[1].Axis==1 && locations[1].Value==49,"R3 lower left datum");
        }
        var notch=Plate(Notch());var pocket=Plate(Pocket());var both=Plate(Pocket(),Notch());
        CheckNotch(notch);CheckPocket(pocket);CheckNotch(both);CheckPocket(both);
        assert(LayeredRadius.Read(notch).Length==0 && LayeredLengths.Read(pocket).Length==0 &&
            both.Sites.Length==2 && both.Matches(Plate(Notch(),Pocket())),"independent features and order");
        assert(!both.Matches(Plate(Notch(),Pocket(low:9))) && !both.Matches(Plate(Notch(),Pocket(low:0,high:6))),
            "changed pocket depth or entry face invalidates review");
        void Reject(string label,params Cut[] cuts){
            try{Plate(cuts);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("G51 ",StringComparison.Ordinal),label);return;}
            assert(false,"accepted "+label);
        }
        Reject("front blind notch",Notch(low:1));
        Reject("rear blind notch",Notch(high:15));
        Reject("pocket reaching edge",Pocket(x:114));
        Reject("pocket intersecting notch",Notch(),Pocket(x:100,y:129));
        Reject("duplicated notch",Notch(),Notch());
        Reject("notch volume missing semicircle",new Cut(28*10*t,Notch().Layers));
    }
}
