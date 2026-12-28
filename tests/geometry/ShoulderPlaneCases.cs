using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class ShoulderPlaneCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        const double apex=16.403442;
        BoreGeometry Bore(bool back=false,double land=4,double end=7,double tip=apex){
            Ring At(double depth,double diameter)=>new Ring(105,15,back?depth:20-depth,diameter);
            var edges=new[]{new Wall(At(0,14),At(land,14)),new Wall(At(land,14),At(end,8)),
                new Wall(At(end,8),At(14,8)),new Wall(At(14,8),At(tip,0))};
            return ForCallout(AxialProfiles.Classify(20,0,edges.Reverse()).Single(),true);
        }
        LayeredSections Cut(BoreGeometry b,double y=15,double thickness=20)=>
            new LayeredSections(120,thickness,y,new[]{b});
        LayeredCutLayout[] Plan(LayeredSections cut,double w=420,double h=297)=>
            DrillLayout.Plan(new[]{cut},20,Array.Empty<Footprint>(),w,h,null,.75);
        foreach(bool back in new[]{false,true})foreach(bool vertical in new[]{false,true}){
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{Bore(back)},vertical).Single();
            double length=vertical?90:120,x=vertical?15:105;
            double area=length*20-(14*4+11*3+8*7+4*(apex-14));
            assert(Math.Abs(cut.Area-area)<1e-7 && cut.Faces==1 && cut.Voids.Length==4 &&
                cut.Targets.Single()==0 && cut.Crossings.Single()==~0,"H12 blind single island");
            var bands=cut.Voids.OrderBy(b=>back?b.Low:-b.High).ToArray();
            assert(bands.Select(b=>back?b.TopRight-b.TopLeft:b.Right-b.Left).SequenceEqual(new[]{14d,8,8,0}) &&
                bands.Select(b=>back?b.Right-b.Left:b.TopRight-b.TopLeft).SequenceEqual(new[]{14d,14,8,8}),
                "H12 mouth, shoulder, pilot, drill apex");
            assert(bands.Select(b=>Math.Round(back?b.High:20-b.Low,6)).SequenceEqual(new[]{4d,7,14,apex}),
                "H12 cumulative depths from large rim");
            Face[] Faces(bool fromRear,double flank=0,double shift=0){
                Point P(double u,double depth)=>new Point(u,fromRear?depth:20-depth);
                var loop=new[]{P(0,0),P(x-7,0),P(x-7,4-flank),P(x-4,7+flank),P(x-4,14),P(x+shift,apex),
                    P(x+4,14),P(x+4,7+flank),P(x+7,4-flank),P(x+7,0),P(length,0),P(length,20),P(0,20)};
                return new[]{new Face(area,new[]{loop})};
            }
            LayeredHatchCheck.Check(cut,20,Faces(back));
            // Each wrong contour preserves the expected total area.
            Reject(()=>LayeredHatchCheck.Check(cut,20,Faces(!back)),"G65");
            Reject(()=>LayeredHatchCheck.Check(cut,20,Faces(back,.5)),"G65");
            Reject(()=>LayeredHatchCheck.Check(cut,20,Faces(back,0,.5)),"G65");
            var plan=Plan(cut).Single();
            assert(plan.Scale==1 && plan.Box.Inside(plan.Center,length+72,92,0) &&
                !plan.Box.Inside(plan.Center,length+71,92,0) && !plan.Box.Inside(plan.Center,length+72,91,0),
                "H12 two depth rails, stock, two diameters, two angles");
        }
        assert(Plan(Cut(Bore()),120,120)==null,"H12 crowded section");
        assert(Plan(Cut(Bore(land:.6))).Single().Scale==2,"H12 enlarge short land");
        assert(Plan(Cut(Bore(end:13.4))).Single().Scale==2,"H12 enlarge short pilot");
        assert(Plan(Cut(Bore(tip:19.7))).Single().Scale==2,"H12 enlarge web");
        Reject(()=>Cut(Bore(),15.1),"H32");
        Reject(()=>Cut(Bore(true),21),"H32");
        Reject(()=>Cut(Bore(),22),"H32");
        Reject(()=>Cut(Bore(),thickness:apex),"H32");
        var malformed=Bore();
        malformed.Size.Steps[1]=new HoleProfile.Section(4,7,13,8);
        Reject(()=>Cut(malformed),"H32");
        var through=new BoreGeometry{X=75,Y=15,Size=new Spec(Kind.Through,Side.Both,6,0,0)};
        var mixed=new LayeredSections(120,20,15,new[]{through,Bore()});
        assert(mixed.Faces==2 && mixed.Targets.Single()==1 && Math.Abs(mixed.Area-2125.386232)<1e-7,
            "H12 aligned through bore divides stock only once");
    }
}
