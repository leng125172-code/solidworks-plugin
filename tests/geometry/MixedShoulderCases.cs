using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class MixedShoulderCases {
    internal static void Run(Action<bool,string> assert){
        const double apex=16.403442;
        var a=new Point(30,10);var b=new Point(70,10);
        var c=new Point(70,30);var d=new Point(30,30);
        var rim=new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)};
        var pocket=new LayeredPlate.Void(8000,new[]{new SlotProfile.Layer(10,20,rim,100)});
        BoreGeometry Bore(double y,bool rear,double land){
            Ring At(double depth,double dia)=>new Ring(50,y,rear?depth:20-depth,dia);
            var walls=new[]{new Wall(At(0,14),At(land,14)),new Wall(At(land,14),At(7,8)),
                new Wall(At(7,8),At(14,8)),new Wall(At(14,8),At(apex,0))};
            return BoreGeometry.ForCallout(AxialProfiles.Classify(20,0,walls).Single(),true);
        }
        LayeredPlate Plate(double land=4){
            var bores=new[]{Bore(75,false,land),Bore(125,true,4)};
            return new LayeredPlate(100,160,20,312000-bores.Sum(h=>h.Size.RemovedVolume(20)),new[]{pocket},bores);
        }
        var plate=Plate();
        assert(plate.Matches(Plate()) && !plate.Matches(Plate(5)),"reopened shoulder spans versus land edit");
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"mixed-shoulder.properties"))
            .Select(line=>line.Split('=')).ToDictionary(row=>row[0],row=>row[1]);
        var design=HoleSchedule.Read(key=>fields[key],"Plate",2);
        var measured=plate.ModelBores(new double[3]);
        LayeredHoleSchedule.Apply(measured,20,design,"Plate");
        assert(measured.All(m=>m.Size.TipAngle==118) && BoreGeometry.NoteGroups(measured).Length==0,
            "shoulders use section witnesses instead of ordinary callouts");
        var cut=LayeredSections.Read(plate).Single();
        assert(cut.Faces==1 && Math.Abs(cut.Area-2690.772460)<1e-5 &&
            cut.MixedAxialBores.SequenceEqual(new[]{0,1}),"pocket and two compound profiles");
        var loop=new[]{(0d,0d),(118,0),(118,4),(121,7),(121,14),(125,apex),(129,14),(129,7),(132,4),(132,0),
            (160,0),(160,20),(82,20),(82,16),(79,13),(79,6),(75,20-apex),(71,6),(71,13),(68,16),(68,20),
            (30,20),(30,10),(10,10),(10,20),(0,20)}.Select(p=>new Point(p.Item1,p.Item2)).ToArray();
        LayeredHatchCheck.Check(cut,20,new[]{new LayeredHatchCheck.Face(cut.Area,new[]{loop})});
        var edges=loop.Select((p,i)=>new[]{p,loop[(i+1)%loop.Length]}).ToArray();
        var linear=LayeredDepthMarks.Read(plate,cut,edges);
        assert(linear.Length==2 && linear.All(m=>m.Site==0),"only pocket uses planar reference");
        foreach(int id in cut.MixedAxialBores){
            var marks=StepWitness.Read(cut,id,20,edges);
            assert(marks.Length==6 && marks.All(m=>m.Rear==(id==0)) &&
                marks.Where(m=>m.Diameter).Select(m=>m.Value).SequenceEqual(new[]{14d,8}) &&
                marks.Where(m=>m.DepthVertex!=null).Select(m=>m.Value).SequenceEqual(new[]{4d,14}) &&
                marks.Where(m=>m.Angular).Select(m=>Math.Round(m.Value,4)).SequenceEqual(new[]{90d,118}),
                "two diameters, two depths, shoulder and tip angles on correct face");
            var web=new AxialWitness(cut,id,20,edges);
            assert(web.Stock==(id==0?20:0) && web.At(loop[id==0?5:16]),"apex to opposite stock");
        }
        assert(LayeredDepthPlacement.Fits(cut,1) && !LayeredDepthPlacement.Fits(cut,.25),"legible shoulder profile");
        var lanes=cut.MixedAxialBores.SelectMany(id=>new[]{"land","pilot","web"}.Select(r=>
            LayeredDepthPlacement.Plan(cut,~id,r,1).First())).ToArray();
        assert(lanes.All(x=>lanes.Count(y=>Math.Abs(x-y)<6)==1),"independent compound depth columns");
        assert(NominalText.DrillReference(new[]{"(3.60)"},(20-apex)*.001,2) &&
            !NominalText.DrillReference(new[]{"(3.59)"},(20-apex)*.001,2) &&
            !NominalText.Matches(new[]{"(3.60)"},(20-apex)*.001,true),
            "round only verified apex references, keep ordinary dimensions strict");
        assert(StepWitness.DiameterText(new[]{"<MOD-DIAM>","14"},.014,false) &&
            !StepWitness.DiameterText(new[]{"14"},.014,false),"require actual diameter symbol");
        var zones=new SheetZones(594,420,3,Array.Empty<ReservedArea>());
        var sheet=LayeredSheet.Choose(100,160,20,true,594,420,zones,false,1);
        var plan=LayeredCutLayout.Plan(plate,sheet,594,420,zones);
        assert(plan!=null && plan.Length==1,"mixed compound sheet planning");
    }
}
