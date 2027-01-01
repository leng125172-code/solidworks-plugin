using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class LayerRecordCases {
    internal static void Run(Action<bool,string> assert){
        LayeredPlate Fixture(bool reverse=false,double dx=0,bool rear=false,double depth=5,double holeX=80,double inner=5,bool? left=null){
            var a=new Point(20+dx,20);var b=new Point(40+dx,20);
            var u=new Point(0,4);var v=new Point(4,0);
            var edges=new[]{new Edge(a+u,b+u),new Edge(b+u,b-u,b,Math.PI,b+v),
                new Edge(b-u,a-u),new Edge(a-u,a+u,a,Math.PI,a-v)};
            if(reverse)edges=edges.Reverse().Select(e=>new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid)).ToArray();
            var layer=new Layer(rear?0:16-depth,rear?depth:16,edges,100);
            var cut=new Cut(layer.Area*depth,new[]{layer});
            var bore=new BoreGeometry{X=holeX,Y=20,Size=new BoreGeometry.Spec(BoreGeometry.Side.Front,
                new[]{new HoleProfile.Section(0,3,14,14),new HoleProfile.Section(3,inner,10,10),
                    new HoleProfile.Section(inner,16,6,6)})};
            if(left.HasValue){
                var profile=new HoleProfile(16,new[]{new HoleProfile.Section(0,16,8.5,8.5)});
                var site=new HoleDesign.Site("T",bore.X,bore.Y,profile);
                var intent=new HoleDesign.Record(site,"A","R1",HoleDesign.Use.Thread,"D01","6H",10,1.5,16,left.Value);
                bore.Size=new BoreGeometry.Spec(new BoreGeometry.Spec(BoreGeometry.Kind.Through,
                    BoreGeometry.Side.Both,8.5,0,0),intent);
            }
            return new LayeredPlate(100,50,16,80000-cut.Volume-bore.Size.RemovedVolume(16),new[]{cut},new[]{bore});
        }
        var plate=Fixture();
        string Read(LayeredPlate p)=>LayerRecord.Create(p,"A","R1",14,2);
        var lh=Fixture(left:true);
        var rh=Fixture(left:false);
        assert(!lh.Matches(rh) && Read(lh)!=Read(rh),
            "left and right threads must differ even with identical pilot and revision");
        var record=Read(plate);
        // Frozen digest generated from the pre-arc Layers/1 fixture.
        assert(ScheduleSeal.Digest(record)=="v1-2F4F0A2932B3E9853D2CADE634BBCBE5658D072DEA2E90AEBE7519D8AD462AD1",
            "existing slot and stepped bore seal survives the arc-slot extension");
        ArcSeal(assert);
        assert(record==Read(Fixture(true,1e-9)),"record survives reversed traversal and numeric noise");
        assert(record!=Read(Fixture(dx:1)) && record!=Read(Fixture(rear:true)) &&
            record!=Read(Fixture(depth:6)),"same slot size, changed station, face or web");
        assert(record!=Read(Fixture(holeX:79)) && record!=Read(Fixture(inner:6)),
            "bore location and internal shoulder depth");
        assert(record!=LayerRecord.Create(plate,"A",null,14,2) &&
            record!=LayerRecord.Create(plate,"B","R1",14,2) && record!=LayerRecord.Create(plate,"A","R2",14,2) &&
            record!=LayerRecord.Create(plate,"A","R1",13,2) && record!=LayerRecord.Create(plate,"A","R1",14,1),
            "layer configuration, design stamp, count and display mode");
        assert(LayerRecord.Create(plate,"A|B","C",14,2)!=LayerRecord.Create(plate,"A","B|C",14,2),
            "delimiters in design fields");
        try{LayerRecord.Create(plate," ",null,14,2);assert(false,"empty config");}
        catch(InvalidDataException ex){assert(ex.Message.StartsWith("G73 "),"reject missing configuration");}
    }
    static void ArcSeal(Action<bool,string> assert){
        LayeredPlate Plate(double x=75,double y=60,double start=330,double sweep=110,
                           double width=8,double radius=40,double depth=15,bool reverse=false){
            var walls=ArcSlotCases.Sample(new Point(x,y),radius,width,start,sweep,depth);
            var area=radius*width*sweep*Math.PI/180+Math.PI*width*width/4;
            var arc=new ArcSlotProfile(depth,0,depth,area,area,area*depth,reverse?walls.Reverse().ToArray():walls);
            return LayeredPlate.FromArc(160,120,depth,160*120*depth-arc.Area*depth,arc);
        }
        string Record(LayeredPlate p)=>LayerRecord.Create(p,"A",null,9,2);
        var original=Plate();
        string stored=Record(original);
        var review=new LayeredReview(original.ArcSlots.Single());
        assert(review.Form=="圆弧槽" && review.Location=="圆心 75 / 60" && review.Faces=="贯穿，板厚 15" &&
            review.Web=="—" && review.Section=="主视、侧视" &&
            new[]{"分布 R40","槽宽 8","起角 330°","逆时针 110°","终角 80°"}.All(review.Size.Contains),
            "TC-SLOT-02 review shows stock-local origin, centreline arc, direction, width and through depth");
        assert(stored.StartsWith("Layers/2|") && stored==Record(Plate(reverse:true,x:75+1e-9)) &&
            Record(Plate(start:0))==Record(Plate(start:360-1e-9)),
            "arc seals survive wall order, coordinate noise and the zero crossing");
        foreach(var changed in new[]{Plate(x:76),Plate(y:61),Plate(start:331),Plate(sweep:111),
            Plate(width:8.2),Plate(radius:41),Plate(depth:16),Plate(start:80,sweep:250)}){
            assert(!original.Matches(changed) && ScheduleSeal.Digest(Record(changed))!=ScheduleSeal.Digest(stored),
                "reject stale arc centre, bearing, sweep, width, radius, depth or complementary trim");
        }
    }
}
