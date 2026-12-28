using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;
using Spec=SWOffline.Layout.BoreGeometry.Spec;
using Section=SWOffline.Layout.HoleProfile.Section;
using Record=SWOffline.Layout.HoleDesign.Record;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Use=SWOffline.Layout.HoleDesign.Use;

internal static class LayeredHoleScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string pin="H1|-20|10|16|front|through|6|16|pin|6|0|0|H7|D1|0|0|0|-|-|-|-";
        const string thread="H2|0|10|16|front|through|5|16|thread|6|1|16|6H|D2|0|0|0|-|-|-|-";
        const string front="H3|20|10|16|front|through|6.6|16|plain|0|0|0||D3|0|0|0|-|-|-|11@6.8";
        const string rear="H4|40|10|16|back|through|6.6|16|plain|0|0|0||D4|0|0|0|-|-|-|11@6.8";
        Record[] Read(string last=rear){
            var rows=new[]{pin,thread,front,last};
            return HoleSchedule.Read(key=>key=="SWP_Holes"?"7|Plate|R1|4":
                rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],"Plate",4);
        }
        BoreGeometry At(double x,Spec size)=>new BoreGeometry{X=x,Y=10,Size=size};
        BoreGeometry[] Model()=>new[]{
            At(-20,new Spec(Kind.Through,Side.Both,6,0,0)),
            At(0,new Spec(Kind.Through,Side.Both,5,0,0)),
            At(20,new Spec(Kind.Counterbore,Side.Front,6.6,11,6.8)),
            At(40,new Spec(Kind.Counterbore,Side.Rear,6.6,11,6.8))
        };
        // X15 design data uses model XY, dimensions use the stock's minimum
        // corner. Independent STEP readback in tests/check_x15.py.
        {
            var properties=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"X15.properties"))
                .Select(row=>row.Split('=')).ToDictionary(parts=>parts[0],parts=>parts[1]);
            var design=HoleSchedule.Read(key=>properties[key],"Plate",5);
            var a=new Point(10,10);var b=new Point(45,10);var c=new Point(45,30);var d=new Point(10,30);
            var window=new SlotProfile.Layer(0,16,new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)},120);
            var slot=new SlotProfile.Layer(0,16,new[]{
                new Edge(new(65,15),new(95,15)),new Edge(new(95,25),new(65,25)),
                new Edge(new(65,15),new(65,25),new(65,20),Math.PI,new(60,20)),
                new Edge(new(95,15),new(95,25),new(95,20),Math.PI,new(100,20))
            },120);
            var local=Model().Append(At(60,new Spec(Kind.Through,Side.Both,8,0,0)))
                .Select(h=>new BoreGeometry{X=h.X+40,Y=h.Y+40,Size=h.Size}).Reverse().ToArray();
            var board=new LayeredPlate(120,80,16,132850.615625,new[]{slot,window}
                .Select(l=>new LayeredPlate.Void(l.Area*16,new[]{l})).ToArray(),local);
            var measured=board.ModelBores(new[]{-.04,-.04,-.008});
            LayeredHoleSchedule.Apply(measured,16+1e-14,design,"Plate");
            var cut=LayeredSections.Read(board).Single();
            assert(cut.Faces==6 && Math.Abs(cut.Area-1344.96)<1e-6 &&
                cut.Targets.SequenceEqual(new[]{~2,~3}) && cut.Start.Y==50,"X15 model-space design, local section");
            assert(board.Bores.All(h=>h.Size.Purpose==Use.Plain) &&
                measured.Select(h=>h.Size.Purpose).SequenceEqual(new[]{Use.Pin,Use.Thread,Use.Plain,Use.Plain,Use.Plain}),
                "X15 keep measured plate independent of scheduled annotations");
            var tapped=measured[1].Size;
            const string native="<hw-threaddesc>-<hw-threadclass><hw-thru>";
            const string rendered="M6X1-6H贯穿";
            assert(BoreGeometry.LabelMatches(tapped,1,rendered,native,"") &&
                !BoreGeometry.LabelMatches(tapped,1,rendered,rendered,"") &&
                !BoreGeometry.LabelMatches(tapped,1,"<MOD-DIAM>5贯穿",native,""),"X15 reject literal or pilot-only thread");
            assert(BoreGeometry.LabelMatches(measured[0].Size,1,"<MOD-DIAM>6贯穿销孔配合H7",
                "<MOD-DIAM><hw-diam><hw-thru>","销孔配合H7"),"X15 linked pin");
        }
        var model=Model();
        var records=Read();
        LayeredHoleSchedule.Apply(model,16,records,"Plate");
        var fit=model[0].Size;
        var tap=model[1].Size;
        assert(fit.Purpose==Use.Pin && fit.Nominal==6 && fit.Tolerance=="H7","pin fit from design");
        assert(tap.Purpose==Use.Thread && tap.Pilot==5 && tap.Nominal==6 && tap.Pitch==1 &&
            tap.ThreadDepth==16 && tap.Tolerance=="6H","thread with measured pilot");
        assert(model[2].Size.Face==Side.Front && model[3].Size.Face==Side.Rear &&
            model.Skip(2).All(b=>b.Size.Purpose==Use.Plain && b.Size.Type==Kind.Counterbore &&
                b.Size.Depth==6.8 && b.Size.Outer==11 && b.Size.Pilot==6.6 && b.Size.Stock==16),
            "counterbore depth remains relative to each face");
        var reversed=Model().Reverse().ToArray();
        LayeredHoleSchedule.Apply(reversed,16,records.Reverse().ToArray(),"Plate");
        assert(reversed.Reverse().Select(b=>b.Size).SequenceEqual(model.Select(b=>b.Size)),
            "named openings already paired in model order");

        void Reject(string name,Record[] design,BoreGeometry[] actual,double thickness=16,string config="Plate"){
            var before=actual?.Select(b=>b?.Size).ToArray();
            try{LayeredHoleSchedule.Apply(actual,thickness,design,config);}
            catch(InvalidDataException e){
                assert(e.Message.StartsWith("H20 ",StringComparison.Ordinal) &&
                    (actual==null || before.SequenceEqual(actual.Select(b=>b?.Size))),"atomic rejection: "+name);
                return;
            }
            assert(false,"accepted "+name);
        }
        foreach(var bad in new[]{rear.Replace("back","front"),rear.Replace("40|10","41|10"),
            rear.Replace("40|10","40|10.000001"),rear.Replace("|6.6|","|6.5|"),
            rear.Replace("11@6.8","10@6.8"),rear.Replace("11@6.8","11@9.2"),
            rear.Replace("11@6.8","11@6.800001"),rear.Replace("back","front").Replace("11@6.8","-")})
            Reject("last opening mismatch",Read(bad),Model());
        Reject("swapped named openings",new[]{records[0],records[1],records[3],records[2]},Model());
        Reject("duplicate reference",new[]{records[0],records[1],records[2],records[2]},Model());
        Reject("wrong configuration",records,Model(),16,"Other");
        Reject("changed thickness",records,Model(),17);
        Reject("nonfinite thickness",records,Model(),double.NaN);
        Reject("missing records",null,Model());
        Reject("missing model",records,null);
        Reject("missing one record",records.Take(3).ToArray(),Model());
        Reject("empty schedule",Array.Empty<Record>(),Array.Empty<BoreGeometry>());
        var lastSite=records[3].Site;
        foreach(var invalid in new Record[]{null,new Record(null,"Plate","R1",Use.Plain,"D4"),
            new Record(lastSite,"Plate","R2",Use.Plain,"D4"),new Record(lastSite,"Plate","R1",Use.Plain,""),
            new Record(lastSite,"Plate","R1",Use.Pin,"D4","H7",6.6)})
            Reject("invalid final record",new[]{records[0],records[1],records[2],invalid},Model());
        var partial=Read();
        partial[1]=new Record(partial[1].Site,"Plate","R1",Use.Thread,"D2","6H",6,1,12);
        Reject("partial through thread",partial,Model());
        foreach(var face in new[]{Side.Front,Side.Rear}){
            string side=face==Side.Front?"front":"back";
            string prefix="H4|40|10|16|"+side+"|blind|5|9.5|";
            const string suffix="|D4|0|0|0|-|-|-|-";
            string plain=prefix+"plain|0|0|0|"+suffix;
            string tappedRow=prefix+"thread|6|1|7|6H"+suffix;
            string fittedRow=prefix+"pin|5|0|0|H7"+suffix;
            BoreGeometry[] Blind(double depth=9.5,double tipHeight=0,double outerDiameter=0){
                var bores=Model();
                bores[3].Size=new Spec(Kind.Blind,face,5,outerDiameter,depth,tipHeight);
                return bores;
            }
            foreach(var row in new[]{plain,tappedRow,fittedRow}){
                var bores=Blind();
                LayeredHoleSchedule.Apply(bores,16+1e-14,Read(row),"Plate");
                var size=bores[3].Size;
                assert(size.Type==Kind.Blind && size.Face==face && size.Depth==9.5 &&
                    size.Pilot==5 && size.Stock==16 && size.TipHeight==0 && size.TipAngle==0,
                    side+" flat blind depth from opening, not 6.5 mm web");
                if(row==tappedRow)
                    assert(size.Purpose==Use.Thread && size.ThreadDepth==7 && size.Nominal==6 &&
                        size.Pitch==1 && size.Tolerance=="6H",side+" effective depth distinct from pilot");
                else if(row==fittedRow)
                    assert(size.Purpose==Use.Pin && size.Tolerance=="H7" && size.Nominal==5,
                        side+" explicit blind pin fit");
                else assert(size.Purpose==Use.Plain && size.Tolerance=="" && size.Nominal==0,
                    side+" no fit or thread inferred from identical pilot");
            }
            var design=Read(tappedRow);
            Reject("blind face reversed",Read(tappedRow.Replace(side,side=="front"?"back":"front")),Blind());
            Reject("blind depth mistaken for web",design,Blind(6.5));
            Reject("blind with zero web",design,Blind(16));
            Reject("blind with no depth",design,Blind(0));
            Reject("blind with a shoulder",design,Blind(outerDiameter:8));
            Reject("drill point in measured geometry",design,Blind(tipHeight:1.5));
            Reject("drill point in design",Read(tappedRow.Replace("|D4|0|","|D4|118|")),Blind());
            // 5 mm pilot, 118 degrees, measured at six decimal places.
            const double cone=1.502152;
            string Pointed(string row)=>row.Replace("|D4|0|","|D4|118|");
            foreach(var row in new[]{plain,tappedRow,fittedRow}){
                var bores=Blind(tipHeight:cone);
                var schedule=Read(Pointed(row));
                LayeredHoleSchedule.Apply(bores,16,schedule,"Plate");
                var size=bores[3].Size;
                assert(size.Face==face && size.Depth==9.5 && size.TipHeight==cone &&
                    size.TipAngle==118 && size.NeedsSection && size.Stock==16 &&
                    size.Purpose==schedule[3].Purpose && size.ThreadDepth==schedule[3].ThreadDepth &&
                    size.Tolerance==schedule[3].Tolerance,side+" measured tip and linked design");
                LayeredHoleSchedule.Apply(bores,16,schedule,"Plate");
                assert(bores[3].Size.Equals(size),side+" tipped bore rebind");
            }
            var pointed=Read(Pointed(tappedRow));
            foreach(double height in new[]{-1,double.NaN,double.PositiveInfinity,1.51,6.5,7})
                Reject("invalid or stale tip height",pointed,Blind(tipHeight:height));
            Reject("reversed tipped hole",Read(Pointed(tappedRow).Replace(side,side=="front"?"back":"front")),
                Blind(tipHeight:cone));
            var otherAngle=Read(Pointed(tappedRow).Replace("|118|","|120|"));
            Reject("changed design angle",otherAngle,Blind(tipHeight:cone));
            var stale=Blind(tipHeight:cone);
            stale[3].Size=new Spec(stale[3].Size,otherAngle[3]);
            Reject("stale attached tip angle",pointed,stale);
            var tipSite=pointed[3].Site;
            pointed[3]=new Record(tipSite,"Plate","R1",Use.Thread,"D4","6H",6,1,9.5);
            LayeredHoleSchedule.Apply(Blind(tipHeight:cone),16,pointed,"Plate");
            pointed[3]=new Record(tipSite,"Plate","R1",Use.Thread,"D4","6H",6,1,9.500001);
            Reject("thread extends into cone",pointed,Blind(tipHeight:cone));
            var both=Blind();
            both[3].Size=new Spec(Kind.Blind,Side.Both,5,0,9.5);
            Reject("blind without a unique machining face",design,both);
            var site=design[3].Site;
            foreach(var bad in new[]{
                new Record(site,"Plate","R1",Use.Thread,"D4","6H",6,1,9.51),
                new Record(site,"Plate","R1",Use.Thread,"D4","6H",6,1,0),
                new Record(site,"Plate","R1",Use.Thread,"","6H",6,1,7),
                new Record(site,"Plate","R1",Use.Pin,"D4","",5),
                new Record(site,"Plate","R1",Use.Pin,"D4","H7",6)}){
                design[3]=bad;
                Reject("blind effective depth, basis or fit mismatch",design,Blind());
            }
        }
        var missing=Model();
        missing[3]=null;
        Reject("missing measured hole",records,missing);
        foreach(var face in new[]{Side.Front,Side.Rear}){
            string side=face==Side.Front?"front":"back";
            string row="H4|40|10|16|"+side+"|through|6.6|16|plain|0|0|0||D4|0|11|82|-|-|-|-";
            // Six-place measurement of (11 - 6.6) / (2 tan(41 degrees)).
            const double depth82=2.530810;
            BoreGeometry[] Sink(double depth=depth82,double outer=11){
                var bores=Model();
                bores[3].Size=new Spec(Kind.Countersink,face,6.6,outer,depth);
                return bores;
            }
            var schedule82=Read(row);
            var schedule90=Read(row.Replace("|82|","|90|"));
            foreach(var angle in new[]{82,90}){
                double depth=angle==82?depth82:2.2;
                var bores=Sink(depth);
                var schedule=angle==82?schedule82:schedule90;
                LayeredHoleSchedule.Apply(bores,16+1e-14,schedule,"Plate");
                var size=bores[3].Size;
                assert(size.Type==Kind.Countersink && size.Face==face && size.EntryAngle==angle &&
                    size.Pilot==6.6 && size.Outer==11 && size.Depth==depth && size.NeedsSection &&
                    size.Purpose==Use.Plain && size.TipHeight==0,side+" measured countersink angle");
                LayeredHoleSchedule.Apply(bores,16,schedule,"Plate");
                assert(bores[3].Size.Equals(size),side+" countersink rebind");
            }
            Reject("wrong included angle",schedule90,Sink());
            Reject("half angle as included angle",Read(row.Replace("|82|","|41|")),Sink());
            Reject("reversed countersink",Read(row.Replace(side,side=="front"?"back":"front")),Sink());
            Reject("remaining straight length as cone depth",schedule82,Sink(16-depth82));
            Reject("missing cylindrical pilot",schedule82,Sink(16));
            Reject("collapsed countersink",schedule82,Sink(outer:6.6));
            Reject("changed mouth",schedule82,Sink(outer:11.1));
            Reject("conical recess as cylindrical",Read(rear.Replace("back",side)),Sink(6.8));
            var stale=Sink();
            stale[3].Size=new Spec(stale[3].Size,schedule90[3]);
            Reject("stale attached countersink angle",schedule82,stale);
        }
        foreach(var face in new[]{Side.Front,Side.Rear}){
            string side=face==Side.Front?"front":"back";
            string row="H4|40|10|16|"+side+"|blind|8|12|plain|0|0|0||D4|118|0|0|-|-|14@4@82|-";
            BoreGeometry[] Shoulder(double join=7.451105,double land=4,double depth=12,double tip=2.403442){
                var chain=new[]{new Section(0,land,14,14),new Section(land,join,14,8),
                    new Section(join,depth,8,8),new Section(depth,depth+tip,8,0)};
                if(face==Side.Rear)chain=chain.Reverse().Select(w=>
                    new Section(16-w.End,16-w.Start,w.B,w.A)).ToArray();
                var bores=Model();
                bores[3].Size=new Spec(face,new HoleProfile(16,chain));
                return bores;
            }
            var design=Read(row);
            foreach(var angle in new[]{82,90}){
                var bores=Shoulder(angle==82?7.451105:7);
                var profile=LayeredHoleSchedule.Measured(bores[3].Size,16);
                assert(profile.Type==HoleProfile.Shape.ConicalShoulder && !profile.Through &&
                    profile.Rear==(face==Side.Rear) && profile.Walls.Length==3 &&
                    profile.Walls[0].End==4 && profile.Depth==12 && Math.Abs(profile.Remaining-1.596558)<1e-9 &&
                    Math.Abs(profile.ShoulderAngle-angle)<.0001 && Math.Abs(profile.TipAngle-118)<.0001,
                    side+" measured shoulder from large opening through drill point");
                var schedule=angle==82?design:Read(row.Replace("@82","@90"));
                LayeredHoleSchedule.Apply(bores,16+1e-14,schedule,"Plate");
                var size=bores[3].Size;
                assert(size.Type==Kind.Shoulder && size.Face==face && size.Stock==16 &&
                    size.Pilot==8 && size.Outer==14 && size.TipHeight==2.403442 && size.TipAngle==118 &&
                    size.Steps.SequenceEqual(profile.Walls),side+" keep measured shoulder walls");
                LayeredHoleSchedule.Apply(bores,16,schedule,"Plate");
                assert(bores[3].Size.Equals(size),side+" shoulder rebind");
            }
            Reject("wrong shoulder angle",Read(row.Replace("@82","@90")),Shoulder());
            Reject("wrong shoulder drill point",Read(row.Replace("|118|","|120|")),Shoulder());
            Reject("reversed shoulder",Read(row.Replace(side,side=="front"?"back":"front")),Shoulder());
            Reject("changed shoulder land",design,Shoulder(land:4.000001));
            Reject("changed shoulder transition",design,Shoulder(join:7.451108));
            Reject("changed small wall depth",design,Shoulder(depth:12.000001));
            Reject("changed shoulder apex",design,Shoulder(tip:2.403445));
            var malformed=Shoulder();
            malformed[3].Size.Steps[1]=new Section(4.1,7.451105,14,8);
            Reject("disconnected shoulder walls",design,malformed);
            malformed[3].Size=new Spec(Kind.Shoulder,face,8,14,12,2.403442);
            Reject("missing measured shoulder walls",design,malformed);
        }
        foreach(var face in new[]{Side.Front,Side.Rear}){
            string side=face==Side.Front?"front":"back";
            string opposite=face==Side.Front?"back":"front";
            string prefix="H4|40|10|16|"+side+"|through|6|16|plain|0|0|0||D4|0|0|0|";
            string steps=prefix+"15@3/12@6.5/9@11|-|-|-";
            string taper=prefix+"-|8@8|-|-";
            BoreGeometry[] Last(Spec spec){
                var bores=Model();
                bores[3].Size=spec;
                return bores;
            }
            Section[] Walls()=>new[]{new Section(0,3,15,15),new Section(3,6.5,12,12),
                new Section(6.5,11,9,9),new Section(11,16,6,6)};
            var stepped=new Spec(face,Walls());
            var conical=new Spec(Kind.Taper,face,6,8,16);
            var profile=LayeredHoleSchedule.Measured(stepped,16);
            assert(profile.Type==HoleProfile.Shape.Stepped && profile.Through &&
                profile.Rear==(face==Side.Rear) && profile.Walls.SequenceEqual(Walls()),
                side+" cumulative step depths from largest rim");
            var cone=LayeredHoleSchedule.Measured(conical,16);
            assert(cone.Type==HoleProfile.Shape.Taper && cone.Through && cone.Rear==(face==Side.Rear) &&
                cone.Taper==.125 && cone.Walls.Single().A==8 && cone.Walls.Single().B==6,
                side+" taper by diameter change over thickness");
            foreach(var spec in new[]{stepped,conical}){
                var bores=Last(spec);
                var row=spec.Type==Kind.Stepped?steps:taper;
                var design=Read(row);
                LayeredHoleSchedule.Apply(bores,16+1e-14,design,"Plate");
                var size=bores[3].Size;
                assert(size.Type==spec.Type && size.Face==face && size.Stock==16 && size.NeedsSection &&
                    size.Pilot==6 && size.Outer==spec.Outer && size.Depth==spec.Depth && size.Steps==spec.Steps,
                    side+" keep measured through profile");
                LayeredHoleSchedule.Apply(bores,16,design,"Plate");
                assert(size.Equals(bores[3].Size),side+" through profile rebind");
                Reject("wrong large opening face",Read(row.Replace(side,opposite)),Last(spec));
            }
            foreach(var bad in new[]{steps.Replace("12@6.5","12.1@6.5"),steps.Replace("12@6.5","12@6.500001"),
                steps.Replace("12@6.5/",""),steps.Replace("15@3","15@2"),taper})
                Reject("stale step design",Read(bad),Last(stepped));
            var stepDesign=Read(steps);
            foreach(var bad in new[]{new Section(3.1,6.5,12,12),new Section(2.9,6.5,12,12),
                new Section(3,6.5,12,11),new Section(3,6.5,15,15),new Section(3,6.5,8,8),
                new Section(3,3,12,12),new Section(3,6.5,double.NaN,double.NaN)}){
                var walls=Walls();
                walls[1]=bad;
                Reject("non-cylindrical or discontinuous step",stepDesign,Last(new Spec(face,walls)));
            }
            var shortChain=Walls();
            shortChain[3]=new Section(11,15.99,6,6);
            Reject("incomplete final wall",stepDesign,Last(new Spec(face,shortChain)));
            Reject("missing step data",stepDesign,Last(new Spec(Kind.Stepped,face,6,15,3)));
            Reject("ambiguous step face",stepDesign,Last(new Spec(Side.Both,Walls())));
            var taperDesign=Read(taper);
            Reject("different taper ratio",Read(taper.Replace("8@8","10@4")),Last(conical));
            Reject("same taper, shifted diameters",taperDesign,Last(new Spec(Kind.Taper,face,7,9,16)));
            Reject("taper does not span stock",taperDesign,Last(new Spec(Kind.Taper,face,6,8,15)));
            Reject("inverted taper",taperDesign,Last(new Spec(Kind.Taper,face,8,6,16)));
            Reject("ambiguous taper face",taperDesign,Last(new Spec(Kind.Taper,Side.Both,6,8,16)));
            Reject("conical transition with pilot",taperDesign,Last(new Spec(Kind.Countersink,face,6,8,1)));
        }
    }
}
