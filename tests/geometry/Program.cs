using SlotKind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;
using Cut=SWOffline.Layout.HoleProfile.Section;
using Shape=SWOffline.Layout.HoleProfile.Shape;
using Site=SWOffline.Layout.HoleDesign.Site;
using Record=SWOffline.Layout.HoleDesign.Record;
using Use=SWOffline.Layout.HoleDesign.Use;
using Segment=SWOffline.Layout.WindowContour.Edge;
using System;
using System.Linq;
using System.IO;
using Wall=SWOffline.Layout.BoreGeometry.Wall;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;
using SWOffline.Layout;

int checks=0;
void Assert(bool ok,string name){
    if(!ok)throw new Exception(name);
    checks++;
}
Assert(NominalText.Matches("30.125",.030125),"fraction");
Assert(NominalText.Matches(" 30,375 ",.030375),"localized decimal");
Assert(NominalText.Matches("8.1250",.008125),"trailing zero");
foreach(var invalid in new[]{"8.12","8.13","-8.125","8,12.5","8.125 mm","8125E-3","8.125±0.2","NaN",null})
    Assert(!NominalText.Matches(invalid,.008125),"unsafe nominal "+invalid);
Assert(NominalText.Matches(new[]{"10 贯穿"},.01),"slot combined");
Assert(NominalText.Matches(new[]{"10"," 贯穿"},.01),"slot split");
Assert(!NominalText.Matches(new[]{"10"," 贯穿"},.010125),"rounded slot");
Assert(!NominalText.Matches(new[]{"1","0"},.01),"multiple numbers");
foreach(var parts in new[]{new[]{"(10)"},new[]{"(","10",")"},new[]{"(10",")"},new[]{"(","10)"}})
    Assert(NominalText.Matches(parts,.01,true) && !NominalText.Matches(parts,.01,false),"reference dimension");
foreach(var parts in new[]{new[]{"10"},new[]{"(1","0)"},new[]{"(10"},new[]{"10)"},new[]{"(11)"},new[]{"(10)贯穿"}})
    Assert(!NominalText.Matches(parts,.01,true),"bad reference dimension");
CornerCases.Run(Assert);
TitleBindingCases.Run(Assert);
InlineSlotCases.Run(Assert);
ShaftCases.Run(Assert);
ShaftDetailCases.Run(Assert);
ShaftThreadDisplayCases.Run(Assert);
DetailLayoutCases.Run(Assert);
SealCases.Run(Assert);
SealLayoutCases.Run(Assert);
AxialSectionCases.Run(Assert);
KeywayCases.Run(Assert);
ReliefCases.Run(Assert);
RaisedCases.Run(Assert);
PocketCases.Run(Assert);
EdgeFinishCases.Run(Assert);
var titleCell=new TitleCell{x=361,y=29,width=48,height=18};
titleCell.Validate(420,297,"title");
Assert(titleCell.Contains(361,29,409,47),"cell exact fit");
Assert(!titleCell.Contains(360.99,29,409,47),"left overflow");
Assert(!titleCell.Contains(361,28.99,409,47),"bottom overflow");
Assert(!titleCell.Contains(361,29,409.01,47),"right overflow");
Assert(!titleCell.Contains(361,29,409,47.01),"top overflow");
Assert(!titleCell.Contains(361,29,361,47),"collapsed width");
Assert(!titleCell.Contains(361,29,409,double.NaN),"bad extent");
Assert(!titleCell.Contains(354.903,31.464,416.326,41.305),"wrapped title");
var box=new Footprint(new Point(0,0),10,2,0);
Assert(box.Inside(new Point(0,0),12,4,1),"window exact margin");
Assert(!box.Inside(new Point(0,.01),12,4,1),"window offset");
Assert(!new Footprint(new Point(86,144),10,2,Math.PI/2).Inside(new Point(86,144),12,4,1),"rotated text beyond window");
// The same relative layout after a rigid rotation exercises the
// general oriented-box solver instead of the axis-aligned fast path.
foreach(double dx in new[]{-9d,-7,-3,0,5,6,7,12})
foreach(double dy in new[]{-5d,-2,0,1,2,4})
foreach(double a13 in new[]{0d,2,9})
foreach(double b13 in new[]{0d,2,5}){
    const double theta=.47;
    var flat=new Footprint(new Point(dx,dy),a13,b13,0);
    var rotated=new Footprint(new Point(dx*Math.Cos(theta)-dy*Math.Sin(theta),
        dx*Math.Sin(theta)+dy*Math.Cos(theta)),a13,b13,theta);
    var rotatedBox=new Footprint(new Point(0,0),10,2,theta);
    Assert(Math.Abs(box.Gap(flat)-rotatedBox.Gap(rotated))<1e-8,"aligned gap matches rigid rotation");
}
var edge=Footprint.Segment(new Point(-20,1),new Point(20,1));
Assert(box.Conflicts(edge,0),"tangent");
Assert(box.Conflicts(Footprint.Segment(new Point(0,5),new Point(0,-5)),0),"crossing");
Assert(box.Conflicts(new Footprint(new Point(0,0),1,1,0),0),"contained");
Assert(!box.Conflicts(new Footprint(new Point(7,3),2,2,0),1.4),"diagonal clearance");
Assert(box.Conflicts(new Footprint(new Point(7,3),2,2,0),Math.Sqrt(2)),"exact clearance");
Assert(!box.Conflicts(new Footprint(new Point(0,6.01),10,2,Math.PI/2),0),"vertical gap");
Assert(box.Conflicts(new Footprint(new Point(0,5.99),10,2,Math.PI/2),0),"vertical overlap");
for(int i=0;i<360;i++){
    double a=i*Math.PI/180;
    var u=new Point(Math.Cos(a),Math.Sin(a));
    var v=new Point(-u.Y,u.X);
    var p=new Point(152,101);
    var first=new Footprint(p,18,3,a);
    var next=new Footprint(p+v*4,18,3,a);
    Assert(Math.Abs(first.Gap(next)-1)<1e-8,"rotation");
    Assert(!next.Conflicts(first,.99),"near miss");
    Assert(first.Conflicts(next,1),"clearance");
    Assert(first.Conflicts(Footprint.Segment(p-u*50,p+u*50),0),"line");
    Assert(!first.Conflicts(Footprint.Segment(p+v*2,p+v*2),.49),"point");
}
var label=new Footprint(new Point(15,6),10,2,Math.PI/2);
Assert(label.Inside(20,12,1),"inside sheet");
Assert(!label.Inside(20,12,1.01),"outside margin");
Assert(!label.Inside(14,12,0),"outside sheet");
foreach(var center in new[]{new Point(4,20),new Point(96,20),new Point(30,4),new Point(30,96)})
    Assert(!new Footprint(center,12,2,Math.PI/4).Inside(100,100,0),"rotated corner outside physical sheet");
