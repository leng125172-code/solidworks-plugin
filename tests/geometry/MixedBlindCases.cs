using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;

internal static class MixedBlindCases {
    internal static void Run(Action<bool,string> assert){
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        void Reject(string code,string label,Action run){
            try{run();throw new Exception("accepted "+label);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith(code+" ",StringComparison.Ordinal),label);}
        }

        // X=50 crosses the pocket and both axes. The two drills open on opposite faces.
        var a=new Point(30,10);var b=new Point(70,10);
        var c=new Point(70,30);var d=new Point(30,30);
        var rim=new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)};
        var pocket=new LayeredPlate.Void(8000,new[]{new SlotProfile.Layer(6,16,rim,100)});
        BoreGeometry Hole(Side side,double y=60,double depth=5,double x=50,double tip=0,double outer=0)=>
            new BoreGeometry{X=x,Y=y,Size=new BoreGeometry.Spec(Kind.Blind,side,10,outer,depth,tip)};
        LayeredPlate Plate(params BoreGeometry[] holes)=>new LayeredPlate(100,120,16,
            100*120*16-8000-holes.Sum(h=>h.Size.RemovedVolume(16)),new[]{pocket},holes);
        var front=Hole(Side.Front);
        var rear=Hole(Side.Rear,90,8);
        var plate=Plate(front,rear);
        var cut=LayeredSections.Read(plate).Single();
        const double baseline=120*16-20*10;
        assert(plate.NeedsBack && !Plate(front).NeedsBack && cut.Faces==1 &&
            Near(cut.Area,baseline-10*5-10*8) && Near(cut.Start.X,50) && Near(cut.End.X,50) &&
            cut.Targets.SequenceEqual(new[]{0,~0,~1}),"pocket and two flat drills share one axial plane");
        // Bore IDs follow descending Y, not the order of input or section crossings.
        var top=cut.Voids.Single(v=>v.Site==~1);
        var bottom=cut.Voids.Single(v=>v.Site==~0);
        assert(Near(top.Left,55) && Near(top.Right,65) && Near(top.Low,11) && Near(top.High,16) &&
            Near(bottom.Left,85) && Near(bottom.Right,95) && Near(bottom.Low,0) && Near(bottom.High,8),
            "mixed flat drills retain their respective entry faces");

        Point[] Line(double x,double end,double z)=>new[]{new Point(x,z),new Point(end,z)};
        var edges=new[]{Line(10,0,16),Line(10,30,6),Line(30,55,16),Line(65,55,11),
            Line(65,120,16),Line(85,0,0),Line(85,95,8),Line(95,120,0)};
        var marks=LayeredDepthMarks.Read(plate,cut,edges);
        void Check(int id,string role,int first,int second,double value,bool reference){
            var mark=marks.Single(m=>m.Site==id && m.Role==role);
            assert(mark.First==first && mark.Second==second && Near(mark.Value,value) &&
                mark.Reference==reference,"mixed witnesses "+id+" "+role);
        }
        assert(marks.Length==6,"exactly one depth and web per blind feature");
        Check(0,"front",0,1,10,false);
        Check(0,"web",5,1,6,true);
        Check(~1,"front",2,3,5,true);
        Check(~1,"web",5,3,11,true);
        // Equal depth and web values still require different witnesses.
        Check(~0,"rear",5,6,8,true);
        Check(~0,"web",6,4,8,true);

        Reject("G66","missing rear floor",()=>LayeredDepthMarks.Read(plate,cut,
            edges.Where((e,i)=>i!=6).ToArray()));
        Reject("G66","ambiguous front floor",()=>LayeredDepthMarks.Read(plate,cut,
            edges.Concat(new[]{Line(55,65,11)}).ToArray()));
        Reject("G66","wrong floor at same height",()=>LayeredDepthMarks.Read(plate,cut,
            edges.Select((e,i)=>i==3?Line(56,66,11):e).ToArray()));
        Reject("G66","wrong entry face at half stock",()=>LayeredDepthMarks.Read(
            Plate(front,Hole(Side.Front,90,8)),cut,edges));

        var offset=LayeredSections.Read(Plate(Hole(Side.Front,x:53)));
        var chord=offset.Single(s=>s.Targets.Contains(0));
        var axial=offset.Single(s=>s.Targets.Contains(~0));
        assert(offset.Length==2 && chord!=axial && chord.Faces==1 && Near(chord.Area,baseline-8*5) &&
            Near(axial.Voids.Single(v=>v.Site==~0).Area,10*5),"offset chord requires a separate axial target");
        Reject("G62","tangent blind drill",()=>LayeredSections.Read(Plate(Hole(Side.Rear,x:55))));
        foreach(var invalid in new[]{Hole(Side.Both),Hole(Side.Front,depth:0),Hole(Side.Rear,depth:16),
            Hole(Side.Front,tip:1),Hole(Side.Rear,outer:12)})
            Reject("G51","invalid flat drill spec",()=>Plate(invalid));
    }
}
