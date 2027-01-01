using System;
using System.Linq;
using SWOffline.Layout;

internal static class CalloutSearchCases {
    internal static void Run(Action<bool,string> assert){
        Footprint Box(double x,double y,double w,double h,double a=0)=>new Footprint(new Point(x,y),w,h,a);
        var extent=CalloutSearch.NoteBounds(new[]{.021,.085,0,.046,.096,0});
        assert(extent!=null && Math.Abs(extent.Low(true)-21)<1e-8 && Math.Abs(extent.High(false)-96)<1e-8 &&
            extent.Conflicts(Box(32,90,1,1),.75) && !extent.Conflicts(Box(48,90,1,1),.75),
            "native note envelope uses sheet mm and protects the gap between rows");
        assert(CalloutSearch.NoteBounds(null)==null && CalloutSearch.NoteBounds(new double[4])==null &&
            CalloutSearch.NoteBounds(new double[6])==null &&
            CalloutSearch.NoteBounds(new[]{.1,0,0,.2,.2,double.NaN})==null &&
            CalloutSearch.NoteBounds(new[]{.3,0,0,.2,.2,0})==null &&
            CalloutSearch.NoteBounds(new[]{0d,0,0,double.MaxValue,.2,0})==null,
            "invalid note envelopes cannot grant clearance");
        double[] Line(double x,double y,double tx,double ty)=>new[]{0d,0,0,0,x*.001,y*.001,0,tx*.001,ty*.001,0};
        var shelf=Line(59,112,74,112);
        var diagonal130=Line(119,127,74,112);
        var symbol=Line(60,109,66,109);
        assert(CalloutSearch.TryShelf(new[]{diagonal130,symbol,shelf},out var lo,out var hi) &&
            Math.Abs(lo.X-59)<1e-6 && Math.Abs(hi.X-74)<1e-6,"native shelf joins leader, not symbol");
        assert(CalloutSearch.TryShelf(new[]{Line(74,112,59,112),Line(74,112,119,127)},out _,out _),
            "reversed line records");
        foreach(var bad in new[]{new[]{diagonal130,symbol},new[]{diagonal130,shelf,shelf},new[]{diagonal130,Line(59,112,73,112)},
            new[]{diagonal130,shelf,new double[9]},new[]{diagonal130,Line(59,double.NaN,74,112)}})
            assert(!CalloutSearch.TryShelf(bad,out _,out _),"missing, detached, malformed or duplicate shelf");
        bool Split(double top,double lower)=>CalloutSearch.Straddles(lo,hi,new[]{
            (new Point(59,112+top-1.75),3.5),(new Point(59,112+lower-1.75),3.5),(new Point(63,112+lower-1.75),3.5)});
        assert(Split(2.5,-2.5) && !Split(6.726,2.21) && !Split(6.709,2.195) && !Split(-2.5,2.5) &&
            !Split(2.5,-.4) && !Split(2.5,0),"both R130 rows above the horizontal must block delivery");
        // R136 X35, positions relative to the left end of the native shelf.
        bool Measured(double head=-.305,double cut=-5.296,double bottom=-5.127,double top=-.056,
                      double h=3.5,double tail=-5.296)=>CalloutSearch.NativeRows(new Point(0,0),new Point(27.981,0),
            new[]{(new Point(11.798,head),h),(new Point(6.385,cut),3.5),(new Point(12,tail),3.5)},bottom,top);
        assert(Measured(),"R136 equal-height display anchors resolve against the complete lower text extent");
        assert(!Measured(head:4.1) && !Measured(head:-2) && !Measured(tail:-2.5) &&
            !Measured(bottom:-2,top:3) && !Measured(h:2.8) && !Measured(h:double.NaN) &&
            !Measured(bottom:double.NaN) && !Measured(bottom:-6,top:2) &&
            !Measured(head:.695,cut:-4.296,bottom:-4.127,top:.944,tail:-2.796),
            "do not normalize a broken row, mixed type size, wrapped note or displaced fragment into passing");
        assert(!Measured(head:.895,cut:-4.096,bottom:-3.927,top:1.144,tail:-4.096),
            "translating both notes across a fixed shelf still fails");
        var all=CalloutSearch.NoteBounds(new[]{.05845,.17035,0,.11930,.19381,0});
        var leader127=new[]{.11937,.17013,0,.07427,.18697,0};
        var rows127=new[]{(new Point(58.5,190),3.5),(new Point(58.5,183.5),3.5)};
        var block=CalloutSearch.LinkedText(all,leader127,rows127,out var diag);
        assert(block.High(true)<85 && block.Low(false)<=180 && block.High(false)>=193.8 &&
            block.Conflicts(Box(65,187,1,1),.25) && !block.Conflicts(Box(110,174,2,2),.25) &&
            diag.Conflicts(Box(110,174,2,2),.25),"R127 text clears the plate while the diagonal remains protected");
        // Combine R137 tip/extent measurements with the R136 relative anchors.
        // The upper anchor is below the shelf but the glyphs are above it.
        var full137=CalloutSearch.NoteBounds(new[]{.03745,.10085,0,.09830,.12431,0});
        var path137=new[]{.09837,.10063,0,.06593,.11929,0};
        var rows137=new[]{(new Point(49.747,118.985),3.5),(new Point(44.334,113.994),3.5)};
        var native137=new[]{Line(37.949,119.29,65.93,119.29),Line(65.93,119.29,98.37,100.63)};
        var cut137=new[]{.044,.114163,0,.060,.119234,0};
        assert(CalloutSearch.LinkedText(full137,path137,rows137,out _) == full137,
            "unverified shelf retains the original footprint");
        var linked137=CalloutSearch.LinkedText(full137,path137,rows137,out var leg137,cut137,native137);
        assert(linked137.High(true)<70 && linked137.Low(false)<=114.163 &&
            linked137.Conflicts(Box(52,119,1,1),.25) && !linked137.Conflicts(Box(90,105.4,1,1),.25) &&
            leg137!=null && leg137.Conflicts(Box(90,105.4,1,1),.25),
            "R137 normalized rows protect the shelf and the actual sloped leader separately");
        assert(CalloutSearch.LinkedText(full137,path137,rows137,out _,cut137,new[]{native137[0]})==full137 &&
            CalloutSearch.LinkedText(full137,path137,rows137,out _,cut137,new[]{
                Line(37.949,118,65.93,118),Line(65.93,118,98.37,100.63)})==full137 &&
            CalloutSearch.LinkedText(full137,path137,rows137,out _,new[]{.044,.114163,0,.068,.119234,0},native137)==full137,
            "no splitting a missing, mismatched or undersized shelf");
        var backwards=leader127.Skip(3).Concat(leader127.Take(3)).ToArray();
        assert(CalloutSearch.LinkedText(all,backwards,rows127,out var backLine).High(true)==block.High(true) &&
            backLine!=null,"either order of linked note leader endpoints");
        foreach(var points in new[]{null,new double[3],new double[6],new[]{.11,.17,0,.074,.19,0},
            new[]{.11937,.17013,0,.07427,.18697,0,.099,.18697,0},new[]{double.NaN,.1,0,.15,.2,0}})
            assert(CalloutSearch.LinkedText(all,points,rows127,out var line127)==all && line127==null,
                "unverified or folded leader keeps the full envelope");
        assert(CalloutSearch.LinkedText(all,leader127,rows127.Take(1).ToArray(),out _)==all &&
            CalloutSearch.LinkedText(all,leader127,new[]{rows127[0],(new Point(80,182),3.5)},out _)==all &&
            CalloutSearch.LinkedText(all,leader127,new[]{rows127[0],rows127[0]},out _)==all,
            "one row or text beyond the shoulder cannot reduce the protected area");
        var upper=new[]{Box(68,80.40,22,4)};
        bool Crowded(double x,double y,double h=4,double gap=.75)=>
            CalloutSearch.CrowdedRows(upper,new[]{Box(x,y,17,h)},gap);
        assert(Crowded(68,85.23) && Crowded(68,75.57),"adjacent through labels exceed paper clearance");
        assert(!Crowded(68,92.4) && !Crowded(110,80.4),"independent through labels");
        assert(Crowded(68,86.4,6) && Crowded(68,86.4,4,3),"larger font and configured clearance");
        // Paper coordinates of the two narrow M6/M8 boxes from a failed
        // paired drawing. Their paper height exceeded their shelf pitch.
        var first=new[]{Box(58.50,158.523,3.617,5.096)};
        bool TapSpacing(double dy)=>CalloutSearch.CrowdedRows(first,
            new[]{Box(58.50,158.523+dy,3.617,5.096)},.75);
        assert(TapSpacing(4.751) && TapSpacing(-4.751),"adjacent narrow tap rows overlap on paper");
        assert(CalloutSearch.RowOffsetMm(0)==0 && !TapSpacing(CalloutSearch.RowOffsetMm(1)) &&
            !TapSpacing(-CalloutSearch.RowOffsetMm(1)) && CalloutSearch.RowOffsetMm(8)==24,
            "separate top and bottom rows within the bounded seed area");
        // A pair of taps on a common Y. Do not change the other quadrants,
        // mixed rows, grouped patterns, or a scale with too little headroom.
        BoreGeometry Axis(double x,double y,double d)=>new BoreGeometry{X=x,Y=y,
            Size=new BoreGeometry.Spec(BoreGeometry.Kind.Through,BoreGeometry.Side.Both,d,0,0)};
        bool Lift(BoreGeometry a,BoreGeometry b,double scale=.5)=>CalloutSearch.LiftLeftRow(
            BoreGeometry.NoteGroups(new[]{a,b}),125,75,150,scale);
        var left=Axis(35,30,8.5);
        var right=Axis(90,30,6.8);
        assert(Lift(left,right) && Lift(right,left) && !Lift(left,right,.2),"scale-aware left margin");
        BoreGeometry M8(double x,bool blind,bool rear=false,bool bound=true){
            var p=new HoleProfile(25,new[]{new HoleProfile.Section(rear?5:0,blind && !rear?20:25,6.8,6.8)});
            var site=new HoleDesign.Site("T",x,30,p);
            var raw=new BoreGeometry.Spec(blind?BoreGeometry.Kind.Blind:BoreGeometry.Kind.Through,
                rear?BoreGeometry.Side.Rear:blind?BoreGeometry.Side.Front:BoreGeometry.Side.Both,6.8,0,blind?20:0);
            var design=new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,"D","6H",8,1.25,blind?16:25);
            return new BoreGeometry{X=x,Y=30,Size=bound?new BoreGeometry.Spec(raw,design):raw};
        }
        var thru=M8(35,false);
        var blindTap=M8(90,true);
        assert(Lift(thru,blindTap) && Lift(blindTap,thru) && Lift(M8(35,true),M8(90,false)),
            "TC-TAP-02 lift the complete row including the two-line blind tap");
        assert(!Lift(thru,blindTap,.2) && !Lift(thru,M8(90,true,rear:true)) &&
            !Lift(thru,M8(90,true,bound:false)),"blind tap lift respects space, face and binding");
        BoreGeometry Entry(bool chamfer,bool rear=false,string basis="D"){
            double x=chamfer?35:90,outer=chamfer?7:10,depth=chamfer?1:5,inner=chamfer?5:10;
            var profile=new HoleProfile(15,rear?
                new[]{new HoleProfile.Section(0,15-depth,5,5),new HoleProfile.Section(15-depth,15,inner,outer)}:
                new[]{new HoleProfile.Section(0,depth,outer,inner),new HoleProfile.Section(depth,15,5,5)});
            var site=new HoleDesign.Site(chamfer?"T01":"T02",x,30,profile);
            var raw=new BoreGeometry.Spec(chamfer?BoreGeometry.Kind.Countersink:BoreGeometry.Kind.Counterbore,
                rear?BoreGeometry.Side.Rear:BoreGeometry.Side.Front,5,outer,depth);
            var design=new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,basis,"6H",6,1,15-depth,
                entryKind:chamfer?HoleDesign.Entry.Chamfer:HoleDesign.Entry.Protective);
            return new BoreGeometry{X=x,Y=30,Size=new BoreGeometry.Spec(raw,design)};
        }
        var chamferTap=Entry(true);
        var protectiveTap=Entry(false);
        assert(Lift(chamferTap,protectiveTap) && Lift(protectiveTap,chamferTap) &&
            !Lift(chamferTap,protectiveTap,.2) && !Lift(chamferTap,protectiveTap,double.PositiveInfinity),
            "TC-TAP-04 lift both front entries only with sufficient headroom");
        foreach(bool chamfer in new[]{true,false}){
            var other=chamfer?protectiveTap:chamferTap;
            assert(!Lift(other,Entry(chamfer,rear:true)) && !Lift(other,Entry(chamfer,basis:"-")),
                "TC-TAP-04 exclude rear and unverified entries");
        }
        assert(!Lift(left,Axis(90,30,8.5)) && !Lift(left,Axis(90,50,6.8)) &&
            !Lift(left,Axis(135,30,6.8)) && !Lift(Axis(35,90,8.5),Axis(90,90,6.8)),"preserve other rows");
        assert(CalloutSearch.LeftLiftMm(0)==12 && CalloutSearch.LeftLiftMm(1)==24 &&
            CalloutSearch.LeftLiftMm(3)==48,"clear lower witnesses and preserve projected order");
        assert(CalloutSearch.ShelfMm(0,2,true,60)==24 && CalloutSearch.ShelfMm(1,2,true,60)==48 &&
            CalloutSearch.ShelfMm(0,2,false,60)==12 && CalloutSearch.ShelfMm(1,2,false,60)==24,
            "two-line linked callouts reserve extra elbow height only in compound rows");
        assert(CalloutSearch.ShelfMm(1,2,true,42)==36 && CalloutSearch.ShelfMm(1,2,true,30)==24 &&
            CalloutSearch.ShelfMm(0,3,true,60)==18 && CalloutSearch.ShelfMm(2,3,true,60)==54,
            "spread complete row in available headroom without crossing top clearance");
        var center=new Point(45,15);
        var tip=new Point(43.5,15.8);
        var chord=Footprint.Segment(tip,new Point(46.5,14.2));
        bool Falls(params Footprint[] lines)=>CalloutSearch.FallsBelowRow(lines,center,1.7);
        assert(!Falls(chord,Footprint.Segment(new Point(-41,37),tip)),"rising M8 includes its own diameter");
        assert(Falls(chord,Footprint.Segment(new Point(-41,-30),new Point(43.5,14.2))),
            "descending M8 still crosses the near witness");
        assert(Falls(Footprint.Segment(new Point(46.6,14.2),tip)) &&
            Falls(Footprint.Segment(tip,new Point(46.6,14.2))),"both ends must stay within actual pilot");
        assert(Falls(Footprint.Segment(new Point(17,14),new Point(17,16))),"no other rim exemption");
        var outerChord=Footprint.Segment(new Point(43,16.5),new Point(47,13.5));
        bool Below(BoreGeometry hole)=>CalloutSearch.FallsBelowRow(new[]{outerChord},center,hole.Size,.5);
        assert(!Below(protectiveTap) && Below(chamferTap) && Below(Entry(false,rear:true)) &&
            Below(Entry(false,basis:"-")),"TC-TAP-04 only the bound Ø10 entry covers this 5 mm paper chord");
        var rims=new PlateRims(new[]{chamferTap,protectiveTap},new[]{1d,0,0,0,1,0,0,0,1,0,0,0,.5});
        assert(rims.Hit(90,30,new[]{outerChord})==null &&
            rims.Hit(35,30,new[]{Footprint.Segment(new Point(40,17.4),new Point(50,17.4))})==protectiveTap,
            "TC-TAP-04 protect the adjacent entrance beyond its pilot and thread circles");
        var shifted=new PlateRims(new[]{chamferTap,protectiveTap},new[]{1d,0,0,0,1,0,0,0,1,.087,.106,0,.5});
        var axis=shifted.Center(chamferTap);
        var aim=shifted.UpperTip(chamferTap,axis+new Point(-40,12));
        assert(Math.Abs(axis.X-104.5)<1e-8 && Math.Abs(axis.Y-121)<1e-8 &&
            aim.HasValue && shifted.OnRim(chamferTap,aim.Value) && aim.Value.Y>axis.Y && aim.Value.X<axis.X &&
            !shifted.OnRim(chamferTap,axis+new Point(-1.25,0)),"TC-TAP-04 projected front-rim attachment, not the tap drill");
        assert(!shifted.UpperTip(chamferTap,axis).HasValue &&
            !shifted.UpperTip(chamferTap,axis+new Point(-40,-1)).HasValue &&
            !shifted.UpperTip(chamferTap,axis+new Point(.5,.5)).HasValue &&
            !shifted.UpperTip(Entry(false,rear:true),axis+new Point(-40,60)).HasValue,
            "TC-TAP-04 reject inside, lower or rear arrow target");
        var pick=shifted.UpperPick(chamferTap,axis+new Point(-40,12));
        var paper=new Point(pick[0]*1000,pick[1]*1000);
        assert(shifted.OnRim(chamferTap,paper) && paper.X<axis.X && paper.Y>axis.Y &&
            pick[2]==0 && PlateRims.PickMatches(pick,pick) && !PlateRims.PickMatches(pick,new[]{pick[0],pick[1],.014}),
            "TC-TAP-04 select upper outer edge in sheet metres");
        assert(shifted.UpperPick(chamferTap,axis+new Point(-40,-12))==null &&
            shifted.UpperPick(chamferTap,axis)==null &&
            !PlateRims.PickMatches(pick,null) && !PlateRims.PickMatches(pick,new[]{0d,.015}) &&
            !PlateRims.PickMatches(pick,new[]{double.NaN,.03,.015}),"invalid or mismatched pick never confirms attachment");
        var a3=new PlateRims(new[]{chamferTap},new[]{1d,0,0,0,1,0,0,0,1,.1035,.1545,0,.5});
        var chosen=a3.UpperPick(chamferTap,new Point(58.5,181.5));
        assert(Math.Abs(chosen[0]*1000-119.281391)<1e-6 && Math.Abs(chosen[1]*1000-169.829973)<1e-6,
            "R122 translated A3 drawing pick respects sheet origin and scale");
        // The R139 copy reports different display and native line ends.
        // Aiming from the quantized display end can miss the 0.1 mm check.
        foreach(var item in new[]{
            (hole:chamferTap,tipX:119.3663,tipY:170.1273,nativeY:188.4676,displayY:188.7908,targetY:193.5),
            (hole:protectiveTap,tipX:146.2941,tipY:170.6765,nativeY:212.4711,displayY:212.5591,targetY:217.5)}){
            var raw=new[]{.0866824,item.nativeY*.001,.00375,item.tipX*.001,item.tipY*.001,.00375};
            var target=new Point(58.5,item.targetY);
            assert(a3.Leader(item.hole,raw,out var actualTip,out var actualBend,out _),"R139 tagged rim");
            var error=actualBend-new Point(86.9339,item.displayY);
            var expected=a3.UpperTip(item.hole,target).Value;
            var targets=a3.BendTargets(item.hole,target).ToArray();
            assert(targets.Length==7 && targets.Distinct().Count()==7 && targets.First().Equals(target) &&
                targets.All(t=>{
                    var delta=t-target;
                    var drift=a3.UpperTip(item.hole,t).Value-expected;
                    return delta.Dot(delta)<=6.250001 && drift.Dot(drift)<1e-12;
                }),"TC-TAP-04 bounded alternate bends keep the same outer rim attachment");
            var miss=actualTip-expected;
            assert(error.Dot(error)>.01 && miss.Dot(miss)<1e-6,
                "R139 move the native bend to the selected ray, never the display line");
        }
        assert(!a3.BendTargets(chamferTap,a3.Center(chamferTap)).Any() &&
            !a3.BendTargets(protectiveTap,new Point(60,120)).Any(),
            "TC-TAP-04 no invented target for an invalid pick");
        var wrongRay=new Point(31.56278145,30.65994596)-a3.Center(chamferTap);
        var wrong=wrongRay*(1.75/Math.Sqrt(wrongRay.Dot(wrongRay)));
        assert(Math.Abs(wrong.X+.95)<.005 && Math.Abs(wrong.Y+1.47)<.005,
            "R122 model coordinates used as a sheet pick reproduce lower attachment");
        var leader=new[]{.05777,.12643,0,.10355,.11953,.015};
        assert(shifted.Leader(chamferTap,leader,out var head,out var bend,out var plane) &&
            head.Y<axis.Y && bend.Y>axis.Y && plane==.015 && shifted.UpperTip(chamferTap,bend).HasValue,
            "TC-TAP-04 R118 observed text end first, actual arrow below center");
        assert(shifted.Leader(chamferTap,new[]{.10355,.11953,.015,.06,.13,.002,.04,.13,0},
            out head,out bend,out plane) && head.Y<axis.Y && Math.Abs(bend.X-60)<1e-7 && plane==.015,
            "arrow first with elbow and distinct attachment plane");
        assert(!shifted.Leader(chamferTap,new[]{.10355,.11953,0,.10545,.12247,0},out _,out _,out _) &&
            !shifted.Leader(chamferTap,new[]{.05,.11,0,.10355,.11953,0,.05,.12,0},out _,out _,out _) &&
            !shifted.Leader(chamferTap,new[]{.10355,.11953,0,.05,.11,0,0},out _,out _,out _) &&
            !shifted.Leader(chamferTap,new[]{.10355,.11953,0,.05,.11,double.NaN},out _,out _,out _),
            "reject ambiguous endpoints, interior bend only, malformed and nonfinite coordinates");
        var empty=Array.Empty<Footprint>();
        var notes=new[]{Box(105,150,30,4),Box(107,144,38,4)};
        var rail=Footprint.Segment(new Point(102,0),new Point(102,297));
        var fixedMarks=new[]{rail,Box(79,137,20,4,Math.PI/4)};
        var views=new[]{Box(105,150,210,8),Box(145,167,18,27)};
        var zones=new SheetZones(210,297,10,new[]{
            new ReservedArea{name="标题栏",x=10,y=10,width=190,height=56},
            new ReservedArea{name="右上",x=115,y=247,width=85,height=40},
            new ReservedArea{name="图号",x=10,y=273,width=85,height=14},
            new ReservedArea{name="技术要求",x=10,y=66,width=155,height=36}},true);
        var twoRows=new[]{Box(287,182,41,4),Box(287,177,25,4)};
        var narrow=new[]{Box(285,175,80,0),Box(285,189,30,4)};
        var near=CalloutSearch.TightRows(twoRows,narrow,.75).ToArray();
        assert(near.Length>0 && near.Length<=6 && near.All(d=>d.X==0 && d.Y>.75 && d.Y<2.25),
            "a narrow free interval between ordinate and lower step text");
        assert(near.SequenceEqual(CalloutSearch.TightRows(twoRows,narrow.Reverse().ToArray(),.75)),
            "tight row search independent of enumeration order");
        assert(!CalloutSearch.TightRows(twoRows,new[]{Box(287,180,50,30)},.75).Any(),
            "no relaxation of clearance when no tight row fits");
        var shifts=CalloutSearch.Alternatives(notes,views,fixedMarks,zones,210,297,.75).ToArray();
        assert(shifts.Length>0 && shifts.Length<=12,"bounded diagonal callout search");
        assert(shifts.SequenceEqual(CalloutSearch.Alternatives(notes,views,fixedMarks,zones,210,297,.75)),
            "repeatable shortlist");
        for(int i=0;i<shifts.Length;i++){
            var p=shifts[i];
            assert(p.X!=0 && p.Y!=0 && p.Dot(p)<=8100,"both axes must move");
            assert(i==0 || shifts[i-1].Dot(shifts[i-1])<=p.Dot(p),"shorter moves first");
            var moved=notes.Select(t=>t.Translate(p)).ToArray();
            assert(zones.Conflict(moved,.75)==null && moved.All(t=>views.Concat(fixedMarks).All(b=>!b.Conflicts(t,.75))),
                "both lines avoid profile, section, rail and rotated note");
        }
        var rotated=Box(161,264,26,4,Math.PI/2);
        var options=CalloutSearch.Alternatives(new[]{rotated},empty,empty,zones,210,297,.75).ToArray();
        assert(options.Length>0 && options.All(d=>zones.Conflict(new[]{rotated.Translate(d)},.75)==null),
            "vertical note clears roughness table");
        assert(Math.Abs(rotated.High(true)-rotated.Low(true)-4)<1e-8 &&
            Math.Abs(rotated.High(false)-rotated.Low(false)-26)<1e-8,"rotated paper extent");
        var distant=CalloutSearch.Alternatives(new[]{Box(105,150,10,4)},new[]{Box(105,150,114,114)},empty,null,210,297,.5).ToArray();
        assert(distant.Length>0 && distant.All(p=>p.Dot(p)>900),"move past old thirty millimetre limit");
        assert(!CalloutSearch.Alternatives(notes,new[]{Box(105,148,210,297)},empty,null,210,297,.5).Any(),"entire page blocked");
        assert(!CalloutSearch.Alternatives(notes,empty,empty,zones,420,297,.75).Any(),"wrong template");
        assert(!CalloutSearch.Alternatives(empty,empty,empty,null,210,297,.5).Any(),"no measurable text");
    }
}