Assert(new Footprint(new Point(95,5),10,10,0).Inside(100,100,0),"touching sheet boundary");
var titleArea=new ReservedArea{name="Title",x=230,y=10,width=180,height=56};
var titleZones=new SheetZones(420,297,10,new[]{titleArea});
string Hit(double x,double y,double angle=0,double gap=0)=>titleZones.Conflict(new[]{new Footprint(new Point(x,y),12,2,angle)},gap);
Assert(Hit(300,62)=="Title","inside title");
Assert(Hit(300,71,Math.PI/2)=="Title","rotated corner in title");
Assert(Hit(300,67.5,0,.5)=="Title","minimum title clearance");
Assert(Hit(300,67.6,0,.5)==null,"clear title");
Assert(Hit(15,180)!=null && Hit(16.1,180)==null,"left frame");
Assert(Hit(405,180)!=null && Hit(200,287)!=null && Hit(200,10)!=null,"other frame sides");
Assert(titleZones.Fits(420.001,297) && !titleZones.Fits(210,297),"sheet size match");
Assert(titleZones.Conflict(new[]{box,new Footprint(new Point(300,50),12,2,0)},0)!=null,"multiple fragments");
titleArea.width=2;
Assert(Hit(300,62)=="Title","immutable region during preview");
foreach(double bad in new[]{double.NaN,double.PositiveInfinity,-1,0,191}){
    titleArea.width=bad;
    try{new SheetZones(420,297,10,new[]{titleArea});throw new Exception("invalid zone accepted");}
    catch(InvalidDataException){checks++;}
}
var crowded=new double[]{0,10,12.5,15,17.5,20,22.5};
var spaced=OrdinateSpacing.Solve(crowded,4.5,45);
Assert(spaced[0]==0 && spaced[1]==5 && spaced[6]==27.5,"minimal row displacement");
Assert(OrdinateSpacing.Solve(crowded,4.5,26.99)==null,"no room");
Assert(OrdinateSpacing.Solve(new double[]{5,6,7},4,13)[2]==13,"exact fit");
Assert(OrdinateSpacing.Solve(new double[]{18,17,16},4,10,true).SequenceEqual(new double[]{18,14,10}),"mirrored exact fit");
Assert(OrdinateSpacing.Solve(new double[]{18,17,16},4,10.01,true)==null,"mirrored left boundary");
var rng=new Random(1224);
for(int i=0;i<200;i++){
    var a=new double[12];
    for(int k=1;k<a.Length;k++)a[k]=a[k-1]+rng.NextDouble()*10;
    var r=OrdinateSpacing.Solve(a,4.5,52);
    var again=OrdinateSpacing.Solve(r,4.5,52);
    var mirrored=OrdinateSpacing.Solve(a.Select(x=>120-x).ToArray(),4.5,68,true);
    Assert(mirrored!=null && mirrored.Zip(r,(m,x)=>Math.Abs(m+x-120)<1e-8).All(v=>v),"rear X symmetry");
    Assert(r[0]==a[0] && r[11]<=52,"fixed origin and bounds");
    for(int k=1;k<r.Length;k++){
        Assert(r[k]-r[k-1]>=4.5-1e-9,"order and clearance");
        Assert(Math.Abs(r[k]-again[k])<1e-9,"no drift");
    }
}
var walls=new[]{
    new Wall(-27,13,4,0,5),new Wall(-27,13,8,8,5),
    new Wall(-10,13,4,5,0),new Wall(-10,13,8,5,8),
    new Wall(10,13,8,0,3),new Wall(10,13,4,3,8),
    new Wall(27,13,4,0,4),new Wall(27,13,8,4,8),
    new Wall(-27,-13,4,0,5),new Wall(-27,-13,10,5,8),
    new Wall(-10,-13,4,8,0),new Wall(10,-13,4,5,8)};
