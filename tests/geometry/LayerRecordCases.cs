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
}
