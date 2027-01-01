using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class EdgeNotchCases {
    internal static void Run(Action<bool,string> assert){
        // TC-SLOT-03. Explicit stock points rather than calling the production
        // projection helpers. Asymmetric stock catches width/height swaps.
        const double w=150,h=160,t=16,stock=w*h*t;
        var samples=new[]{
            ("右侧",new Point(122,130),new Point(150,130),new Point(117,130),new Point(150,160)),
            ("左侧",new Point(28,125),new Point(0,125),new Point(33,125),new Point(0,160)),
            ("上侧",new Point(48,132),new Point(48,160),new Point(48,127),new Point(150,160)),
            ("下侧",new Point(67,28),new Point(67,0),new Point(67,33),new Point(150,0))
        };
        Edge Reverse(Edge e)=>new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid);
        Edge[] Shape(Point c,Point mouth,Point tip){
            var n=mouth.X==c.X?new Point(5,0):new Point(0,5);
            return new[]{new Edge(c-n,c+n,c,Math.PI,tip),new Edge(mouth+n,c+n),
                new Edge(mouth-n,mouth+n),new Edge(c-n,mouth-n)};
        }
        Cut Cutout(Edge[] edges,double low=0,double high=t)=>new Cut((28*10+12.5*Math.PI)*(high-low),
            new[]{new Layer(low,high,edges,w,h)});
        LayeredPlate Plate(params Cut[] cuts)=>new LayeredPlate(w,h,t,stock-cuts.Sum(c=>c.Volume),cuts);
        void Reject(string name,Action run){
            try{run();}
            catch(InvalidDataException ex){
                assert(ex.Message.StartsWith("G51 ") || ex.Message.StartsWith("S01 "),name);return;
            }
            assert(false,"accepted "+name);
        }
        var cuts=samples.Select(s=>Cutout(Shape(s.Item2,s.Item3,s.Item4))).ToArray();
        foreach(var (name,c,mouth,tip,corner) in samples){
            var edges=Shape(c,mouth,tip);
            var rails=new[]{edges[1],edges[3]};
            var arc=edges[0];
            bool vertical=mouth.X==c.X;
            bool Route(Edge[] lines)=>EdgeNotch.Candidate(w,h,lines,arc.B,arc.A,c,5);
            assert(Route(rails) && Route(rails.Reverse().Select(Reverse).ToArray()),name+" routed either winding");
            assert(!Route(rails.Take(1).ToArray()) && !Route(rails.Append(rails[0]).ToArray()),name+" bad rails");
            var p=Plate(Cutout(edges));
            var reversed=Plate(Cutout(edges.Reverse().Select(Reverse).ToArray()));
            assert(p.Matches(reversed) && LayerRecord.Create(p,"Plate",null,8,0)==
                LayerRecord.Create(reversed,"Plate",null,8,0),name+" seal stable across winding");
            var site=p.Sites.Single();
            var review=new LayeredReview(site);
            assert(review.Form==name+"开口槽" && review.Faces=="贯穿" &&
                site.Depth==16 && site.Web==0,name+" direction and depth");
            var width=LayeredWidths.Read(p).Single();
            assert(width.Axis==(vertical?'X':'Y') && width.Value==10 && rails.Any(width.A.Same) &&
                rails.Any(width.B.Same) && !width.A.Same(width.B),name+" transverse width between rails");
            var loc=LayeredLocations.Read(p).Single();
            assert(loc.Axis==(vertical?0:1) && loc.Value==(vertical?c.X:c.Y) && loc.Edge.Same(arc),name+" transverse datum");
            var length=LayeredLengths.Read(p).Single();
            assert(length.Open && length.Axis==(vertical?'Y':'X') && length.Value==33 &&
                length.First.Same(arc) && length.Mouth.Equals(mouth),name+" inward extent to far tangent");
            var lip=new Edge(edges[2].B,corner);
            assert(length.Supports(lip) && length.Supports(Reverse(lip)) && !length.Supports(edges[2]) &&
                !length.Supports(new Edge(edges[2].A,corner)) && !length.Supports(rails[0]) &&
                !length.Supports(new Edge(edges[2].B,corner+new Point(1,1))),name+" physical stock lip only");
            Reject(name+" blind",()=>Plate(Cutout(edges,1)));
            Reject(name+" rear blind",()=>Plate(Cutout(edges,0,15)));
            Reject(name+" wrong arc",()=>Plate(Cutout(Shape(c,mouth,c+(c-tip)))));
            Reject(name+" skewed arc",()=>Plate(Cutout(Shape(c,mouth,tip+new Point(.1,.1)))));
            Reject(name+" second stock contact",()=>Plate(Cutout(vertical?
                Shape(new Point(5,c.Y),new Point(5,mouth.Y),new Point(5,tip.Y)):
                Shape(new Point(c.X,5),new Point(mouth.X,5),new Point(tip.X,5)))));
            Reject(name+" wrong opening length",()=>Plate(Cutout(Shape(c,mouth+(c-mouth)*.1,tip))));
        }
        var all=Plate(cuts);
        assert(all.Sites.Length==4 && LayeredWidths.Read(all).Length==4 && LayeredLocations.Read(all).Length==4 &&
            LayeredLengths.Read(all).Length==4 && all.Matches(Plate(cuts.Reverse().ToArray())),"four independent notches");
        assert(cuts.Select(c=>LayerRecord.Create(Plate(c),"Plate",null,8,0)).Distinct().Count()==4,
            "notch direction and location remain distinguishable");
        Reject("top overlaps right",()=>Plate(cuts[0],Cutout(Shape(
            new Point(123,132),new Point(123,160),new Point(123,127)))));
        assert(EdgeNotch.Corner(new Edge(new Point(0,7),new Point(0,0)),0,0) &&
            EdgeNotch.Corner(new Edge(new Point(w,0),new Point(w,7)),0,w) &&
            EdgeNotch.Corner(new Edge(new Point(0,0),new Point(5,0)),1,0) &&
            EdgeNotch.Corner(new Edge(new Point(42,h),new Point(0,h)),1,h),"corner segments survive broken stock sides");
        assert(!EdgeNotch.Corner(new Edge(new Point(3,h),new Point(6,h)),1,h) &&
            !EdgeNotch.Corner(new Edge(new Point(w,0),new Point(w,10)),0,0) &&
            !EdgeNotch.Corner(new Edge(new Point(.8e-6,.8e-6),new Point(0,12)),0,0) &&
            !EdgeNotch.Corner(new Edge(new Point(0,h),new Point(9,h-1)),1,h),"invalid stock references rejected");
    }
}
