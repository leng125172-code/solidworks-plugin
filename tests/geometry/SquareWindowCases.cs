using System;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class SquareWindowCases {
    internal static void Run(Action<bool,string> assert){
        foreach(var mouth in new[]{-.006,.010}){
            var plate=new WindowEntrances();
            plate.ObserveRing(mouth,-.006,.010,false);
            plate.ObserveRing(.002,-.006,.010,true);
            plate.Observe(false,2,3,3);
            assert(!plate.HasRoundOpening,"outer rim, internal shoulder and slot are not a plate mouth");
            plate.ObserveRing(mouth,-.006,.010,true);
            plate.ObserveRing(.001,-.006,.010,false);
            assert(plate.HasRoundOpening,"either stock face can trigger a missing callout check");
        }
        var entrances=new WindowEntrances();
        foreach(bool back in new[]{false,true}){
            entrances.Observe(back,0,4);

            entrances.Observe(back,4,4,4,4,4);
        }
        assert(!entrances.NeedsLayers,"preserve through holes and one equal window");
        var slots=new WindowEntrances();
        slots.Observe(false,0,4);
        slots.Observe(false,2,4,4);
        assert(!slots.NeedsLayers,"plain slots and holes retain original route");
        var stepped=new[]{(50d,75d,8d),(50d,75d,6d),(50d,75d,4d)};
        assert(!new WindowEntrances().Route(true,stepped),"hole-only plate stays on its own path");
        foreach(var opening in new[]{slots,entrances}){
            assert(opening.Route(true,Array.Empty<(double,double,double)>()),"mixed taper or drill point");
            assert(opening.Route(false,stepped),"mixed three-stage bore");
        }
        var plain=new[]{stepped[0],stepped[0],(55d,75d,4d)};
        var counterbore=new[]{stepped[0],stepped[1],stepped[1],(55d,75d,4d)};
        slots.Observe(true,2,4,4);
        slots.ObserveRing(-.006,-.006,.010);
        slots.ObserveRing(.010,-.006,.010);
        assert(!slots.Route(false,plain),"slot plus distinct through bores and repeated radii stay on plain route");
        assert(slots.Route(false,plain,true),"scheduled through bores with slot require design-aware route");
        assert(slots.Route(false,counterbore),"slot plus two coaxial radii needs layered route");
        assert(!entrances.Route(false,counterbore),"one equal rounded window retains existing counterbore route");
        var holesOnly=new WindowEntrances();
        holesOnly.ObserveRing(.004,-.006,.010);
        assert(!holesOnly.Route(false,counterbore,true),"scheduled counterbore without slots remains on hole route");
        foreach(double floor in new[]{-.004,.008}){
            var blind=new WindowEntrances();
            blind.ObserveRing(floor,-.006,.010);
            blind.Observe(false,2,4,4);
            blind.Observe(true,2,4,4);
            blind.ObserveRing(.010,-.006,.010);
            assert(blind.Route(false,plain),"slot with an interior circular floor retains front or rear depth evidence");
        }
        slots.Observe(false,4,4,4,4,4);
        slots.Observe(true,4,4,4,4,4);
        assert(slots.NeedsLayers,"X15 slot plus equal window");
        entrances.Observe(false,4,4,4,4,4);
        entrances.Observe(true,4,4,4,4,4);
        assert(entrances.NeedsLayers,"two separately closed windows");
        foreach(bool back in new[]{false,true}){
            var pocket=new WindowEntrances();
            pocket.Observe(back,4);
            assert(pocket.NeedsLayers,"all planar pocket on either face");
            pocket.Observe(!back,4);
            assert(pocket.NeedsLayers,"straight through window without cylinders");
            var rounded=new WindowEntrances();
            rounded.Observe(back,4,3,3,3,5);
            rounded.Observe(!back,4,3,5,3,3);
            assert(rounded.NeedsLayers,"unequal window on both faces");
        }
        const double stock=120*70*16;
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        LayeredPlate Plate(params Cut[] cuts)=>new LayeredPlate(120,70,16,stock-cuts.Sum(c=>c.Volume),cuts);
        Cut Square(double right=50,double low=0,double high=16){
            var a=new Point(10,10);var b=new Point(right,10);
            var c=new Point(right,34);var d=new Point(10,34);
            var edges=new[]{new Edge(b,a),new Edge(c,d),new Edge(a,d),new Edge(b,c)};
            return new Cut((high-low)*(right-10)*24,new[]{new Layer(low,high,edges,120)});
        }
        Cut Rounded(){
            Edge Arc(double x,double y,int i,int j){
                var center=new Point(x,y);
                return new Edge(center+new Point(4*i,0),center+new Point(0,4*j),center,
                    Math.PI/2,center+new Point(i,j)*(4/Math.Sqrt(2)));
            }
            var edges=new[]{Arc(74,28,-1,1),Arc(102,28,1,1),Arc(102,14,1,-1),Arc(74,14,-1,-1),
                new Edge(new Point(74,10),new Point(102,10)),new Edge(new Point(74,32),new Point(102,32)),
                new Edge(new Point(70,14),new Point(70,28)),new Edge(new Point(106,14),new Point(106,28))};
            return new Cut((36*22-4*16+16*Math.PI)*16,new[]{new Layer(0,16,edges,120)});
        }
        void Locations(LayeredPlate plate,int site,bool back,double[] xs,double[] ys){
            var locations=LayeredLocations.Read(plate).Where(m=>m.Site==site).ToArray();
            assert(locations.All(m=>m.Back==back && plate.Sites[site].Layers.Single().Boundary.Any(m.Edge.Same)),
                "window location uses its own opening face and physical rails");
            foreach(int axis in new[]{0,1}){
                var group=locations.Where(m=>m.Axis==axis).OrderBy(m=>m.Value).ToArray();
                assert(group.Select(m=>m.Value).SequenceEqual(axis==0?xs:ys) &&
                    group.All(m=>m.Edge.Sweep==0 && (axis==0?
                        Near(m.Edge.A.X,m.Value) && Near(m.Edge.B.X,m.Value):
                        Near(m.Edge.A.Y,m.Value) && Near(m.Edge.B.Y,m.Value))),"window coordinate references");
            }
        }
        void Sizes(LayeredPlate plate,int site,bool back,double w,double h){
            var sizes=LayeredWidths.Read(plate).Where(s=>s.Site==site).ToArray();
            assert(sizes.Length==2 && sizes.All(s=>s.Back==back) && sizes.Single(s=>s.Axis=='X').Value==w &&
                sizes.Single(s=>s.Axis=='Y').Value==h,"window sizes and opening side");
        }
        var square=Plate(Square());
        assert(square.Sites.Single().Type==Kind.Through && !square.NeedsBack &&
            LayeredRadius.Read(square).Length==0 && LayeredDepths.Read(square).Length==0 &&
            LayeredSections.Read(square).Length==0,"X11 through, no invented radius, depth or cut");
        Locations(square,0,false,new[]{10d,50},new[]{10d,34});

        var refWidth=LayeredWidths.Read(square).Single();
        assert(refWidth.ThroughLabel && refWidth.Reference && refWidth.Axis=='X' && refWidth.Value==40,
            "X11 one reference width, no redundant driving height");
        foreach(var parts in new[]{new[]{"(40) 贯穿"},new[]{"(","40",")","贯穿"},new[]{"(40.00 贯穿)"}})
            assert(NominalText.Through(parts,.04,true) && !NominalText.Through(parts,.04,false),"X11 through width display");
        foreach(var parts in new[]{new[]{"(40)"},new[]{"(4","0)贯穿"},new[]{"(41)贯穿"},new[]{"(40未贯穿)"},new[]{"40贯穿"}})
            assert(!NominalText.Through(parts,.04,true),"X11 ambiguous reference text");

        // The bottom line of each window has the same ordinate, but different native edges.
        var mixed=Plate(Square(),Rounded());
        assert(LayeredCutCheck.Required(mixed,Array.Empty<LayeredCutLayout>()).Length==0,"through windows need no depth section");
        BoreGeometry Hole(double x,double y=55,BoreGeometry.Side face=BoreGeometry.Side.Both)=>new BoreGeometry{
            X=x,Y=y,Size=face==BoreGeometry.Side.Both?new BoreGeometry.Spec(BoreGeometry.Kind.Through,face,8,0,0):
                new BoreGeometry.Spec(BoreGeometry.Kind.Counterbore,face,6,10,4)};
        LayeredPlate Combine(double delta,params BoreGeometry[] holes){
            var cuts=new[]{Square(),Rounded()};
            return new LayeredPlate(120,70,16,stock-cuts.Sum(c=>c.Volume)-holes.Sum(h=>h.Size.RemovedVolume(16))+delta,cuts,holes);
        }
        var frontHole=Hole(50,55,BoreGeometry.Side.Front);
        var rearHole=Hole(85,55,BoreGeometry.Side.Rear);
        var combo=Combine(0,Hole(10),frontHole,rearHole);
        var model=combo.ModelBores(new[]{-.06,.01,-.08});
        assert(combo.NeedsBack && !Combine(0,frontHole).NeedsBack && model[0].X==-50 && model[2].X==25 &&
            model.All(h=>h.Y==65),"X15 model origin and rear view");
        assert(combo.Matches(Combine(0,rearHole,frontHole,Hole(10))) && !combo.Matches(Combine(0,Hole(11),frontHole,rearHole)) &&
            !combo.Matches(Combine(0,Hole(10),frontHole,Hole(85,55,BoreGeometry.Side.Front))),"X15 order, motion and face");
        {
            var axial=LayeredSections.Read(combo).Single();
            assert(Near(axial.Start.X,0) && Near(axial.Start.Y,55) && Near(axial.End.X,120) && Near(axial.End.Y,55) &&
                axial.Faces==4 && Near(axial.Area,1568) && axial.Voids.Length==5 &&
                axial.Crossings.SequenceEqual(new[]{~0,~1,~2}) && axial.Targets.OrderByDescending(i=>i).SequenceEqual(new[]{~1,~2}),
                "X15 one shared axial cut, through hole splits material but needs no shoulder");
            Point[] Witness(double x,double end,double z)=>new[]{new Point(x,z),new Point(end,z)};
            var edges=new[]{Witness(82,80,4),Witness(14,45,16),Witness(53,80,0),Witness(45,47,12)};
            var refs=LayeredDepthMarks.Read(combo,axial,edges);
            assert(refs.Length==2 && refs.All(m=>m.Reference && m.Role=="shoulder" && Near(m.Value,4)) &&
                refs.Any(m=>m.Site==~1 && m.First==1 && m.Second==3 && Near(m.Z,14)) &&
                refs.Any(m=>m.Site==~2 && m.First==2 && m.Second==0 && Near(m.Z,2)),
                "X15 equal front and rear reference depths use their own land and shoulder");
            assert(LayeredDepthPlacement.Fits(axial,1) &&
                refs.All(m=>LayeredDepthPlacement.Plan(axial,m.Site,m.Role,1).Length>0) &&
                LayeredDepthPlacement.Plan(axial,~0,"shoulder",1).Length==0,
                "X15 allocate shoulder columns only to the two counterbores");
            foreach(var invalid in new[]{edges.Skip(1).ToArray(),edges.Concat(new[]{edges[3]}).ToArray(),
                new[]{Witness(80,82,12),edges[1],edges[2],edges[3]}}){
                try{LayeredDepthMarks.Read(combo,axial,invalid);assert(false,"X15 invalid shoulder accepted");}
                catch(System.IO.InvalidDataException ex){assert(ex.Message.StartsWith("G66 "),"X15 reject missing, duplicate or wrong-side shoulder");}
            }
        }
        // Y55 grazes the lower rim of the through bore at Y59. X60 is
        // clear between the windows, whereas X50 coincides with a wall.
        var tangent=Hole(10,59);
        var alternate=LayeredSections.Read(Combine(0,tangent,Hole(60,55,BoreGeometry.Side.Front))).Single();
        assert(Near(alternate.Start.X,60) && Near(alternate.End.X,60) &&
            alternate.Targets.SequenceEqual(new[]{~1}),"X15 use perpendicular section after tangent");
        try{LayeredSections.Read(Combine(0,tangent,frontHole));assert(false,"X15 accepted two blocked axes");}
        catch(System.IO.InvalidDataException ex){assert(ex.Message.Contains("G62 H2"),"X15 locate blocked counterbore");}
        var column=LayeredSections.Read(Combine(0,Hole(60,55,BoreGeometry.Side.Rear),
            Hole(60,15,BoreGeometry.Side.Front))).Single();
        assert(column.Targets.Length==2 && Near(column.Start.X,60) && Near(column.End.X,60),
            "X15 prefer shared column to separate rows");
        void Block(double delta,params BoreGeometry[] holes){
            try{Combine(delta,holes);}catch(System.IO.InvalidDataException){return;}
            assert(false,"X15 invalid hole accepted");
        }
        Block(1,frontHole);
        Block(0,Hole(4));
        Block(0,Hole(30,20));
        Block(0,Hole(10),Hole(18));
        Block(0,new BoreGeometry{X=10,Y=55,Size=new BoreGeometry.Spec(BoreGeometry.Kind.Blind,BoreGeometry.Side.Front,8,0,16)});
        var changed=Plate(Rounded(),Square(55));
        assert(mixed.Matches(Plate(Rounded(),Square())) && !mixed.Matches(changed),"X13 resize vs cut order");
        foreach(var p in new[]{mixed,changed}){
            int box=Array.FindIndex(p.Sites,s=>s.Layers[0].Arcs==0),round=1-box;
            Locations(p,box,false,new[]{10d,p==mixed?50d:55d},new[]{10d,34});
            Locations(p,round,false,new[]{70d},new[]{10d});
            assert(new LayeredReview(p.Sites[box]).Location=="左下边 10 / 10" &&
                new LayeredReview(p.Sites[round]).Location=="左下边 70 / 10",
                "X13 review follows datum edges when the opposite edge moves");
            Sizes(p,round,false,36,22);
            var radius=LayeredRadius.Read(p).Single();
            assert(radius.Matches("4-R4贯穿") && radius.Corners.All(c=>c.Center.X>=74) &&
                radius.Corners.All(c=>p.Sites[round].Layers[0].Boundary.Any(c.Same)),
                "X13 changing square width preserves four references on the other opening");
        }

        foreach(bool rear in new[]{false,true}){
            var p=Plate(rear?Square(high:10):Square(low:6));
            var type=rear?Kind.RearBlind:Kind.FrontBlind;
            assert(!p.Matches(square) && p.NeedsBack==rear && p.Sites.Single().Type==type &&
                LayeredRadius.Read(p).Length==0 && !new LayeredReview(p.Sites[0]).Faces.Contains("贯穿"),
                "X14 blind opening never described as through");
            Locations(p,0,rear,new[]{10d},new[]{10d});
            assert(new LayeredReview(p.Sites[0]).Location=="左下边 10 / 10",
                "X14 front and rear review use the same physical stock coordinates");
            Sizes(p,0,rear,40,24);
            assert(LayeredWidths.Read(p).All(m=>!m.Reference && !m.ThroughLabel),"blind pocket is not through");
            var depth=LayeredDepths.Read(p).Single();
            assert(depth.Type==type && depth.Web==6 && depth.FrontDepth==(rear?0:10) &&
                depth.RearDepth==(rear?10:0) && depth.Layers.Single().LowWidth==24,
                "X14/P09 40 by 24 pocket leaves 6 mm behind the floor");
            var section=LayeredSections.Read(p).Single();
            var band=section.Voids.Single();
            assert(section.Targets.Single()==0 && section.Faces==1 && Near(section.Area,70*16-24*10) &&
                Near(band.Left,10) && Near(band.Right,34) && band.Low==(rear?0:6) && band.High==(rear?10:16),
                "X14/P09 one section face, floor height and removed area");
            Point[] Rail(double x,double z,double end)=>new[]{new Point(x,z),new Point(end,z)};
            var marks=LayeredDepthMarks.Read(p,section,new[]{Rail(0,rear?0:16,10),Rail(10,rear?10:6,34),Rail(0,rear?16:0,70)});
            assert(marks.Length==2 && marks.Single(m=>m.Reference).Value==6 &&
                marks.Any(m=>!m.Reference && m.Role==(rear?"rear":"front") && m.Value==10),
                "X14/P09 depth dimension and remaining wall reference");
        }
    }
}