var bore=BoreGeometry.Classify(0,8,walls.Reverse());
foreach(var b in bore){
    var expected=b.Size.Type==Kind.Through?32:b.Size.Type==Kind.Blind?12:
        b.Size.Outer==10?95:b.Size.Depth==4?80:68;
    Assert(Math.Abs(b.Size.RemovedVolume(8)-expected*Math.PI)<1e-8,"analytic removed volume");
}
Assert(bore.Length==7 && bore.GroupBy(b=>b.Size).Count()==6,"distinct bore groups");
Assert(bore.Count(b=>b.Size.Equals(new BoreGeometry.Spec(Kind.Counterbore,Side.Front,4,8,3)))==2,"paired");
Assert(bore.Single(b=>b.Size.Face==Side.Rear).X==10,"rear shoulder");
Assert(bore.Single(b=>b.Size.Type==Kind.Through).X==-10,"through");
Assert(bore.Single(b=>b.Size.Type==Kind.Blind).Size.Depth==3,"blind");
Assert(BoreGeometry.Classify(-8,0,new[]{new Wall(0,0,4,-8,-6)})[0].Size.Face==Side.Rear,"rear blind");
void Reject(params Wall[] input){
    try{BoreGeometry.Classify(0,8,input);Assert(false,"invalid bore accepted");}
    catch(InvalidDataException){checks++;}
}
Reject();
Reject(new Wall(0,0,4,1,7));
Reject(new Wall(0,0,4,0,3),new Wall(0,0,8,4,8));
Reject(new Wall(0,0,4,0,5),new Wall(0,0,8,4,8));
Reject(new Wall(0,0,4,0,3),new Wall(0,0,4,3,8));
Reject(new Wall(0,0,4,0,2),new Wall(0,0,5,2,4),new Wall(0,0,6,4,8));
Reject(new Wall(0,0,double.NaN,0,8));
Reject(new Wall(0,0,4,0,5),new Wall(0,0,8,5,7));
var rect=new Segment[]{
    new(new(0,0),new(0,10)),new(new(20,0),new(0,0)),
    new(new(20,10),new(20,0)),new(new(0,10),new(20,10))};
Assert(new WindowContour(rect).Radius==0,"plain window");
var rounded=new Segment[]{
    new(new(0,2),new(0,8)),new(new(20,8),new(20,2)),
    new(new(2,10),new(18,10)),new(new(18,0),new(2,0)),
    new(new(2,0),new(0,2),new(2,2),Math.PI/2,new(2-Math.Sqrt(2),2-Math.Sqrt(2))),
    new(new(18,0),new(20,2),new(18,2),Math.PI/2,new(18+Math.Sqrt(2),2-Math.Sqrt(2))),
    new(new(0,8),new(2,10),new(2,8),Math.PI/2,new(2-Math.Sqrt(2),8+Math.Sqrt(2))),
    new(new(18,10),new(20,8),new(18,8),Math.PI/2,new(18+Math.Sqrt(2),8+Math.Sqrt(2)))};
var aperture=new WindowContour(rounded.Reverse().ToArray());
Assert(aperture.Radius==2 && aperture.ArcCount==4 && aperture.Right==20,"four tangent fillets");
var slot=new Segment[]{
    new(new(0,0),new(0,10),new(0,5),Math.PI,new(-5,5)),rect[1],
    new(new(20,10),new(20,0),new(20,5),Math.PI,new(25,5)),rect[3]};
