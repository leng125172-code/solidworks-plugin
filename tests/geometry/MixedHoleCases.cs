using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using SWOffline.Profiles;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class MixedHoleCases {
    internal static void Run(Action<bool,string> assert){
        string FilePath(string name)=>Path.Combine(AppContext.BaseDirectory,name);
        var properties=File.ReadLines(FilePath("H13.properties")).Select(l=>l.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
        var records=HoleSchedule.Read(k=>properties[k],"Plate",12);
        WizardTap.CheckSites(records,new[]{"H11","H10"});
        WizardTap.CheckSites(records.Where(r=>r.Purpose!=HoleDesign.Use.Thread).ToArray(),Array.Empty<string>());
        foreach(var missing in new[]{"H10","H11"}){
            string other=missing=="H10"?"H11":"H10";
            var site=records.Single(r=>r.Site.Id==missing).Site;
            foreach(var found in new[]{new[]{other},new[]{other,other},new[]{other,"H09"}}){
                bool caught=false;
                try{WizardTap.CheckSites(records,found);}
                catch(InvalidDataException e){caught=e.Message.StartsWith($"H43 {missing} X={site.X} Y={site.Y} mm ");}
                assert(caught,"H13 missing native thread "+missing);
            }
        }
        var walls=File.ReadLines(FilePath("sections.csv")).Skip(1)
            .Select(row=>row.Split(',').Select(n=>double.Parse(n,CultureInfo.InvariantCulture)).ToArray())
            .Select(a=>new Wall(new Ring(a[0],a[1],20-a[2],a[4]),new Ring(a[0],a[1],20-a[3],a[5])));
        var axes=AxialProfiles.Classify(20,0,walls.Reverse());
        var sites=new List<HoleDesign.Site>();
        var bores=records.Select(r=>{
            var axis=axes.Single(a=>a.X==r.Site.X && a.Y==r.Site.Y);
            sites.Add(new HoleDesign.Site(r.Site.Id,axis.X,axis.Y,axis.Profile));
            var b=ForCallout(axis,true);
            b.Size=new Spec(b.Size,r);
            return b;
        }).ToArray();
        assert(axes.Length==12 && HoleDesign.Group(sites.ToArray(),records.Reverse().ToArray(),"Plate","R1").Length==12,"H13 semantic groups");
        var grid=bores.Select(b=>SheetPlan.GridLanding(bores.Reverse().ToArray(),b,60,45).Value).ToArray();
        assert(grid.Take(4).All(p=>p.Y>45) && grid.Take(4).Select(p=>p.X).SequenceEqual(grid.Take(4).Select(p=>p.X).OrderBy(n=>n)),
            "H13 upper leaders in projected hole order");
        assert(grid[5].X<-60 && grid[5].Y>grid[4].Y && grid[5].Y<30 &&
            grid[6].X>60 && grid[6].Y>grid[7].Y && grid[6].Y<30 &&
            grid[9].Y>grid[8].Y && grid[10].Y>grid[11].Y,"H13 middle leaders stay below top holes");
        // The two middle-right leaders on the installed round 47 sheet
        // crossed even though every text rectangle was clear.
        Footprint[] Leader(double x,double y,double a,double b)=>new[]{
            Footprint.Segment(new Point(x,y),new Point(a,b)),
            Footprint.Segment(new Point(a,b),new Point(298,b))};
        var stepLead=Leader(192,177,274,197);
        var taperLead=Leader(219,178,266,214);
        assert(Footprint.LeaderConflict(stepLead,taperLead,.75) &&
               Footprint.LeaderConflict(taperLead,stepLead,.75),"intersecting native leaders");
        assert(!Footprint.LeaderConflict(stepLead,Leader(220,176,266,182),.75),
            "noncrossing native leaders");
        assert(Footprint.LeaderConflict(stepLead,Leader(233,187.5,270,188),.75),
            "leader clearance includes near misses");
        assert(!SheetPlan.GridLanding(bores.Take(11).Append(bores[0]).ToArray(),bores[0],60,45).HasValue &&
            !SheetPlan.GridLanding(bores,bores[0],30,22.5).HasValue,"do not reuse on missing or reduced grids");
        var notes=BoreGeometry.NoteGroups(bores).Select(g=>Expected(g.Key,g.Count())).ToArray();
        assert(notes.Length==9 && notes.Distinct().Count()==9 && notes.Count(n=>n.Contains("H7"))==1 &&
            notes.Count(n=>n.Contains("M10"))==2 && notes.Count(n=>n.Contains("反面"))==1,"H13 distinct notes");
        assert(notes.Contains("<MOD-DIAM>8贯穿") && notes.Contains("<MOD-DIAM>8贯穿销孔配合H7") &&
            notes.Contains("<MOD-DIAM>7贯穿反面<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>5") &&
            notes.Contains("<MOD-DIAM>7贯穿<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>5"),"H13 separate face and fit");
        // Turn H09 into a second plain Ø8. Equal rendering must not merge
        // different design references or let two notes point at one group.
        var basisPair=new[]{bores[0],new BoreGeometry{X=bores[8].X,Y=bores[8].Y}};
        void SetSecond(string basis){
            var second=new HoleDesign.Record(sites[8],"Plate","R1",HoleDesign.Use.Plain,basis);
            basisPair[1].Size=new Spec(bores[0].Size,second);
            var intent=HoleDesign.Group(new[]{sites[0],sites[8]},new[]{second,records[0]},"Plate","R1");
            assert(intent.Length==NoteGroups(basisPair).Length,"scheduled and native groups agree");
        }
        SetSecond(records[0].Basis+"-other");
        var separate=NoteGroups(basisPair);
        assert(separate.Length==2,"separate design references");
        const string label="<MOD-DIAM>8贯穿";
        (double,double,double,double,string,string,string) Mark(int n,double z=20,double dia=8,string text=label)=>
            (basisPair[n].X,basisPair[n].Y,z,dia,text,"","<MOD-DIAM><hw-diam><hw-thru>");
        assert(MatchNotes(separate,new[]{Mark(1),Mark(0)},20,0,true).Count==2,"same text reverse order");
        assert(MatchNotes(separate,new[]{Mark(1)},20,0,false).SetEquals(new[]{basisPair[1].Size}),
            "supplement only unmarked design group");
        void Reject(string code,Action test){
            try{test();assert(false,"accepted "+code);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith(code+" "),code);}
        }
        assert(PlateGroups(bores).Length==12,"H13 scheduled plate includes all three complex mouths");
        // Run 40. Convert the exported PDF's top-left coordinates back to
        // bottom-left paper millimetres before checking the actual H06 leg.
        var transform=new double[]{1,0,0,0,1,0,0,0,1,.0691,.161,0,1};
        var rims=new PlateRims(bores.Reverse(),transform);
        var crossed=Footprint.Segment(new Point(108.83,297-86.33),new Point(46.09,297-29.9));
        var clearLeg=Footprint.Segment(new Point(107.38,297-89.04),new Point(42,297-70));
        assert(rims.Hit(45,45,new[]{clearLeg,crossed})==bores[0],"H06 crosses H01 on the second segment");
        assert(rims.Hit(45,45,new[]{clearLeg})==null,"H06 clear route excludes its own countersink");
        transform[12]=.5;
        var reduced=new PlateRims(bores,transform);
        Footprint[] Horizontal(double x,double y,double offset){
            var p=new Point(69.1+x*.5,161+y*.5+offset);
            return new[]{Footprint.Segment(p-new Point(4,0),p+new Point(4,0))};
        }
        assert(reduced.Hit(45,45,Horizontal(15,45,3.5))==bores[4],"H05 rear outer rim protects scaled radius and full paper gap");
        assert(reduced.Hit(45,45,Horizontal(15,45,3.51))==null,"H05 clear of exact circular envelope");
        assert(reduced.Hit(15,45,Horizontal(15,45,0))==null,"coaxial pilot and recess share one exemption");
        assert(reduced.Hit(45,45,Horizontal(45,15,2.7))==bores[9],"H10 thread major circle protected");
        transform[12]=0;
        Reject("H48",()=>new PlateRims(bores,transform));
        transform[12]=1;transform[0]=-1;
        Reject("H48",()=>new PlateRims(bores,transform));
        foreach(var sample in new[]{
            (7,"<MOD-DIAM>6 贯穿\r\n<MOD-DIAM>10<HOLE-DEPTH>10","<HOLE-SPOT><MOD-DIAM>","<HOLE-DEPTH>4",""),
            (8,"","锥孔 <MOD-DIAM>"," / <MOD-DIAM>8 贯穿","锥度 1:10"),
            (12,"<MOD-DIAM>8<HOLE-DEPTH>14","<HOLE-SPOT><MOD-DIAM>","<HOLE-DEPTH>4"," 锥肩90° 钻尖118°")}){
            var (id,head,prefix,tail,extra)=sample;
            var bore=bores[id-1];
            var group=PlateGroups(new[]{bore});
            assert(ProfileSuffix(bore.Size)==extra,"H13 qualifier from bound profile "+id);
            var cut=new CutCallout(bore.Size.Outer,prefix,id==8?tail:tail+extra,false,id==8);
            string profileLabel=(head+prefix+bore.Size.Outer+tail+extra).Replace(" ","").Replace("\r\n","");
            var mark=(bore.X,bore.Y,20d,bore.Size.Outer,profileLabel,head,id==8?extra:"",cut);
            foreach(bool complete in new[]{true,false}){
                assert(MatchNativeNotes(group,new[]{mark},20,0,complete).Count==1,"H13 native profile "+id);
                var changed=mark;
                changed.Item5+="1";
                Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                changed=mark;changed.Item6+="<MOD-DIAM>8";
                Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                changed=mark;changed.Item8=default;
                Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                if(id==8){
                    assert(new CutCallout(10,"<MOD-DIAM>","贯穿",false,true).TaperSource(bore.Size,"",""),
                        "H08 driven mouth before supplement");
                    assert(!cut.TaperSource(bore.Size,"",extra),"H08 never add qualifier twice");
                    changed=mark;changed.Item7="锥度 1:11";
                    Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                    foreach(string wrong in new[]{"贯穿"," / <MOD-DIAM>8.01 贯穿",tail+tail,tail+extra}){
                        changed=mark;changed.Item8=new CutCallout(10,prefix,wrong,false,true);
                        Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                    }
                    changed=mark;changed.Item8=new CutCallout(10,"<MOD-DIAM>","贯穿 锥度1:10",false,true);
                    changed.Item5="<MOD-DIAM>10贯穿锥度1:10";changed.Item7="";
                    Reject("H46",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                }
                changed=mark;changed.Item3=0;
                Reject("B15",()=>MatchNativeNotes(group,new[]{changed},20,0,complete));
                Reject("B16",()=>MatchNativeNotes(group,new[]{mark,mark},20,0,complete));
            }
        }
        Reject("B14",()=>MatchNotes(separate,new[]{Mark(0)},20,0,true));
        Reject("B14",()=>MatchNotes(separate,new[]{Mark(0,text:"2X"+label)},20,0,false));
        Reject("B15",()=>MatchNotes(separate,new[]{Mark(1,z:0)},20,0,false));
        Reject("B15",()=>MatchNotes(separate,new[]{Mark(0,dia:9)},20,0,false));
        Reject("B16",()=>MatchNotes(separate,new[]{Mark(0),Mark(0)},20,0,true));
        SetSecond(records[0].Basis);
        var together=NoteGroups(basisPair);
        assert(together.Length==1 && MatchNotes(together,new[]{Mark(1,text:"2X"+label)},20,0,true).Count==1,
            "same design group accepts either physical opening");
        Reject("B14",()=>MatchNotes(together,new[]{Mark(1)},20,0,true));
        var store=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()));
        var factory=store.Load(FilePath("../../../../../offline/templates.json"));
        var seed=factory.profiles.Single(a=>a.name=="GB-A3");
        var portrait=factory.profiles.Single(a=>a.name=="GB-A4");
        var normal=SheetPlan.Plate(factory,store.UsingSeed,80,50,8,null,out var paper,out var reason,out var offer);
        assert(paper==portrait && normal.Scale==1 && normal.IsoScale==.8 && reason=="" && offer,"R1 A4 default");
        var manual=SheetPlan.Plate(factory,false,80,50,8,null,out paper,out reason,out offer);
        assert(paper==seed && manual.Scale==2 && !offer && reason=="","saved A3 respected");
        var big=SheetPlan.Plate(factory,true,320,200,32,null,out paper,out reason,out offer);
        assert(paper==seed && big.Scale==.5 && reason.Contains("A4") && !offer,"larger plate A3 explanation");
        var steps=new[]{(75d,45d,7.5),(75d,45d,5d),(75d,45d,3d)};
        assert(SheetPlan.HasStepCandidate(8,steps.Reverse()),"H07 three coaxial cylinders without cone");
        assert(!SheetPlan.HasStepCandidate(16,steps) && !SheetPlan.HasStepCandidate(24,steps),
            "slot ends and rounded window vertices stay on their own route");
        assert(!SheetPlan.HasStepCandidate(8,steps.Take(2).Append(steps[0])) &&
            !SheetPlan.HasStepCandidate(8,steps.Take(2).Append((78d,45d,3d))) &&
            !SheetPlan.HasStepCandidate(8,steps.Take(2).Append((75d,48d,3d))),
            "split cylinder, counterbore and distinct axes do not imply a step");
        assert(!SheetPlan.NeedsCutPlan(bores.Take(2).ToArray()) &&
            !SheetPlan.NeedsCutPlan(bores.Skip(3).Take(2).ToArray()) && SheetPlan.NeedsCutPlan(bores),
            "ordinary, flat blind and counterbore plates keep their route, H13 still preplans");
        // A bound native profile can use its leader on either processing face.
        // Reflect the actual wall rings rather than changing a face flag.
        foreach(var (number,marks) in new[]{(7,5),(8,2),(12,7)})
        foreach(bool rear in new[]{false,true}){
            var one=bores[number-1];
            Ring Orient(Ring r)=>new Ring(r.X,r.Y,rear?20-r.Z:r.Z,r.Diameter);
            var profile=AxialProfiles.Classify(20,0,walls.Where(t=>t.A.X==one.X && t.A.Y==one.Y)
                .Select(t=>new Wall(Orient(t.A),Orient(t.B)))).Single();
            var single=new[]{ForCallout(profile,true)};
            string name=$"H{number:00} standalone {(rear?"rear":"front")}";
            assert(single[0].Size.Type==one.Size.Type && single[0].Size.Face==(rear?Side.Rear:Side.Front) &&
                SheetPlan.NeedsCutPlan(single),name+" needs profile planning");
            Reject("H46",()=>SheetPlan.ThreeViewPlate(single));
            Reject("H46",()=>ProfileSuffix(single[0].Size));
            assert(!HiddenRearOnly(single),name+" cannot assume a hidden mouth before binding");
            var item=properties["SWP_Hole_"+number];
            var record=HoleSchedule.Read(key=>key=="SWP_Holes"?"7|Plate|R1|1":
                rear?item.Replace("|front|","|back|"):item,"Plate",1).Single();
            var measured=new HoleDesign.Site(record.Site.Id,profile.X,profile.Y,profile.Profile);
            HoleDesign.Group(new[]{measured},new[]{record},"Plate","R1");
            single[0].Size=new Spec(single[0].Size,record);
            assert(SheetPlan.ThreeViewPlate(single),name+" does not add an extra section for a complete leader");
            assert(HiddenRearOnly(single)==(number==12 && rear),name+" hidden-line preflight");
            assert(!HiddenRearOnly(single.Append(bores[0]).ToArray()),name+" do not skip missing front rim");
            var section=LayeredSections.DrawingCuts(120,90,20,single,false).Single();
            assert(StepWitness.Count(section)==marks && section.Targets.Length==1,name+" section dimensions");
            var sheet=SheetPlan.Plate(factory,true,120,90,20,single,out paper,out reason,out offer);
            assert(sheet.Scale>=.5 && !sheet.WidthOnAxis && sheet.SideX>sheet.X && sheet.IsoY<sheet.Y &&
                (paper==portrait && offer || paper==seed && !offer && reason.Contains("A4")),name+" sheet fit");
        }
        assert(!HiddenRearOnly(null) && !HiddenRearOnly(Array.Empty<BoreGeometry>()) &&
            !HiddenRearOnly(new[]{bores[4]}),"no schedule, empty and rear through counterbore must have visible rims");
        assert(SheetPlan.ThreeViewPlate(bores) && SheetPlan.ThreeViewPlate(bores.Reverse().ToArray()) &&
            !SheetPlan.ThreeViewPlate(null) &&
            SheetPlan.ThreeViewPlate(bores.Where(b=>b.Size.Face!=Side.Rear).ToArray()) &&
            !SheetPlan.ThreeViewPlate(bores.Where(b=>!b.Size.SectionOnly).ToArray()),
            "mixed plate routing depends on actual bore geometry, not IDs or ordering");
        var mixed=SheetPlan.Plate(factory,true,120,90,20,bores,out paper,out reason,out offer);
        assert(paper==seed && mixed.Scale>=.5 && !offer && reason.Contains("孔注") && !reason.Contains("剖面"),"H13 selects paper for three views and callouts");
        assert(factory.Default=="GB-A3" && factory.profiles.Count==2,"automatic selection does not write defaults");
        factory.Default="GB-A4";
        Reject("P02",()=>SheetPlan.Plate(factory,false,120,90,20,bores,out _,out _,out _));
        factory.Default="GB-A3";
        Reject("P02",()=>SheetPlan.Plate(factory,true,80000,50000,8000,null,out _,out _,out _));
        var standard=SheetPlan.WithCuts(120,90,20,420,297,seed.Zones(),true,1,bores,.75);
        assert(!seed.fourCorners && standard!=null && standard.Scale>=.5,"H13 standard GB-A3 preplan");
        var corners=CornerProfile.Create(seed,"H13");
        var saved=new ProfileSet{Default=corners.name,profiles={seed,portrait,corners}};
        var chosen=SheetPlan.Plate(saved,false,120,90,20,bores,out paper,out reason,out offer);
        assert(paper==corners && !offer && reason=="" && chosen.Scale==1 && chosen.IsoScale==.4,
            $"H13 saved four-corner selection and scale {chosen.Scale}, {chosen.IsoScale}");
        assert(chosen.X==170 && chosen.Y==175 && chosen.SideX==351 && chosen.IsoY==98,
            $"R2 grid keeps the approved anchors with four corners {chosen.X}, {chosen.Y}, {chosen.SideX}, {chosen.IsoY}, gap {corners.clearanceMm}");
        assert(SheetPlan.UseGrid(bores,60,45,110) && !SheetPlan.UseGrid(bores,60,45,109.9) &&
            !SheetPlan.UseGrid(bores,30,22.5,110) && !SheetPlan.UseGrid(null,60,45,110),
            "same rail clearance at planning and creation");
        foreach(var cell in new[]{(x:120,y:109),(x:324,y:201),(x:350,y:242),(x:350,y:95)}){
            var occupied=corners.Copy("reserved");
            occupied.reserved.Add(new ReservedArea{name="extra",x=cell.x,y=cell.y,width=2,height=2});
            var other=SheetPlan.WithCuts(120,90,20,420,297,occupied.Zones(),false,1,bores,.75);
            assert(other==null || other.X!=chosen.X || other.Y!=chosen.Y || other.SideX!=chosen.SideX,
                "grid must move or reject blocked ordinate, thickness or axon: "+cell);
        }
        var blocked=corners.Copy("blocked");
        blocked.reserved.Add(new ReservedArea{name="blocked",x=10,y=10,width=400,height=277});
        saved.profiles.Add(blocked);
        saved.Default=blocked.name;
        Reject("P02",()=>SheetPlan.Plate(saved,false,120,90,20,bores,out _,out _,out _));
        assert(saved.Default==blocked.name && !seed.fourCorners,"no fallback to factory or mutation");
        var zones=corners.Zones();
        var plan=SheetPlan.WithCuts(120,90,20,420,297,zones,true,1,bores,.75);
        assert(plan!=null,"H13 preplan on A3");
        foreach(var layout in new[]{mixed,standard,plan}){
            assert(layout.SideX>layout.X+70*layout.Scale && layout.SideX==layout.IsoX &&
                layout.IsoX>420*.75 && layout.IsoY<297*.5 &&
                layout.IsoY+160/Math.Sqrt(6)*layout.IsoScale+5<=layout.Y-45*layout.Scale,
                "H13 side on right with axon below in lower right quadrant");
            assert(layout.IsoScale==.4,"H13 reference axon scale 2:5");
        }
        assert(mixed.WidthOnAxis && standard.WidthOnAxis && plan.WidthOnAxis &&
            !normal.WidthOnAxis && !manual.WidthOnAxis,"only mixed layouts move width to the X rail");
        assert(standard.Scale==1,"H13 factory A3 keeps full-size front and side");
        assert(mixed.Scale==1 && mixed.X==170 && mixed.Y==175 && mixed.SideX==351 && mixed.IsoY==98,
            $"H13 R2 template anchors: {mixed.X} {mixed.Y} {mixed.SideX} {mixed.IsoY}");
        assert(plan.Scale>=.5 && plan.IsoScale*320/Math.Sqrt(6)>=30,"H13 minimum view extent");
        assert(SheetPlan.WithCuts(120,90,20,420,297,zones,false,2,bores,.75)==null,"H13 fixed ratio not silently reduced");
        var rows=LayeredSections.DrawingCuts(120,90,20,bores,false);
        assert(rows.Length==3 && rows.SelectMany(c=>c.Crossings).Distinct().Count()==12 &&
            rows.Sum(StepWitness.Count)==17,"H13 three rows cover all profiles without duplicate depth marks");
        int attempts=0;
        var second=DrillLayout.Plan(rows,20,Array.Empty<Footprint>(),420,297,zones,.75,
            fitsRear:proposal=>++attempts>1);
        assert(second!=null && attempts==2,"H13 retry section arrangement when rear cannot fit");
        assert(DrillLayout.Plan(rows,20,Array.Empty<Footprint>(),420,297,zones,.75,
            fitsRear:proposal=>false)==null,"H13 never drop rear for section layout");
        bool RejectPlane(BoreGeometry[] sample,bool vertical){
            try{LayeredSections.DrawingCuts(120,90,20,sample,vertical);return false;}
            catch(InvalidDataException e){return e.Message.StartsWith("H32 ");}
        }
        assert(RejectPlane(bores,true) && RejectPlane(bores.Reverse().ToArray(),true),"H13 column plan misses rear counterbore");
        var moved=bores.ToArray();
        moved[1]=new BoreGeometry{X=45,Y=75.1,Size=bores[1].Size};
        assert(RejectPlane(moved,false),"H02 off-axis chord is not an axial section");
        bool packed=false;
        foreach(bool vertical in new[]{false,true}){
            var cuts=LayeredSections.DrillCuts(120,90,20,bores,vertical);
            assert(cuts.Length==3 && cuts.Sum(c=>c.Targets.Length)==6 && cuts.Sum(StepWitness.Count)==17 &&
                bores.Sum(b=>b.Size.SectionMarks)==17,"H13 6 sectioned holes, 17 marks");
            assert(cuts.All(c=>c.Crossings.Length==(vertical?3:4)),"H13 all intersecting walls");
            // Reopening can reorder views and reverse the recorded line endpoints.
            Point Project(Point p)=>new Point(42+.75*p.X,58+.75*p.Y);
            var lines=new[]{2,0,1}.Select(i=>{
                var a=Project(cuts[i].End);var b=Project(cuts[i].Start);
                return new[]{a.X*.001,a.Y*.001,0d,b.X*.001,b.Y*.001,0d};
            }).ToArray();
            var labels=new[]{"K","B","P"};
            int[] Match(double[][] traces,string[] names)=>LayeredCutCheck.MatchDrills(cuts,Project,traces,names);
            assert(Match(lines,labels)?.SequenceEqual(new[]{1,2,0})==true,"H13 existing cuts matched by projection");
            assert(Match(lines.Take(2).ToArray(),labels.Take(2).ToArray())==null,"H13 missing section");
            assert(Match(new[]{lines[0],lines[1],lines[1]},labels)==null,"H13 duplicate cut plane");
            assert(Match(lines,new[]{"K"," k ","P"})==null,"H13 repeated section label");
            assert(Match(lines,new[]{"K"," ","P"})==null,"H13 missing section label");
            var skew=lines.Select(row=>row.ToArray()).ToArray();
            skew[0][vertical?0:1]+=.0001;
            assert(Match(skew,labels)==null,"H13 section end displaced by 0.1 mm");
            int[] Partial(params double[][] traces)=>LayeredCutCheck.MatchDrills(cuts,Project,traces,
                labels.Take(traces.Length).ToArray(),allowPartial:true);
            assert(Partial(lines[0],lines[1])?.SequenceEqual(new[]{1,-1,0})==true,"H13 preserve two sections, add middle plane");
            assert(Partial()==null,"H13 empty set cannot establish existing orientation");
            assert(Partial(lines[0],lines[0])==null,"H13 duplicate partial plane");
            assert(Partial(skew[0])==null,"H13 partial skew trace");
            var offset=lines[0].ToArray();
            offset[vertical?0:1]+=.001;
            offset[vertical?3:4]+=.001;
            assert(Partial(lines[1],offset)==null,"H13 unmatched partial plane");
            if(!vertical)assert(cuts.Select(StepWitness.Count).SequenceEqual(new[]{8,8,1}),"H13 row marks");
            foreach(var cut in cuts){
                var rails=cut.Targets.SelectMany(id=>Enumerable.Range(0,DrillLayout.DepthCount(cut,id))
                    .Select(slot=>DrillLayout.Rail(cut,id,slot,1))).OrderBy(v=>v).ToArray();
                assert(rails.All(v=>v<0 || v>cut.Length) &&
                    rails.Zip(rails.Skip(1),(a,b)=>b-a).All(diff=>diff>=6),"H13 separate depth rails");
            }
            if(!vertical){
                var other=LayeredSections.DrillCuts(120,90,20,bores.Reverse().ToArray(),false)[0];
                assert(DrillLayout.Rail(cuts[0],11,0,1)==126 && DrillLayout.Rail(cuts[0],10,0,1)==144 &&
                    DrillLayout.Rail(other,0,0,1)==126 && DrillLayout.Rail(other,1,0,1)==144,"H13 rail order by actual position");
                foreach(double scale in new[]{.5,1d})
                foreach(bool horizontal in new[]{false,true})
                foreach(double sign in new[]{-1d,1d}){
                    var a=cuts[0];
                    var u=(a.End-a.Start)*(1/a.Length);
                    double[] matrix=horizontal?
                        new[]{sign*u.X,0,-u.Y,sign*u.Y,0,u.X,0,-sign,0,.15,.16,0,scale}:
                        new[]{0,sign*u.X,-u.Y,0,sign*u.Y,u.X,sign,0,0,.15,.16,0,scale};
                    var axis=new LayeredDepthAxis(a,matrix,new double[3],scale,horizontal);
                    foreach(bool bottom in new[]{true,false}){
                        double rail=DrillLayout.Rail(a,11,2,scale);
                        var face=axis.Paper(rail,bottom?0:20);
                        var outside=DrillLayout.EndLabels(a,11,axis,rail,20,scale,bottom);
                        // A 2.957074 mm web printed at half scale left both
                        // witnesses inside the digits on the original drawing.
                        double stock=bottom?0:20,apex=stock+(bottom?1:-1)*2.957074;
                        Footprint LabelAt(Point p)=>new Footprint(p,7,5.1,horizontal?Math.PI/2:0);
                        var web=axis.WebLabels(rail,stock,bottom);
                        var mouth=bottom?0:16;
                        var floor=bottom?10:6;
                        var extension=axis.EdgeWebLabels(rail,mouth,floor,16);
                        assert(extension.Length==3 && extension.SequenceEqual(axis.EdgeWebLabels(rail,floor,mouth,16)) &&
                            extension.All(p=>axis.ClearsDepthLevels(LabelAt(p),mouth,floor,.75)) &&
                            Math.Abs((extension[0]-axis.Paper(rail,mouth)).Dot(axis.Paper(rail,mouth)-axis.Paper(rail,floor))-
                                100*scale)<1e-6,"R3 reference moved outward by ten paper mm on the true stock side");
                        assert(axis.EdgeWebLabels(rail,4,12,16).Length==0 &&
                            axis.EdgeWebLabels(rail,0,16,16).Length==0,"no single stock end for opposed or through walls");
                        assert(!axis.ClearsDepthLevels(LabelAt(axis.Paper(rail,(apex+stock)/2)),stock,apex,.75) &&
                            !axis.ClearsDepthLevels(LabelAt(axis.Paper(rail,apex)),stock,apex,.75) &&
                            web.All(p=>axis.ClearsDepthLevels(LabelAt(p),stock,apex,.75)),
                            "TC-TAP-02 keep reference text clear of both its extension lines");
                        assert(web.Length==3 && Math.Abs((web[0]-face).Dot(axis.Along))<1e-7 &&
                            Math.Abs((web[0]-face).Dot(web[0]-face)-100)<1e-7,
                            "TC-TAP-02 keep the rail and move 10 paper mm");
                        assert(axis.ClearsDepthLevels(LabelAt(axis.Paper(rail,10)),0,20,.75),
                            "leave a wide readable reference on its own rail");
                        var outward=(axis.Paper(0,20)-axis.Paper(0,0))*((bottom?-1d:1)/(20*scale));
                        assert(outside.Length==3 && outside.Select((p,i)=>
                            Math.Abs((p-face).Dot(axis.Along))<1e-7 &&
                            Math.Abs((p-face).Dot(outward)-(6+4*i))<1e-7).All(x=>x),
                            "H13 constant clearance outside either face, no rail change");
                    }
                }
                var rd6=new Footprint(new Point(126.65,54.505),5.1,3.51,0);
                var rd3=Footprint.Segment(new Point(107.03,53.04),new Point(125.05,53.04));
                assert(rd6.Conflicts(rd3,.75) && !rd6.Translate(new Point(0,-10)).Conflicts(rd3,.75),
                    "H13 run 36 A-A extension line needs transverse escape");
            }
            assert(cuts.All(c=>DrillLayout.Printable(c,20,1) && !DrillLayout.Printable(c,20,.1) &&
                !DrillLayout.Printable(c,20,double.NaN)),"H13 reopened section readability");
            var sheet=DrillLayout.Plan(cuts,20,Array.Empty<Footprint>(),420,297,null,.75);
            // Fixed occupied areas for regression of partially dimensioned
            // existing sections. Never feed these into new-sheet placement.
            var occupied=new[]{new Footprint(new Point(94.1,171),164,125,0),
                new Footprint(new Point(385,190),30,77,0),
                new Footprint(new Point(385,98),140/Math.Sqrt(2)*.4,320/Math.Sqrt(6)*.4,0)};
            var fit=DrillLayout.Plan(cuts,20,occupied,420,297,zones,.75);
            if(fit!=null){
                assert(fit.Select((layout,i)=>DrillLayout.Printable(cuts[i],20,layout.Scale)).All(ok=>ok),"H13 readable packed sections");
                if(!vertical){
                    var boxes=occupied.Concat(fit.Select(c=>c.Box)).ToArray();
                    var rear=DrillLayout.Rear(120,90,boxes,420,297,zones,.75);
                    assert(DrillLayout.NeedsRear(bores) && !DrillLayout.NeedsRear(bores.Where(b=>b.Size.Face!=Side.Rear).ToArray()),"H05 rear view policy");
                    assert(rear!=null && rear.Scale*90>=30 && boxes.All(b=>!b.Conflicts(rear.Box,5)) &&
                        zones.Conflict(new[]{rear.Box},5)==null,"H13 seven views clear of all four template zones");
                    assert(DrillLayout.Rear(120,90,new[]{new Footprint(new Point(210,148.5),420,297,0)},420,297,zones,.75)==null,"H13 no rear space");
                    packed=true;
                }
                var used=occupied.Concat(fit.Select(p=>p.Box)).ToArray();
                assert(used.Length==6 && used.All(p=>zones.Conflict(new[]{p},2)==null) &&
                    used.Select((p,i)=>used.Skip(i+1).All(other=>!p.Conflicts(other,5))).All(v=>v),"H13 four zones and six views");
                // A retained label after the missing plane must be reserved before assigning new names.
                var pinned=new[]{LayeredCutLayout.Pinned(fit[0].Center,fit[0].Scale,fit[0].Horizontal,"K"),
                    null,LayeredCutLayout.Pinned(fit[2].Center,fit[2].Scale,fit[2].Horizontal,"A")};
                LayeredCutLayout[] Repack()=>DrillLayout.Plan(cuts,20,occupied,420,297,zones,.75,pinned:pinned);
                var restored=Repack();
                assert(restored!=null && new[]{0,2}.All(i=>restored[i].Center.X==fit[i].Center.X &&
                    restored[i].Center.Y==fit[i].Center.Y && restored[i].Horizontal==fit[i].Horizontal &&
                    restored[i].Scale==fit[i].Scale && restored[i].ExistingLabel==pinned[i].ExistingLabel),
                    "H13 retained section positions, directions, scales and labels");
                assert(restored[1].ExistingLabel==null && LayeredCutCheck.Label(restored,1)=="B",
                    "H13 new label skips existing A");
                assert(zones.Conflict(new[]{restored[1].Box},5)==null &&
                    occupied.Concat(new[]{restored[0].Box,restored[2].Box}).All(box=>!restored[1].Box.Conflicts(box,5)),
                    "H13 new plane avoids retained sections, surrounding views and four zones");
                pinned[0]=null;
                var pair=Repack();
                assert(pair!=null && LayeredCutCheck.Label(pair,0)=="B" && LayeredCutCheck.Label(pair,1)=="C" &&
                    LayeredCutCheck.Label(pair,2)=="A" && pair[2].Center.X==fit[2].Center.X &&
                    pair[2].Center.Y==fit[2].Center.Y && !pair[0].Box.Conflicts(pair[1].Box,5),
                    "H13 two missing planes with last label reserved");
                var full=new Footprint(new Point(210,148.5),420,297,0);
                assert(DrillLayout.Plan(cuts,20,new[]{full},420,297,zones,.75,pinned)==null &&
                    pinned[0]==null && pinned[1]==null && pinned[2].ExistingLabel=="A",
                    "H13 no partial plan or mutation on occupied sheet");
                pinned[2]=LayeredCutLayout.Pinned(fit[2].Center,.1,fit[2].Horizontal,"A");
                assert(Repack()==null,"H13 reject unreadable retained scale without silently rescaling");
            }
            assert(sheet!=null && sheet.All(p=>p.Scale>=1),"H13 readable on blank A3");
        }
        assert(packed,"existing section packing independent of the new sheet");
    }
}
