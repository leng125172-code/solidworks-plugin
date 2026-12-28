using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class MixedSinkCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(string code,string label,Action run){
            try{run();throw new Exception("accepted "+label);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith(code+" ",StringComparison.Ordinal),label);}
        }
        var a=new Point(30,10);var b=new Point(70,10);
        var c=new Point(70,30);var d=new Point(30,30);
        var rim=new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)};
        var pocket=new LayeredPlate.Void(8000,new[]{new SlotProfile.Layer(6,16,rim,100)});
        double depth=Math.Round(4/Math.Sqrt(3),6);
        LayeredPlate Plate(double x=50,Side side=Side.Rear,double outer=14,double z=0){
            var holes=new[]{
                new BoreGeometry{X=50,Y=60,Size=new BoreGeometry.Spec(Kind.Countersink,Side.Front,6,12,3)},
                new BoreGeometry{X=x,Y=90,Size=new BoreGeometry.Spec(Kind.Countersink,side,6,outer,z==0?depth:z)}
            };
            return new LayeredPlate(100,120,16,184000-holes.Sum(h=>h.Size.RemovedVolume(16)),new[]{pocket},holes);
        }
        var plate=Plate();
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"mixed-sink.properties"))
            .Select(line=>line.Split('=')).ToDictionary(row=>row[0],row=>row[1]);
        var design=HoleSchedule.Read(key=>fields[key],"Plate",2);
        var measured=plate.ModelBores(new double[3]);
        LayeredHoleSchedule.Apply(measured,16,design,"Plate");
        assert(measured[0].Size.EntryAngle==120 && measured[1].Size.EntryAngle==90 &&
            measured[0].Size.Face==Side.Rear && plate.NeedsBack,"sink measured entrance faces and angles");
        var cut=LayeredSections.Read(plate).Single();
        assert(cut.Faces==3 && Math.Abs(cut.Area-1509.762396)<1e-5 &&
            cut.MixedAxialBores.SequenceEqual(new[]{0,1}),"shared cone and pocket trace");
        Face Island(double area,params (double X,double Z)[] pts)=>
            new Face(area,new[]{pts.Select(p=>new Point(p.X,p.Z)).ToArray()});
        var faces=new[]{
            Island(707.5,(0,0),(57,0),(57,13),(54,16),(30,16),(30,6),(10,6),(10,16),(0,16)),
            Island(374.881198,(63,0),(83,0),(87,depth),(87,16),(66,16),(63,13)),
            Island(427.381198,(97,0),(120,0),(120,16),(93,16),(93,depth))
        };
        LayeredHatchCheck.Check(cut,16,faces);
        var edges=faces.SelectMany(f=>f.Loops).SelectMany(loop=>loop.Select((p,i)=>
            new[]{p,loop[(i+1)%loop.Length]})).ToArray();
        var linear=LayeredDepthMarks.Read(plate,cut,edges);
        assert(linear.Length==2 && linear.All(m=>m.Site==0),"cones must not create flat shoulders");
        var back=new AxialWitness(cut,0,16,edges);
        var front=new AxialWitness(cut,1,16,edges);
        assert(back.Sink && back.Stock==0 && back.At(new Point(93,depth)) &&
            front.Sink && front.Stock==16 && front.At(new Point(57,13)),"junction-to-entry witnesses");
        assert(LayeredDepthPlacement.Fits(cut,1) &&
            LayeredDepthPlacement.Plan(cut,~0,"sink",1).All(x=>x>97) &&
            LayeredDepthPlacement.Plan(cut,~1,"sink",1).All(x=>x<54) &&
            LayeredDepthPlacement.Plan(cut,~0,"web",1).Length==0,"depth stays beside selected junction");
        Reject("G65","reversed sink same area",()=>LayeredHatchCheck.Check(LayeredSections.Read(Plate(side:Side.Front)).Single(),16,faces));
        Reject("G66","wrong sink face",()=>LayeredDepthMarks.Read(Plate(side:Side.Front),cut,edges));
        Reject("G62","cut clips only outer cone",()=>LayeredSections.Read(Plate(55)));
        Reject("G51","no cone",()=>Plate(outer:6));
        Reject("G51","no pilot",()=>Plate(z:16));
        Reject("H35","missing junction",()=>new AxialWitness(cut,0,16,edges.Where(e=>!e.Any(back.At)).ToArray()));
    }
}
