using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Wall=SWOffline.Layout.ArcSlotProfile.Wall;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Circle=SWOffline.Layout.ArcSlotRoute.Circle;

internal static class ArcSlotCases {
    const double Rad=Math.PI/180;
    static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
    static bool NearPoint(Point a,Point b)=>Near(a.X,b.X) && Near(a.Y,b.Y);
    static Edge Reverse(Edge e)=>new Edge(e.B,e.A,e.Center,0,e.Mid);
    static Point Direction(double degrees)=>new Point(Math.Cos(degrees*Rad),Math.Sin(degrees*Rad));
    static Edge Trim(Point center,double radius,double from,double to)=>new Edge(
        center+Direction(from)*radius,center+Direction(to)*radius,center,0,center+Direction((from+to)/2)*radius);
    static Wall Face(Point c,double r,double start,double stop,double depth){
        // The two rims need not have identical seam partitions.
        var mid=start+(stop-start)*.37;
        var bottom=new[]{Reverse(Trim(c,r,mid,stop)),Trim(c,r,start,mid)};
        var top=new[]{Reverse(Trim(c,r,start,stop))};
        return new Wall(bottom,top,r*Rad*(stop-start)*depth);
    }
    internal static Wall[] Sample(Point c,double r,double w,double from,double sweep,double depth){
        var to=from+sweep;
        return new[]{
            Face(c,r-w/2,from,to,depth),
            Face(c+Direction(from)*r,w/2,from-180,from,depth),
            Face(c,r+w/2,from,to,depth),
            Face(c+Direction(to)*r,w/2,to,to+180,depth)
        };
    }
    internal static void Run(Action<bool,string> assert){
        var origin=new Point(75,60);
        Footprint Label(double distance)=>new Footprint(origin+Direction(25)*distance,12,5,25*Rad);
        assert(Label(21).ClearAnnulus(origin,36,44,1),"rotated label inside inner rail");
        assert(!Label(29).ClearAnnulus(origin,36,44,1),"inner corner violates clearance");
        assert(!Label(40).ClearAnnulus(origin,36,44,1),"width across both rails");
        assert(!Label(50).ClearAnnulus(origin,36,44,1),"outer rail clearance");
        assert(Label(52).ClearAnnulus(origin,36,44,1),"outside outer rail");
        assert(!Label(21).ClearAnnulus(origin,36,44,double.NaN),"invalid label gap");
        assert(!Label(21).ClearAnnulus(origin,44,36,1),"invalid rail order");
        assert(!new Footprint(origin,6,8,0).ClearAnnulus(origin,6,8,1),"margin contact");
        var target=new[]{.075,.060,0};
        var unrelated=new[]{.060,.075,0};
        foreach(int count in new[]{0,1}){
            int calls=0;
            var single=SlotCenterLocation.Find(false,count,i=>{calls++;return i==0?target:null;},new double[2],1,origin,1e-5);
            assert(single==SlotCenterLocation.Match.Single && calls==1,"single center mark uses native index zero");
        }
        assert(SlotCenterLocation.Find(true,2,i=>i==1?target:unrelated,new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Grouped,
            "a non-first coincident group member blocks new center marks");
        assert(SlotCenterLocation.Find(false,2,i=>target,new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Grouped,
            "multiple marks never treated as an independent single mark");
        assert(SlotCenterLocation.Find(true,2,i=>unrelated,new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Other,
            "an unrelated complete center mark group is preserved");
        foreach(var invalid in new[]{null,new[]{.075,.060},new[]{double.NaN,.060,0},new[]{.075,.060,double.PositiveInfinity}})
            assert(SlotCenterLocation.Find(false,1,i=>invalid,new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Unreadable,
                "unknown mark location cannot authorize inserting a duplicate");
        assert(SlotCenterLocation.Find(true,0,i=>target,new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Unreadable,
            "empty group rejected");
        assert(SlotCenterLocation.Find(false,1,i=>new[]{.07500002,.06,0},new double[2],1,origin,1e-5)==SlotCenterLocation.Match.Other,
            "arc center retains original sheet tolerance");
        // Measured from a 29.5.1 single centre mark, moved and scaled.
        var local=new[]{-.005,0,.0075};
        foreach(var (vx,vy,scale,cx,cy) in new[]{(.135,.174,1d,130d,174d),
            (.135,.174,.5,132.5,174d),(.177,.202,.5,174.5,202d)}){
            var targetMm=new Point(cx,cy);
            var view=new[]{vx,vy};
            assert(SlotCenterLocation.Find(true,1,i=>local,view,scale,targetMm,1e-5)==SlotCenterLocation.Match.Single,
                "native singleton position follows view translation and scale");
            assert(SlotCenterLocation.Find(true,2,i=>local,view,scale,targetMm,1e-5)==SlotCenterLocation.Match.Grouped,
                "multiple members still blocked");
            assert(SlotCenterLocation.Find(true,1,i=>local,view,0,targetMm,1e-5)==SlotCenterLocation.Match.Unreadable,
                "invalid scale blocks insertion");
            double[] Ray(double x,double y)=>new[]{-1d,0,0,0,cx/1000,cy/1000,0,(cx+x*scale)/1000,(cy+y*scale)/1000,0};
            var cross=new[]{Ray(0,2.5),Ray(-2.5,0),Ray(0,-2.5),Ray(2.5,0)};
            assert(SlotCenterLocation.Cross(cross,targetMm,1e-5),"observed cross at projected pivot");
            assert(!SlotCenterLocation.Cross(cross,new Point(cx+.00002,cy),1e-5),"offset cross blocked");
            assert(!SlotCenterLocation.Cross(cross.Skip(1).Append(cross[1]).ToArray(),targetMm,1e-5),"duplicated ray blocked");
            assert(!SlotCenterLocation.Cross(cross.Skip(1).Append(Ray(1,2.5)).ToArray(),targetMm,1e-5),"skew ray blocked");
        }
        // Measured after STEP re-import and subtraction from the original stock.
        var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"arc-slot-fragments.csv"))
            .Skip(1).Select(line=>line.Split(',').Select(s=>double.Parse(s,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        assert(rows.Length>0 && rows.All(r=>r.Length==13 && (r[1]==0 || r[1]==15)),"arc-slot STEP measurement schema");
        Point At(double[] row,int column)=>new Point(row[column],row[column+1]);
        var measured=rows.GroupBy(r=>r[0]).Select(g=>{
            Edge[] Rim(double z)=>g.Where(r=>r[1]==z).Select(r=>new Edge(At(r,2),At(r,4),At(r,8),0,At(r,6))).ToArray();
            return new Wall(Rim(0),Rim(15),g.Select(r=>r[10]).Distinct().Single());
        }).ToArray();
        double planar=rows.Select(r=>r[11]).Distinct().Single();
        var actual=new ArcSlotProfile(15,0,15,planar,planar,rows.Select(r=>r[12]).Distinct().Single(),measured);
        double Length(Point a)=>Math.Sqrt(a.Dot(a));
        foreach(var edge in measured.SelectMany(w=>w.Lower.Concat(w.Upper)).Concat(new[]{
            Trim(origin,40,330,440),Trim(origin,40,330,620),Trim(origin,4,170,350)})){
            foreach(var e in new[]{edge,Reverse(edge)}){
                var hit=SlotFragments.BoundedArc(e.A,e.B,e.Center,Length(e.A-e.Center),q=>Length(q-e.Mid));
                assert(NearPoint(hit.Mid,e.Mid) && NearPoint(hit.A,e.A) && NearPoint(hit.B,e.B),
                    "bounded slot arc retains the unique measured half and endpoint order");
            }
        }
        foreach(double sweep in new[]{.1,.001}){
            var tiny=Trim(origin,40,-sweep/2,sweep/2);
            var noisy=new Edge(tiny.A+Direction(-sweep/2)*1e-7,tiny.B,origin,0,tiny.Mid);
            foreach(var e in new[]{noisy,Reverse(noisy)}){
                var hit=SlotFragments.BoundedArc(e.A,e.B,origin,40,q=>Length(q-e.Mid));
                var arc=SlotFragments.JoinTrimmed(new[]{hit});
                assert(Length(hit.A-e.A)==0 && Length(hit.B-e.B)==0 && Near(arc.Sweep,sweep*Rad) &&
                    NearPoint(arc.Mid,e.Mid),"short seam trim tolerates bounded radial noise without moving vertices");
            }
        }
        void BadTrim(Point a,Point b,double r,Func<Point,double> distance){
            try{SlotFragments.BoundedArc(a,b,origin,r,distance);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("G53 "),"bounded slot arc rejection");return;}
            assert(false,"ambiguous bounded arc accepted");
        }
        var halfArc=Trim(origin,4,30,210);
        BadTrim(halfArc.A,halfArc.B,4,q=>0);
        BadTrim(halfArc.A,halfArc.B,4,q=>1);
        BadTrim(halfArc.A,halfArc.B,4,q=>NearPoint(q,halfArc.Mid)?0:double.NaN);
        BadTrim(halfArc.A,halfArc.A,4,q=>Length(q-halfArc.Mid));
        BadTrim(halfArc.A,halfArc.B,3.9,q=>0);
        assert(actual.Type==Kind.Through && Near(15,actual.Depth) && NearPoint(origin,actual.Center) &&
            Near(40,actual.Radius) && Near(8,actual.Width) && Near(330,actual.StartDegrees) && Near(110,actual.Degrees),
            "TC-SLOT-02 measured STEP through arc slot radius, width and 0 degree crossing");
        void Projection(ArcSlotProfile s,Edge[] edges){
            var p=new ArcSlotProjection(s,edges);
            Point Endpoint((int Index,bool Start) end)=>end.Start?edges[end.Index].A:edges[end.Index].B;
            var along=Direction(s.StartDegrees);
            var exit=Direction(s.StartDegrees+s.Degrees);
            assert(NearPoint(Endpoint(p.Inner.A),s.Start-along*(s.Width/2)) &&
                NearPoint(Endpoint(p.Outer.A),s.Start+along*(s.Width/2)) &&
                NearPoint(Endpoint(p.Inner.B),s.End-exit*(s.Width/2)) &&
                NearPoint(Endpoint(p.Outer.B),s.End+exit*(s.Width/2)),
                "arc-slot rail ends must be actual contact vertices, never STEP seams");
            assert(NearPoint(Endpoint(p.Start.A),Endpoint(p.Inner.A)) && NearPoint(Endpoint(p.Start.B),Endpoint(p.Outer.A)) &&
                NearPoint(Endpoint(p.End.A),Endpoint(p.Inner.B)) && NearPoint(Endpoint(p.End.B),Endpoint(p.Outer.B)) &&
                NearPoint(p.Bisector,Direction(s.StartDegrees+s.Degrees/2)),"arc-slot oriented caps and sector");
        }
        var drawn=measured.SelectMany(w=>w.Upper).Reverse().ToArray();
        Projection(actual,drawn);
        Projection(actual,measured.SelectMany(w=>w.Lower).Select(Reverse).ToArray());
        assert(new ArcSlotProjection(actual,drawn).PhaseAxis==1 && Near(actual.Start.Y,40),"arc-slot phase ordinate");
        void RejectDrawing(Edge[] edges){
            try{new ArcSlotProjection(actual,edges);}
            catch(InvalidDataException){assert(true,"arc-slot projected mismatch rejected");return;}
            assert(false,"arc-slot invalid projection accepted");
        }
        RejectDrawing(drawn.Skip(1).ToArray());
        RejectDrawing(drawn.Concat(drawn.Take(1)).ToArray());
        RejectDrawing(drawn.Select((e,i)=>i==0?new Edge(e.A,e.B,e.Center,0,e.Center*2-e.Mid):e).ToArray());
        RejectDrawing(drawn.Concat(new[]{Trim(origin,36,120,155)}).ToArray());
        RejectDrawing(drawn.Concat(new[]{Trim(new Point(30,15),4,55,75)}).ToArray());
        assert(ArcSlotProjection.RadiusText(new[]{"R","40"},.04) && ArcSlotProjection.RadiusText(new[]{"R40.00"},.04) &&
            !ArcSlotProjection.RadiusText(new[]{"R4","0"},.04) && !ArcSlotProjection.RadiusText(new[]{"R44"},.04) &&
            !ArcSlotProjection.RadiusText(new[]{"40"},.04) && !ArcSlotProjection.RadiusText(new[]{"R40°"},.04),
            "arc-slot radius requires a single model-linked value and a radius prefix");
        {
            var a=new[]{.11310511777,.038,.015};
            var b=new[]{.082640519817,.10333154113,.015};
            var rail=new[]{.075,.06,.015,0,0,-1,.036};
            var x=new[]{a[0],a[1],0};var y=new[]{b[0],b[1],0};var pivot=new[]{.075,.06,0};
            bool Match(params double[][] pts)=>ArcSlotProjection.AnglePoints(pts,a,b,rail);
            assert(Match(x,y,pivot),"native three point angle in model XY");
            assert(!Match(x,y) && !Match(y,x,pivot) && !Match(x,y,pivot,x) && !Match(x,null,pivot),
                "reject incomplete, swapped or extra angular witnesses");
            assert(!Match(x,new[]{b[0]+1e-6,b[1],0},pivot) && !Match(x,y,new[]{.0751,.06,0}) &&
                !Match(x,y,new[]{.075,.06,.015}) && !Match(x,y,new[]{.075,double.NaN,0}),
                "reject substituted end, wrong pivot, wrong plane and unreadable angular points");
        }
        {
            var shift=new[]{-.12,.041,0};
            double[] W(double r,double degrees){
                var point=origin+Direction(degrees)*r;
                return new[]{shift[0]+point.X*.001,shift[1]+point.Y*.001,0};
            }
            bool Span(double[] a,double[] b)=>ArcSlotProjection.WidthPoints(actual,shift,new[]{a,b,new double[3]});
            foreach(double deg in new[]{330,350,0,25,80})assert(Span(W(36,deg),W(44,deg)),"trimmed radial width");
            assert(!Span(W(36,25),W(44,26)) && !Span(W(36,25),W(45,25)) && !Span(W(44,25),W(36,25)) &&
                !Span(W(36,81),W(44,81)) && !Span(W(36,329),W(44,329)) && !Span(W(36,190),W(44,190)) &&
                !Span(null,W(44,25)) && !Span(new[]{double.NaN,0,0},W(44,0)),"reject unrelated, reversed or extended rails");
        }
        assert(!NominalText.Through(new[]{"<MOD-DIAM>","8 贯穿 "},.008,false) &&
            NominalText.Through(new[]{"8 贯穿 "},.008,false),"slot width must remain a span after rebuild");
        Circle RimCircle(double[] row){
            var delta=At(row,2)-At(row,8);
            return new Circle(At(row,8),Math.Sqrt(delta.Dot(delta)));
        }
        var mouth=rows.Where(r=>r[1]==15).Select(RimCircle).ToArray();
        var routing=new ArcSlotRoute();
        routing.Observe(false,mouth);
        routing.Observe(true,rows.Where(r=>r[1]==0).Select(RimCircle).Reverse().ToArray());
        string review=ArcSlotRoute.Review(routing.Match(new[]{actual}));
        assert(routing.HasMouth && review.StartsWith("S22 ") &&
            new[]{"1 个圆弧槽","X75 Y60","R40","330°","110°","槽宽 8","贯穿","已停止出图"}.All(review.Contains),
            "through arc slot appears once, preserving measured parameters at review");
        var ordinary=new ArcSlotRoute();
        var hole=new Circle(origin,4);
        ordinary.Observe(false,new[]{hole,hole,hole,hole});
        ordinary.Observe(false,new[]{hole,new Circle(origin,8),new Circle(origin,10),new Circle(origin,13)});
        ordinary.Observe(false,new[]{hole,new Circle(new Point(0,1),4)});
        ordinary.Observe(false,new[]{hole,new Circle(new Point(0,1),4),new Circle(new Point(1,0),4),new Circle(new Point(0,0),4)});
        assert(!ordinary.HasMouth,"split hole, coaxial bore, straight slot and window are not arc slots");
        assert(ArcSlotRoute.Candidate(mouth.Concat(mouth).ToArray()),"seam-split cylinders retain identity");
        void Mismatch(ArcSlotRoute route,params ArcSlotProfile[] profiles){
            try{route.Match(profiles);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("S23 "),"arc-slot ambiguity code");return;}
            assert(false,"unmatched, duplicate or wrong-side arc slot accepted");
        }
        Mismatch(routing);
        Mismatch(routing,actual,actual);
        var oneFace=new ArcSlotRoute();
        oneFace.Observe(false,mouth);
        Mismatch(oneFace,actual);
        var wrongCenter=new ArcSlotRoute();
        wrongCenter.Observe(false,mouth.Select(c=>new Circle(c.Center+new Point(1,0),c.Radius)).ToArray());
        wrongCenter.Observe(true,mouth);
        Mismatch(wrongCenter,actual);
        double Area(double r,double w,double sweep)=>r*w*sweep*Rad+Math.PI*w*w*.25;
        foreach(double sweep in new[]{5d,45,90,110,180,239,345})
        foreach(double a in new[]{0d,177,330})
        foreach(var levels in new[]{(0d,15d,Kind.Through),(9d,15d,Kind.FrontBlind),(0d,8d,Kind.RearBlind)}){
            var depth=levels.Item2-levels.Item1;
            var walls=Sample(origin,40,8,a,sweep,depth);
            var area=Area(40,8,sweep);
            var slot=new ArcSlotProfile(15,levels.Item1,levels.Item2,area,area,area*depth,walls.Reverse().ToArray());
            Projection(slot,walls.SelectMany(w=>w.Lower).Reverse().ToArray());
            if(a==330 && sweep==110 && slot.Type!=Kind.Through){
                if(slot.Type==Kind.FrontBlind){
                    var note=ArcSlotRoute.Review(oneFace.Match(new[]{slot}));
                    assert(note.Contains("正面深 6") && note.Contains("余厚 9"),"blind front measured depth");
                }else{
                    Mismatch(oneFace,slot);
                    var rear=new ArcSlotRoute();
                    rear.Observe(true,mouth);
                    var note=ArcSlotRoute.Review(rear.Match(new[]{slot}));
                    assert(note.Contains("背面深 8") && note.Contains("余厚 7"),"blind rear measured depth");
                }
            }
            assert(slot.Type==levels.Item3 && Near(slot.Depth,depth) && Near(slot.Web,15-depth),
                "arc slot stock face, depth and remaining web");
            assert(Near(slot.Degrees,sweep) && Near(slot.StartDegrees,a) && Near(slot.Radius,40) && Near(slot.Width,8) &&
                NearPoint(slot.Center,origin) && NearPoint(slot.Start,origin+Direction(a)*40) &&
                NearPoint(slot.End,origin+Direction(a+sweep)*40),"arc slot actual orientation and trimmed sweep");
            assert(slot.InnerWalls.Single()==3 && slot.StartWalls.Single()==2 &&
                slot.OuterWalls.Single()==1 && slot.EndWalls.Single()==0,"arc slot source wall provenance");
        }
        // Split one face as well as its rims and interleave the source faces.
        var sample=Sample(origin,40,8,330,110,15);
        double cap=Area(40,8,110);
        var split=new[]{sample[3],Face(origin,36,330,375,15),sample[1],sample[2],Face(origin,36,375,440,15)};
        var joined=new ArcSlotProfile(15,0,15,cap,cap,cap*15,split);
        assert(joined.InnerWalls.SequenceEqual(new[]{1,4}) && Near(joined.Degrees,110),"cylindrical seam split across faces");
        LayeredPlate Stock(ArcSlotProfile arc,double w=160,double h=120,double extra=0)=>
            LayeredPlate.FromArc(w,h,15,w*h*15-arc.Area*15-extra,arc);
        var arcPlate=Stock(actual);
        assert(arcPlate.Matches(Stock(joined)) && !arcPlate.NeedsBack && arcPlate.ArcSlots.Length==1 &&
            arcPlate.Sites.Length==0 && arcPlate.Bores.Length==0 && LayeredSections.Read(arcPlate).Length==0,
            "one measured through arc slot survives a seam change without invented openings or sections");
        ArcSlotProfile Profile(Point c,double radius,double width,double from,double sweep,double depth=15){
            double area=Area(radius,width,sweep);
            return new ArcSlotProfile(15,0,depth,area,area,depth*area,Sample(c,radius,width,from,sweep,depth));
        }
        assert(actual.CanMarkSector && !Profile(origin,40,8,0,180).CanMarkSector &&
            !Profile(origin,40,8,80,250).CanMarkSector && !Profile(origin,40,8,330,110,12).CanMarkSector,
            "do not create a working drawing for blind, semicircular or reflex slots");
        foreach(var other in new[]{Profile(origin+new Point(.2,0),40,8,330,110),Profile(origin,40.1,8,330,110),
            Profile(origin,40,7.9,330,110),Profile(origin,40,8,331,110),Profile(origin,40,8,330,111)})
            assert(!arcPlate.Matches(Stock(other)),"arc slot edit must invalidate the confirmed geometry");
        foreach(var rejected in new Func<LayeredPlate>[]{()=>Stock(actual,extra:.02),()=>Stock(actual,w:119),
            ()=>Stock(Profile(origin,40,8,330,110,12)),()=>Stock(Profile(origin,40,8,5,200),h:100),
            ()=>LayeredPlate.FromArc(160,120,15,100,null),()=>Stock(actual,h:double.NaN)}){
            bool stopped=false;
            try{rejected();}catch(InvalidDataException){stopped=true;}
            assert(stopped,"arc plate rejects unaccounted cuts, insufficient stock and missing through evidence");
        }
        assert(Stock(Profile(new Point(20,60),40,8,330,110)).ArcSlots.Length==1,
            "untrimmed parent circle may extend past stock while the whole slot remains internal");

        void Reject(string name,Wall[] walls,double low=0,double high=15,double? area=null,double? volume=null){
            try{new ArcSlotProfile(15,low,high,area??cap,area??cap,volume??(area??cap)*(high-low),walls);}
            catch(InvalidDataException){assert(true,name);return;}
            assert(false,"invalid arc slot accepted: "+name);
        }
        Wall[] Replace(int i,Wall wall)=>sample.Select((value,k)=>i==k?wall:value).ToArray();
        Reject("missing cap",sample.Take(3).ToArray());
        Reject("duplicate rim",sample.Concat(new[]{sample[2]}).ToArray());
        Reject("missing face",Replace(2,null));
        Reject("shifted rail",Replace(0,Face(origin+new Point(.01,0),36,330,440,15)));
        Reject("complementary rail",Replace(0,Face(origin,36,440,690,15)));
        Reject("cap points inwards",Replace(1,Face(origin+Direction(330)*40,4,330,510,15)));
        Reject("end not tangent",Replace(3,Face(origin+Direction(440)*40,4,441,621,15)));
        Reject("unequal end radius",Replace(1,Face(origin+Direction(330)*40,3.9,150,330,15)));
        Reject("different upper rim",Replace(0,new Wall(sample[0].Lower,sample[2].Upper,sample[0].Area)));
        Reject("incorrect wall area",Replace(0,new Wall(sample[0].Lower,sample[0].Upper,sample[0].Area+.1)));
        Reject("wall area missing",Replace(0,new Wall(sample[0].Lower,sample[0].Upper,double.NaN)));
        Reject("slot exceeds plate thickness",sample,0,15.1);
        Reject("slot closed on both sides",Sample(origin,40,8,330,110,12),2,14);
        Reject("volume mismatch",sample,volume:cap*15+1);
        Reject("end area mismatch",sample,area:cap+1);
        Reject("overlapping tips across seam",Sample(origin,40,8,0,350,15),area:Area(40,8,350));
        Reject("more than one revolution",Sample(origin,40,8,0,380,15),area:Area(40,8,380));
        Reject("incomplete wall chain",split.Take(4).ToArray());
        Reject("disconnected rail",split.Take(4).Concat(new[]{Face(origin,36,376,440,15)}).ToArray());
        Reject("closed ring",Sample(origin,40,8,0,360,15),area:Area(40,8,360));
        // Four semicircles can describe an arc slot, so cap detection cannot
        // rely on 180 degrees or on the radius alone.
        var same=Area(8,8,180);
        var half=new ArcSlotProfile(15,0,15,same,same,15*same,Sample(origin,8,8,0,180,15));
        assert(Near(half.Radius,8) && Near(half.Width,8) && Near(half.Degrees,180),"equal cap and inner radii");
    }
}
