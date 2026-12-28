using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class MixedStepCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(string code,Action run){
            try{run();throw new Exception("missing rejection "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code+" "),code+" "+e.Message);}
        }
        var a=new Point(30,10);var b=new Point(70,10);
        var c=new Point(70,30);var d=new Point(30,30);
        var rim=new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)};
        var pocket=new LayeredPlate.Void(8000,new[]{new SlotProfile.Layer(10,20,rim,100)});
        LayeredPlate Plate(double end=10,bool flip=false,double offset=0,double taperOffset=0,bool four=false){
            Ring At(double depth,double dia)=>new Ring(50+offset,75,20-depth,dia);
            var walls=new[]{new Wall(At(0,16),At(4,16)),new Wall(At(4,12),At(end,12)),
                new Wall(At(end,8),At(20,8))};
            if(four)walls=walls.Take(2).Concat(new[]{new Wall(At(end,10),At(14,10)),
                new Wall(At(14,8),At(20,8))}).ToArray();
            var cone=new Wall(new Ring(50+taperOffset,125,flip?20:0,12),new Ring(50+taperOffset,125,flip?0:20,8));
            var bores=AxialProfiles.Classify(20,0,walls.Append(cone)).Select(h=>BoreGeometry.ForCallout(h,true)).ToArray();
            return new LayeredPlate(100,160,20,312000-bores.Sum(h=>h.Size.RemovedVolume(20)),new[]{pocket},bores);
        }
        var plate=Plate();
        assert(plate.Matches(Plate()) && !plate.Matches(Plate(11)) && !plate.Matches(Plate(flip:true)) &&
            plate.NeedsBack && !Plate(flip:true).NeedsBack,"reopened steps, depth edit, taper reversal");
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"mixed-steps.properties"))
            .Select(line=>line.Split('=')).ToDictionary(row=>row[0],row=>row[1]);
        var design=HoleSchedule.Read(key=>fields[key],"Plate",2);
        var measured=plate.ModelBores(new double[3]);
        LayeredHoleSchedule.Apply(measured,20,design,"Plate");
        assert(measured[0].TipReview().Contains("锥度 1:5") && measured[1].TipReview().Contains("Ø12 深 10") &&
            BoreGeometry.NoteGroups(measured).Length==0,"section-only notes");
        var cut=LayeredSections.Read(plate).Single();
        assert(cut.Faces==3 && Math.Abs(cut.Area-2584)<1e-6 &&
            cut.MixedAxialBores.SequenceEqual(new[]{0,1}),"shared step and taper trace");
        Face Island(double area,params (double X,double Z)[] pts)=>
            new Face(area,new[]{pts.Select(p=>new Point(p.X,p.Z)).ToArray()});
        var faces=new[]{
            Island(1192,(0,0),(71,0),(71,10),(69,10),(69,16),(67,16),(67,20),(30,20),(30,10),(10,10),(10,20),(0,20)),
            Island(792,(79,0),(119,0),(121,20),(83,20),(83,16),(81,16),(81,10),(79,10)),
            Island(600,(131,0),(160,0),(160,20),(129,20))
        };
        LayeredHatchCheck.Check(cut,20,faces);
        Edge Arc(double x,double y,int i,int j){
            var center=new Point(x,y);
            return new Edge(center+new Point(4*i,0),center+new Point(0,4*j),center,
                Math.PI/2,center+new Point(i,j)*(4/Math.Sqrt(2)));
        }
        var outline=new[]{Arc(34,26,-1,1),Arc(66,26,1,1),Arc(66,14,1,-1),Arc(34,14,-1,-1),
            new Edge(new Point(34,10),new Point(66,10)),new Edge(new Point(34,30),new Point(66,30)),
            new Edge(new Point(30,14),new Point(30,26)),new Edge(new Point(70,14),new Point(70,26))};
        var window=new LayeredPlate.Void((800-64+16*Math.PI)*20,new[]{new SlotProfile.Layer(0,20,outline,100)});
        var open=new LayeredPlate(100,160,20,300697.463516,new[]{window},plate.Bores);
        var trace=LayeredSections.Read(open).Single();
        assert(trace.Faces==4 && Math.Abs(trace.Area-2384)<1e-6 && trace.MixedAxialBores.Length==2 &&
            !plate.Matches(open),"rounded through window breaks the pocket floor into two islands");
        LayeredHatchCheck.Check(trace,20,new[]{
            Island(200,(0,0),(10,0),(10,20),(0,20)),
            Island(792,(30,0),(71,0),(71,10),(69,10),(69,16),(67,16),(67,20),(30,20)),
            faces[1],faces[2]});
        var edges=faces.SelectMany(f=>f.Loops).SelectMany(loop=>loop.Select((p,i)=>
            new[]{p,loop[(i+1)%loop.Length]})).ToArray();
        var linear=LayeredDepthMarks.Read(plate,cut,edges);
        var taper=StepWitness.Read(cut,0,20,edges);
        var steps=StepWitness.Read(cut,1,20,edges);
        assert(taper.Length==2 && taper[0].BottomEnd && !taper[1].BottomEnd &&
            taper[0].Value==12 && taper[1].Value==8,"taper diameters at actual ends");
        assert(steps.Where(m=>m.Diameter).Select(m=>m.Value).SequenceEqual(new[]{16d,12,8}) &&
            steps.Where(m=>!m.Diameter).Select(m=>m.Value).SequenceEqual(new[]{4d,10}) &&
            steps.Last().Through && linear.Length==2 && linear.All(m=>m.Site==0),"nine section dimensions");
        assert(LayeredDepthPlacement.Fits(cut,1) && !LayeredDepthPlacement.Fits(cut,.25) &&
            LayeredDepthPlacement.Plan(cut,~0,"web",1).Length==0,"taper has no residual stock");
        var lanes=Enumerable.Range(0,2).Select(i=>LayeredDepthPlacement.Plan(cut,~1,
            LayeredDepthPlacement.StepRole(i),1).First()).ToArray();
        assert(lanes[1]<=lanes[0]-6 && lanes[0]<67,"two cumulative depths on same side");
        var more=LayeredSections.Read(Plate(four:true)).Single();
        assert(StepWitness.IsStep(more,1) && !StepWitness.IsShoulder(more,1) &&
            LayeredDepthPlacement.Plan(more,~1,LayeredDepthPlacement.StepRole(2),1).Length>0,
            "four straight stages differ from two cones and two cylinders");
        var off=LayeredSections.Read(Plate(offset:5));
        assert(off.Length==2 && off.Single(cut2=>cut2.Targets.Contains(0)).Faces==2,
            "partial step chord misses pilot and does not split material");
        Reject("G62",()=>LayeredSections.Read(Plate(taperOffset:3)));
        Reject("G65",()=>LayeredHatchCheck.Check(LayeredSections.Read(Plate(flip:true)).Single(),20,faces));
        Reject("G66",()=>LayeredDepthMarks.Read(Plate(11),cut,edges));
        Reject("H20",()=>LayeredHoleSchedule.Apply(Plate(11).ModelBores(new double[3]),20,design,"Plate"));
        var zones=new SheetZones(594,420,3,Array.Empty<ReservedArea>());
        var sheet=LayeredSheet.Choose(100,160,20,true,594,420,zones,false,1);
        var plan=LayeredCutLayout.Plan(plate,sheet,594,420,zones);
        assert(plan!=null && plan.Length==1,"mixed steps sheet planning");
    }
}