var track=new WindowContour(slot);
Assert(track.Left==-5 && track.Right==25 && track.Radius==5,"slot tips");
Point Swap(Point p)=>new Point(p.Y,p.X);
var vertical=new WindowContour(slot.Select(e=>new Segment(Swap(e.B),Swap(e.A),Swap(e.Center),e.Sweep,Swap(e.Mid))).ToArray());
Assert(vertical.Bottom==-5 && vertical.Top==25,"vertical slot tips");
Segment[] MoveSlot(double dx,bool swap,double dy=0){
    Point Move(Point p)=>(swap?Swap(p):p)+new Point(dx,dy);
    return slot.Select(e=>new Segment(Move(e.B),Move(e.A),Move(e.Center),e.Sweep,Move(e.Mid))).ToArray();
}
var duo=slot.Zip(MoveSlot(40,true),(a,b)=>new[]{a,b}).SelectMany(p=>p).ToArray();
var loops=WindowContour.Split(duo);
Assert(loops.Length==2 && loops.All(ids=>ids.Length==4 && ids.All(i=>i%2==ids[0]%2)),"separate equal-width contours");
Assert(WindowContour.Split(rounded).Single().Length==8,"keep window together");
foreach(bool alongY in new[]{true,false}){
    var primary=MoveSlot(0,alongY);
    var second=MoveSlot(alongY?28:0,alongY,alongY?0:28);
    var pair=primary.Zip(second,(a,b)=>new[]{a,b}).SelectMany(p=>p).ToArray();
    for(int shift=0;shift<8;shift++){
        var shuffled=pair.Skip(shift).Concat(pair.Take(shift)).ToArray();
        var ids=WindowContour.Split(shuffled);
        Assert(ids.Length==2 && ids.All(g=>g.Length==4 && g.All(i=>i%2==g[0]%2)),"parallel rails stay paired");
    }
    var third=MoveSlot(alongY?56:0,alongY,alongY?0:56);
    var trio=Enumerable.Range(0,4).SelectMany(i=>new[]{third[i],primary[i],second[i]}).ToArray();
    for(int shift=0;shift<trio.Length;shift++){
        var ids=WindowContour.Split(trio.Skip(shift).Concat(trio.Take(shift)).ToArray());
        Assert(ids.Length==3 && ids.All(g=>g.Length==4 && g.All(i=>i%3==g[0]%3)),"three independent slots");
    }
    foreach(int lane in new[]{5,33}){
        var conflict=MoveSlot(alongY?lane:40,alongY,alongY?40:lane);
        Assert(WindowContour.Split(pair.Concat(conflict).ToArray()).Length==3,"third projected lane can be staggered");
    }
    foreach(var distance in new[]{9,10}){
        var close=MoveSlot(alongY?distance:40,alongY,alongY?40:distance);
        Assert(WindowContour.Split(primary.Concat(close).ToArray()).Length==2,"width projection alone is not a cut intersection");
    }
}
foreach(var bad in new[]{MoveSlot(30,false),MoveSlot(15,true),MoveSlot(25,true),slot,rect}){
    try{WindowContour.Split(slot.Concat(bad).ToArray());Assert(false,"unsafe pair accepted");}
    catch(InvalidDataException){checks++;}
}
void BadContour(Segment[] contour){
    try{new WindowContour(contour);Assert(false,"invalid contour accepted");}
    catch(InvalidDataException){checks++;}
}
BadContour(rounded.Skip(1).ToArray());
BadContour(rect.Take(3).Append(rect[0]).ToArray());
BadContour(slot.Skip(1).Append(new Segment(new(0,0),new(0,10),new(0,5),Math.PI,new(5,5))).ToArray());
BadContour(rounded.Take(7).Append(rounded[4]).ToArray());
BadContour(rounded.Take(7).Append(new Segment(new(18,10),new(20,8),new(18,8),3*Math.PI/2,rounded[7].Mid)).ToArray());
Assert(PrintFit.Factor(420,297,420,297,0)==1,"A3 original");
Assert(PrintFit.Factor(297,420,420,297,0)==1,"rotate");
Assert(PrintFit.Factor(210,297,420,297,5)==1,"do not enlarge small sheets");
Assert(Math.Abs(PrintFit.Factor(420,297,210,297,5)-200d/297)<1e-9,"A4 margins");
Assert(PrintFit.Summary(420,297,double.PositiveInfinity).Contains("无法"),"unknown text height");
try{PrintFit.Factor(420,297,210,297,105);Assert(false,"zero printable area");}
catch(ArgumentOutOfRangeException){checks++;}
Assert(PrintFit.Summary(420,297,3.5,160,100,16).Contains("A4") && PrintFit.Summary(420,297,3.5,160,100,16).Contains("侧宽"),"estimate view size");
foreach(bool portrait in new[]{false,true}){
    var printA4=PrintFit.Summary(portrait?210:297,portrait?297:210,4,80,50,8);
    Assert(printA4.StartsWith("A4 ") && printA4.Contains("实际大小 100%") && printA4.Contains("80 × 50 mm") &&
        printA4.Contains("侧宽 8 mm") && !printA4.Contains("适配约") && !printA4.Contains("A3"),"A4 actual print, no shrink");
    var printA3=PrintFit.Summary(portrait?297:420,portrait?420:297,3.5,120,90,10);
    Assert(printA3.StartsWith("A3 ") && printA3.Contains("120 × 90 mm") && printA3.Contains("侧宽 10 mm") &&
        printA3.Contains("仅对照") && printA3.IndexOf("100%")<printA3.IndexOf("A4 适配"),"A3 actual before A4 comparison");
}
Assert(PrintFit.Summary(211,297,4).StartsWith("自定义纸幅"),"do not relabel custom sheet");
var sections=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"sections.csv")).Skip(1)
    .Select(row=>row.Split(',').Select(s=>double.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToArray())
    .GroupBy(a=>(X:a[0],Y:a[1])).OrderByDescending(g=>g.Key.Y).ThenBy(g=>g.Key.X).ToArray();
var sample=sections.Select(g=>new HoleProfile(20,g.Select(a=>new Cut(a[2],a[3],a[4],a[5])))).ToArray();
Assert(sample.Length==12,"STEP holes");
Assert(sample[0].Type==Shape.Straight && sample[0].Through && sample[0].Walls[0].A==8,"plain");
Assert(!sample[1].Through && sample[1].Depth==12 && sample[1].TipAngle==0,"flat blind");
Assert(!sample[2].Through && sample[2].Depth==12 && Math.Abs(sample[2].TipAngle-118)<.001,"drill tip excluded");
Assert(sample[3].Type==Shape.Counterbore && !sample[3].Rear && sample[3].Walls[0].End==5,"front counterbore");
Assert(sample[4].Type==Shape.Counterbore && sample[4].Rear && sample[4].Walls[0].End==5,"rear counterbore");
Assert(sample[5].Type==Shape.Countersink && Math.Abs(sample[5].EntryAngle-90)<.001,"entry cone");
Assert(sample[6].Type==Shape.Stepped && sample[6].Walls.Select(s=>s.End).SequenceEqual(new double[]{4,10,20}),"stages");
Assert(sample[7].Type==Shape.Taper && Math.Abs(sample[7].Taper-.1)<1e-8,"taper");
Assert(sample[8].Walls.SequenceEqual(sample[0].Walls),"pin fit cannot be inferred");
Assert(sample[9].Through && sample[9].Walls[0].A==8.5 && sample[9].Type==Shape.Straight,"thread pilot");
Assert(!sample[10].Through && sample[10].Depth==16 && Math.Abs(sample[10].TipAngle-118)<.001,"blind pilot");
Assert(sample[11].Type==Shape.ConicalShoulder && Math.Abs(sample[11].ShoulderAngle-90)<.001 && sample[11].Walls[0].End==4 && sample[11].Depth==14 && Math.Abs(sample[11].TipAngle-118)<.001,"compound blind");
void RejectProfile(params Cut[] parts){
    try{new HoleProfile(20,parts);Assert(false,"invalid profile accepted");}
    catch(InvalidDataException){checks++;}
}
RejectProfile(new Cut(0,7,8,8),new Cut(12,20,8,8));
RejectProfile(new Cut(0,9,8,8),new Cut(8,20,7,7));
RejectProfile(new Cut(0,5,12,8),new Cut(5,20,7,7));
RejectProfile(new Cut(0,5,12,12),new Cut(5,12,6,6),new Cut(12,20,12,12));
RejectProfile(new Cut(0,12,10,10),new Cut(12,20,10,0));
// Simulated persistent references. Design intent is supplied separately from the STEP walls.
{
    const string config="plate", revision="R1", basis="drawing-A";
    var sites=sections.Select((g,i)=>new Site($"hole-{i+1}",g.Key.X,g.Key.Y,sample[i])).ToArray();
    Record Plain(Site site)=>new Record(site,config,revision,Use.Plain,basis);
    var design=sites.Select(Plain).ToArray();
    design[8]=new Record(sites[8],config,revision,Use.Pin,basis,"H7",8);
    design[9]=new Record(sites[9],config,revision,Use.Thread,basis,"6H",10,1.5,20);
    design[10]=new Record(sites[10],config,revision,Use.Thread,basis,"6H",10,1.5,12);
    var groups=HoleDesign.Group(sites,design.Reverse().ToArray(),config,revision);
    Assert(groups.Length==12 && groups.All(g=>g.Length==1),"design separates 01/09 and 10/11");
    var ordinary=design.ToArray();
    ordinary[8]=Plain(sites[8]);
    var combined=HoleDesign.Group(sites,ordinary,config,revision);
    Assert(combined.Length==11 && combined.Count(g=>g.Length==2 && g.Contains(sites[0]) && g.Contains(sites[8]))==1,
        "only two plain diameter 8 holes merge");
    void Invalid(string label,Site[] actual,Record[] records,string cfg=config,string rev=revision){
        try{HoleDesign.Group(actual,records,cfg,rev);Assert(false,"accepted "+label);}
        catch(InvalidDataException){checks++;}
    }
    Invalid("stale configuration",sites,design,"other");
    Invalid("stale revision",sites,design,config,"R2");
    Invalid("missing thread",sites,design.Where((_,i)=>i!=9).ToArray());
    Invalid("conflicting fit",sites,design.Append(Plain(sites[8])).ToArray());
    Invalid("duplicate record",sites,design.Append(design[0]).ToArray());
    Invalid("unmatched design",sites.Skip(1).ToArray(),design);
    void Changed(Site replacement)=>Invalid("changed site",sites.Skip(1).Prepend(replacement).ToArray(),design);
    Changed(new Site("replacement",15,75,sample[0]));
    Changed(new Site("hole-9",15,75,sample[0]));
    Changed(new Site("hole-1",16,75,sample[0]));
    Changed(new Site("hole-1",15,75,sample[2]));
    Changed(new Site("hole-1",double.NaN,75,sample[0]));
    void BadIntent(int index,Record replacement)=>
        Invalid("invalid intent",sites,design.Select((r,i)=>i==index?replacement:r).ToArray());
    BadIntent(8,new Record(sites[8],config,revision,Use.Pin,"","H7",8));
    BadIntent(8,new Record(sites[8],config,revision,Use.Pin,basis,"",8));
    BadIntent(8,new Record(sites[8],config,revision,Use.Pin,basis,"H7",9));
    BadIntent(9,new Record(sites[9],config,revision,Use.Thread,basis,"6H",10,double.NaN,20));
    BadIntent(10,new Record(sites[10],config,revision,Use.Thread,basis,"6H",10,1.5,17));
    BadIntent(10,new Record(sites[10],config,revision,Use.Thread,basis,"6H",10,1.5,double.NaN));
}
{
    const string cfg="Plate-A";
    var props=new System.Collections.Generic.Dictionary<string,string>{
        ["SWP_Holes"]="1|Plate-A|R3|4",
        ["SWP_Hole_1"]="A|10|15|20|front|through|8|20|plain|0|0|0||D1",
        ["SWP_Hole_2"]="B|30|15|20|front|through|8|20|pin|8|0|0|H7|D2",
        ["SWP_Hole_3"]="C|50|15|20|back|blind|8.5|16|thread|10|1.5|12|6H|D3",
        ["SWP_Hole_4"]="D|70|15|20|front|through|8.5|20|thread|10|1.5|20|6H|D4"
    };
    string Get(string key)=>props.TryGetValue(key,out var value)?value:null;
    var records=HoleSchedule.Read(Get,cfg,4);
    Assert(records.Length==4 && records.All(r=>r.Configuration==cfg && r.Revision=="R3"),"configuration-specific schedule");
    var pin=records.Single(r=>r.Site.Id=="B");
    var rearTap=records.Single(r=>r.Site.Id=="C");
    Assert(pin.Purpose==Use.Pin && pin.Tolerance=="H7" && pin.Nominal==8 && pin.Basis=="D2","explicit pin basis");
    Assert(rearTap.Site.Profile.Rear && !rearTap.Site.Profile.Through && rearTap.Site.Profile.Depth==16 &&
        rearTap.Site.Profile.Remaining==4 && rearTap.Site.Profile.Walls[0].A==8.5 && rearTap.ThreadDepth==12 &&
        rearTap.Pitch==1.5 && rearTap.Purpose==Use.Thread,"rear flat blind tap separates drill and thread depth");
    Assert(HoleDesign.Group(records.Select(r=>r.Site).ToArray(),records,cfg,"R3").Length==4,
        "plain and pin of same diameter stay separate");
    var ordinarySpec=new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,8,0,0);
    var tapSpec=new BoreGeometry.Spec(BoreGeometry.Kind.Blind,BoreGeometry.Side.Rear,8.5,0,16);
    var labels=new[]{new BoreGeometry.Spec(ordinarySpec,records[0]),new BoreGeometry.Spec(ordinarySpec,pin),
        new BoreGeometry.Spec(tapSpec,rearTap),new BoreGeometry.Spec(
            new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,8.5,0,0),records[3])};
    Assert(labels.GroupBy(x=>x).Count()==4,"native bore grouping preserves fit");
    Assert(BoreGeometry.Expected(labels[0],2)=="2X<MOD-DIAM>8贯穿","plain quantity");
    Assert(BoreGeometry.Expected(labels[1],1)=="<MOD-DIAM>8贯穿销孔配合H7","pin fit");
    Assert(BoreGeometry.Expected(labels[2],1)=="反面M10<HOLE-DEPTH>12底孔<MOD-DIAM>8.5<HOLE-DEPTH>16","rear tap and pilot");
    Assert(BoreGeometry.Expected(labels[3],1)=="M10","through tap");
    RejectRow("SWP_Hole_4",Get("SWP_Hole_4").Replace("6H","6h"));
    void RejectRow(string key,string replacement){
        try{HoleSchedule.Read(k=>k==key?replacement:Get(k),cfg,4);Assert(false,"accepted schedule "+key+" "+replacement);}
        catch(InvalidDataException ex){Assert(ex.Message.StartsWith("H20"),"schedule error code");}
    }
    foreach(var header in new[]{null,"3|Plate-A|R3|4","1|Plate-B|R3|4","1|Plate-A||4","1|Plate-A|R3|3"})
        RejectRow("SWP_Holes",header);
    RejectRow("SWP_Hole_2",null);
    RejectRow("SWP_Hole_1",Get("SWP_Hole_1").Replace("0||","0|H7|"));
    RejectRow("SWP_Hole_2",Get("SWP_Hole_2").Replace("B|","A|"));
    RejectRow("SWP_Hole_2",Get("SWP_Hole_2").Replace("|30|","|10|"));
    RejectRow("SWP_Hole_2",Get("SWP_Hole_2").Replace("H7",""));
    foreach(var row in new[]{("8.5","8,5"),("8.5","NaN"),("back","side"),("blind","through"),
        ("|16|","|20|"),("|12|","|17|"),("D3",""),("D3","D3|extra"),("thread","unknown")})
        RejectRow("SWP_Hole_3",Get("SWP_Hole_3").Replace(row.Item1,row.Item2));
    RejectRow("SWP_Hole_4",Get("SWP_Hole_4").Replace("front","back"));
    RejectRow("SWP_Hole_4",Get("SWP_Hole_4").Replace("|20|thread","|12|thread"));
    RejectRow("SWP_Hole_4",Get("SWP_Hole_4").Replace("1.5|20","1.5|12"));
    RejectRow("SWP_Hole_3",Get("SWP_Hole_3")+"|118");
}
{
    const string row="H11|50|15|20|front|blind|8.5|16|thread|10|1.5|12|6H|D11";
    Record ReadTap(string value)=>HoleSchedule.Read(k=>k=="SWP_Holes"?"2|Plate-A|R4|1":
        k=="SWP_Hole_1"?value:null,"Plate-A",1).Single();
    void RejectTap(Action run,string reason){
        try{run();Assert(false,"accepted "+reason);}
        catch(InvalidDataException e){Assert(e.Message.StartsWith("H20"),"H20 expected for "+reason);}
    }
    RejectTap(()=>ReadTap(row),"missing v2 angle");
    foreach(var angle in new[]{"","-1","180","181","NaN","90"})
        RejectTap(()=>ReadTap(row+"|"+angle),"invalid or breaking tip "+angle);
    RejectTap(()=>ReadTap(row.Replace("|12|","|17|")+"|118"),"effective thread entering drill point");
    RejectTap(()=>ReadTap(row.Replace("blind|8.5|16","through|8.5|20").Replace("|12|","|20|")+"|118"),
        "tip on through thread");
    foreach(bool back in new[]{false,true}){
        string entry=back?row.Replace("front","back"):row;
        var design=ReadTap(entry+"|118");
        var p=design.Site.Profile;
        Assert(p.Rear==back && !p.Through && p.Depth==16 && design.ThreadDepth==12 &&
            Math.Abs(p.TipAngle-118)<1e-6 && Math.Abs(p.FullDepth-18.553657631)<1e-8 &&
            Math.Abs(p.Remaining-1.446342369)<1e-8,"H11 thread, wall and apex depths "+back);
        Site[][] Match(HoleProfile actual)=>HoleDesign.Group(new[]{new Site("H11",50,15,actual)},
            new[]{design},"Plate-A","R4");
        var measured=new HoleProfile(20,back?
            new[]{new Cut(1.446342,4,0,8.5),new Cut(4,20,8.5,8.5)}:
            new[]{new Cut(0,16,8.5,8.5),new Cut(16,18.553658,8.5,0)});
        Assert(Match(measured).Single().Single().Profile==measured,"six-place H11 apex "+back);
        var flat=ReadTap(entry+"|0");
        Assert(flat.Site.Profile.TipAngle==0 && flat.Site.Profile.Remaining==4,"explicit flat bottom "+back);
        RejectTap(()=>Match(flat.Site.Profile),"missing drill point");
        RejectTap(()=>Match(ReadTap(entry+"|120").Site.Profile),"different drill angle");
    }
}
var slotRows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"slot-walls.csv")).Skip(1)
    .Select(row=>row.Split(',').Select(s=>double.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();
SlotProfile ReadSlot(int number){
    var layers=slotRows.Where(a=>a[0]==number).GroupBy(a=>(a[1],a[2])).Select(g=>
        new Layer(g.Key.Item1,g.Key.Item2,g.Select(r=>new Segment(new(r[3],r[4]),new(r[5],r[6]),new(r[9],r[10]),r[11],new(r[7],r[8]))).Reverse().ToArray(),150));
    return new SlotProfile(16,slotRows.First(a=>a[0]==number)[12],layers.Reverse().ToArray());
}
var slots=Enumerable.Range(1,11).ToDictionary(i=>i,ReadSlot);
Layer First(int i)=>slots[i].Layers.First();
Assert(slots[1].Type==SlotKind.Through && First(1).Length==34 && First(1).Pitch==24 && First(1).Width==10,"slot length vs pitch");
Assert(slots[2].Type==SlotKind.FrontBlind && slots[2].Depth==6,"front pocket");
Assert(First(3).Open && First(3).Length==33 && First(3).Width==10,"stock exit");
Assert(First(4).Degrees==90 && First(4).Pitch==22,"vertical");
Assert(Math.Abs(First(5).Degrees-30)<1e-6 && Math.Abs(First(5).Length-34)<1e-6 && slots[5].Depth==7,"angled");
Assert(slots[6].Type==SlotKind.RearBlind && slots[6].Depth==5,"rear");
Assert(slots[7].Type==SlotKind.Opposed && slots[7].Web==5,"not through");
Assert(First(8).Radius==4 && First(8).Width==22 && First(8).Length==36 && First(8).Arcs==4,"window");
Assert(slots[9].Type==SlotKind.Stepped && slots[9].Depth==4 && First(9).Width==8,"step");
Assert(slots[10].Type==SlotKind.Dovetail && slots[10].Depth==8 && Math.Abs(slots[10].FlankAngle-60)<1e-6 &&
    Math.Abs(First(10).Width-21.2376043)<1e-6 && slots[10].Layers.Last().Width==12,"undercut");
Assert(slots[11].Type==SlotKind.Tee && slots[11].Depth==11 && First(11).Width==20 && slots[11].Layers.Last().Width==10,"T groove");
void BadSlot(int site,params Layer[] layers){
    try{new SlotProfile(16,slotRows.First(a=>a[0]==site)[12],layers);Assert(false,"invalid slot accepted");}
    catch(InvalidDataException){checks++;}
}
BadSlot(1,First(1),First(2));
BadSlot(9,First(9));
BadSlot(7,First(7));
BadSlot(10,First(10),First(10),slots[10].Layers.Last());
BadSlot(10,slots[10].Layers.Skip(1).Take(3).ToArray());
var gbPlanZones=new SheetZones(420,297,10,new[]{new ReservedArea{name="title",x=230,y=10,width=180,height=56}});
SheetPlan FitPlate(double factor,bool automatic=true,double manual=1)=>SheetPlan.Choose(80*factor,50*factor,8*factor,420,297,gbPlanZones,automatic,manual);
foreach(var f in new[]{1d,2d,4d,10d}){
    var plan=FitPlate(f);
    Assert(plan.Scale==2/f && Math.Abs(plan.IsoScale-.8/f)<1e-8,"matching sheet projections");
    Assert(plan.X==166 && plan.Y==192 && plan.SideX==353 && plan.IsoY==104,"A3 centres");
}
Assert(FitPlate(1,false).Scale==1,"manual scale preserved");
Assert(FitPlate(.5).Scale>2,"small plate enlarged");
try{FitPlate(4,false,2);Assert(false,"oversize accepted");}catch(InvalidDataException){checks++;}
try{FitPlate(1000);Assert(false,"no fit");}catch(InvalidDataException){checks++;}
var a4Zones=new SheetZones(210,297,10,new[]{new ReservedArea{name="title",x=10,y=10,width=190,height=56}});
var a4=SheetPlan.Choose(80,50,8,210,297,a4Zones,true,.5);
Assert(a4.Scale==1 && a4.IsoScale==.8 && a4.SideX>a4.IsoX,"portrait layout");
Assert(a4.IsoY-31>71 && a4.Y-72>a4.IsoY+36,"portrait title and rail clearance");
try{SheetPlan.Choose(80,50,8,210,297,a4Zones,false,2);Assert(false,"A4 excessive scale");}catch(InvalidDataException){checks++;}
foreach(bool verticalDim in new[]{false,true}){
    Footprint Stub(double a,double b,double row)=>verticalDim?
        Footprint.Segment(new(row,a),new(row,b)):Footprint.Segment(new(a,row),new(b,row));
    var tip=Stub(208,214.35,45);
    Assert(tip.AlongWidth(verticalDim) && !tip.AlongWidth(!verticalDim),"ignore witnesses");
    Assert(tip.Conflicts(Stub(218,211.65,45),.75),"outside arrows overlap");
    Assert(!tip.Conflicts(Stub(218,211.65,39),.75),"staggered outside arrows");
    Assert(!tip.Conflicts(Stub(224,217.65,45),.75),"wide gap unchanged");
}
AxialCases.Run(Assert);
DrillLayoutCases.Run(Assert);
DrillSectionCases.Run(Assert);
SinkCases.Run(Assert);
StepScheduleCases.Run(Assert);
StepWitnessCases.Run(Assert);
TaperPlaneCases.Run(Assert);
TaperScheduleCases.Run(Assert);
TaperWitnessCases.Run(Assert);
ShoulderPlaneCases.Run(Assert);
ShoulderScheduleCases.Run(Assert);
ShoulderWitnessCases.Run(Assert);
CounterPlaneCases.Run(Assert);
CounterScheduleCases.Run(Assert);
CompoundScheduleCases.Run(Assert);
CompoundWizardCases.Run(Assert);
MixedHoleCases.Run(Assert);
BoreSectionAuditCases.Run(Assert);
TapDefinitionCases.Run(Assert);
PinFitCases.Run(Assert);
PlateBenchmarkCases.Run(Assert);
WizardTapCases.Run(Assert);
ThreadArcCases.Run(Assert);
ChannelCases.Run(Assert);
ChannelDesignCases.Run(Assert);
ChannelSheetCases.Run(Assert);
UndercutCases.Run(Assert);
UndercutDesignCases.Run(Assert);
LayeredPlateCases.Run(Assert);
RightNotchCases.Run(Assert);
R3ClosedCases.Run(Assert);
EdgeNotchCases.Run(Assert);
LayerRecordCases.Run(Assert);
DensePlateCases.Run(Assert);
MixedBlindCases.Run(Assert);
MixedSinkCases.Run(Assert);
MixedShoulderCases.Run(Assert);
MixedStepCases.Run(Assert);
ScheduleSealCases.Run(Assert);
OrdinateSubsetCases.Run(Assert);
LayeredHoleScheduleCases.Run(Assert);
InclinedThroughCases.Run(Assert);
WindowCornersCases.Run(Assert);
DraftPairCases.Run(Assert);
AssemblyBatchCases.Run(Assert);
PlateConsentCases.Run(Assert);
CalloutSearchCases.Run(Assert);
SWOffline.DrawingTrial.FailedSaveCases(Assert);
Assert(SWOffline.SaveIssueTrial.Classify("副本保存失败或存在警告。")=="save-failed-or-warning" &&
    SWOffline.SaveIssueTrial.Classify("交付副本已变化，请重新复核。")=="changed-before-publish",
    "save failure differs from final verification");
const string exportFailure="PDF 导出未通过（错误 1，警告 2）。本次未交付，请检查导出设置。";
Assert(SWOffline.SaveIssueTrial.Classify(exportFailure)=="PDF-export/1/2","whitelist export format and error numbers");
foreach(var unknown in new[]{null,"","private "+exportFailure,exportFailure+"\n",exportFailure.Replace("错误 1","错误 9999999999"),
    "H53 组合螺纹孔","example.SLDPRT"})
    Assert(SWOffline.SaveIssueTrial.Classify(unknown)==null,"unknown dialog text stays out of receipt");
MixedSectionCases.Run(Assert);
SquareWindowCases.Run(Assert);
LayeredSheetCases.Run(Assert);
SlotFragmentCases.Run(Assert);
ArcSlotCases.Run(Assert);
Console.WriteLine($"PASS {checks} geometry checks");
