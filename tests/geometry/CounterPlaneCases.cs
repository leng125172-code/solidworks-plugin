using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class CounterPlaneCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string code="H32"){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        BoreGeometry Counter(Side side,double y=45,double outer=13,double depth=5,double tip=0)=>
            new BoreGeometry{X=15,Y=y,Size=new Spec(Kind.Counterbore,side,7,outer,depth,tip)};
        var taper=new BoreGeometry{X=75,Y=45,Size=new Spec(Kind.Taper,Side.Front,8,10,20)};
        foreach(bool rear in new[]{false,true})foreach(bool vertical in new[]{false,true}){
            var counter=Counter(rear?Side.Rear:Side.Front);
            var bores=new[]{counter,taper}.Select(b=>vertical?new BoreGeometry{X=b.Y,Y=b.X,Size=b.Size}:b).ToArray();
            var cut=LayeredSections.DrillCuts(120,90,20,bores,vertical).Single();
            double length=vertical?90:120;
            assert(cut.Area==length*20-170-180 && cut.Faces==3 && cut.Crossings.SequenceEqual(new[]{~0,~1}),
                "H13 counterbore and taper divide stock once each");
            assert(cut.Targets.Single()==1 && StepWitness.Count(cut)==2 && !counter.Size.NeedsSection,
                "H04/H05 retain main-view callout only");
            var mouth=cut.Voids.Single(v=>v.Site==~0 && v.Left==8.5);
            var pilot=cut.Voids.Single(v=>v.Site==~0 && v.Left==11.5);
            assert(mouth.Low==(rear?0:15) && mouth.High==(rear?5:20) && mouth.Area==65 &&
                pilot.Low==(rear?5:0) && pilot.High==(rear?20:15) && pilot.Area==105,
                "counterbore recess and pilot split at the shoulder");
            Face[] Material(bool back){
                double low=back?6.5:3.5,high=back?3.5:6.5,z=back?5:15;
                var left=new[]{new Point(0,0),new Point(15-low,0),new Point(15-low,z),
                    new Point(15-high,z),new Point(15-high,20),new Point(0,20)};
                var middle=new[]{new Point(15+low,0),new Point(71,0),new Point(70,20),
                    new Point(15+high,20),new Point(15+high,z),new Point(15+low,z)};
                var right=new[]{new Point(79,0),new Point(length,0),new Point(length,20),new Point(80,20)};
                return new[]{new Face(215,new[]{left}),new Face(1025,new[]{middle}),
                    new Face((length-75)*20-90,new[]{right})};
            }
            LayeredHatchCheck.Check(cut,20,Material(rear));
            Reject(()=>LayeredHatchCheck.Check(cut,20,Material(!rear)),"G65");
        }
        LayeredSections Cut(BoreGeometry b)=>new LayeredSections(120,20,45,new[]{taper,b});
        foreach(double y in new[]{45.1,48.5,50,51.5})Reject(()=>Cut(Counter(Side.Front,y)));
        var outside=Cut(Counter(Side.Rear,52));
        assert(outside.Crossings.Single()==~0 && outside.Area==2220,"nearby recess outside the cut");
        Reject(()=>Cut(Counter(Side.Both)));
        Reject(()=>Cut(Counter(Side.Rear,outer:7)));
        Reject(()=>Cut(Counter(Side.Front,depth:0)));
        Reject(()=>Cut(Counter(Side.Front,depth:20)));
        Reject(()=>Cut(Counter(Side.Rear,tip:1)));
        Reject(()=>new LayeredSections(120,20,45,new[]{Counter(Side.Rear)}));
    }
}
