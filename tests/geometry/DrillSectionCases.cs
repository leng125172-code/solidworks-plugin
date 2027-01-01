using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class DrillSectionCases {
    internal static void Run(Action<bool,string> assert){
        const double web=.001446342369;
        foreach(var text in new[]{"10","10.00","10,0"})
            assert(NominalText.ExactSectionNumber(new[]{text},.010) &&
                !NominalText.Matches(new[]{text},.010,true),"bare number requires audited section edges");
        foreach(var parts in new[]{new[]{"10","贯穿"},new[]{"1","0"},new[]{"10."},new[]{"10 mm"},new[]{"10e0"},
                new[]{"(10"},new[]{"+10"},new[]{"10.001"},new[]{"9.99"},new[]{"10.00贯穿"},new string[]{null},null})
            assert(!NominalText.ExactSectionNumber(parts,.010),"invalid bare web text");
        assert(!NominalText.ExactSectionNumber(new[]{"10.00"},.010001),"no drill rounding for edge pair");
        assert(NominalText.DrillReference(new[]{"(","1.45",")"},web,2),"bracketed rounded stock");
        assert(!NominalText.Matches(new[]{"(1.45)"},web,true),"ordinary reference remains exact");
        foreach(string wrong in new[]{"1.45","(1.44)","(1.4)","(1.45)贯穿","(1.4501)"})
            assert(!NominalText.DrillReference(new[]{wrong},web,2),"invalid web "+wrong);
        assert(!NominalText.DrillReference(new[]{"(0)"},.00003,1),"cannot present zero web");
        // H13 run 37: ShowParenthesis=true, DisplayReader reports the number only.
        foreach(var item in new[]{(1.446342369132863,"1.45"),(3.5965575238897558,"3.60"),
                                  (3.4999999999999996,"3.50"),(5.5965575238897562,"5.60")}){
            var text=new[]{item.Item2};
            assert(NominalText.DrillReference(text,item.Item1*.001,2,nativeParentheses:true) &&
                   !NominalText.DrillReference(text,item.Item1*.001,2) &&
                   !NominalText.Matches(text,item.Item1*.001,true),"native-only reference "+item.Item2);
        }
        assert(NominalText.DrillReference(new[]{"1,45"},web,2,true),"decimal comma native reference");
        foreach(var invalid in new[]{new[]{"1.44"},new[]{"1.450"},new[]{"1.45贯穿"},new[]{"1.45 mm"},
                new[]{"1.45)"},new[]{"(1.45"},new[]{"+1.45"},new[]{"1.45e0"},new[]{"1",".45"},
                new[]{"1.45","贯穿"},new string[]{null},Array.Empty<string>(),null})
            assert(!NominalText.DrillReference(invalid,web,2,true),"invalid native reference text");
        assert(!NominalText.DrillReference(new[]{"3.6"},.00359655752,2,true) &&
               !NominalText.DrillReference(new[]{"1.45"},web,3,true) &&
               !NominalText.DrillReference(new[]{"1.45"},web,-1,true) &&
               !NominalText.DrillReference(new[]{"0.00"},.0000001,2,true),"native reference precision");
        BoreGeometry Tap(double x,double y,bool rear=false)=>new BoreGeometry{X=x,Y=y,
            Size=new BoreGeometry.Spec(BoreGeometry.Kind.Blind,rear?BoreGeometry.Side.Rear:BoreGeometry.Side.Front,8.5,0,16,2.553658)};
        void Block(Action test,string label){
            try{test();assert(false,"accepted "+label);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("G65") || e.Message.StartsWith("H32"),label);}
        }
        foreach(bool rear in new[]{false,true})foreach(bool vertical in new[]{false,true}){
            var bore=Tap(75,15,rear);
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{bore},vertical).Single();
            double center=vertical?15:75,end=vertical?90:120;
            double area=20*end-8.5*(16+2.553658/2);
            assert(cut.Length==end && Math.Abs(cut.Area-area)<1e-8 && cut.Faces==1 &&
                cut.Targets.SequenceEqual(new[]{0}),"H11 section and remaining area");
            Point P(double x,double y)=>new Point(x,rear?20-y:y);
            Point[] Loop(double dx)=>new[]{P(0,0),P(end,0),P(end,20),P(center+4.25,20),
                P(center+4.25,4),P(center+dx,1.446342),P(center-4.25,4),P(center-4.25,20),P(0,20)};
            LayeredHatchCheck.Check(cut,20,new[]{new Face(area,new[]{Loop(0)})});
            var outline=Loop(0);
            var rims=outline.Select((p,i)=>new[]{p,outline[(i+1)%outline.Length]}).ToArray();
            var witness=new AxialWitness(cut,0,20,rims);
            assert(!witness.Sink && witness.At(P(center,1.446342)) && witness.Stock==(rear?20:0),
                "tip reference remains attached to opposite face");
            Block(()=>LayeredHatchCheck.Check(cut,20,new[]{new Face(area,new[]{Loop(.25)})}),"same-area shifted apex");
            Block(()=>LayeredHatchCheck.Check(cut,20,new[]{new Face(area,new[]{Loop(0).Where((p,i)=>i!=5).ToArray()})}),"missing apex");
        }
        var holes=new[]{Tap(15,15),Tap(50,15,true),new BoreGeometry{X=80,Y=15,
            Size=new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,6,0,0)}};
        var shared=LayeredSections.DrillCuts(120,90,20,holes,false).Single();
        assert(shared.Targets.Length==2 && shared.Faces==2 && shared.Voids.Length==5,"shared section and through bore");
        var offset=new[]{Tap(15,15),Tap(50,16)};
        Block(()=>LayeredSections.DrillCuts(120,90,20,offset,false),"off-axis conic");
        assert(LayeredSections.DrillCuts(120,90,20,offset,true).Length==2,"other direction avoids off-axis cut");
        Block(()=>LayeredSections.DrillCuts(120,90,20,new[]{Tap(15,15),Tap(60,19.25)},false),"tangent");
        Block(()=>LayeredSections.DrillCuts(120,90,20,new[]{Tap(15,15),Tap(22,15)},false),"overlapping openings");
    }
}
