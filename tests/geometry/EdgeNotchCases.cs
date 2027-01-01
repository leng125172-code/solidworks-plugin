using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class EdgeNotchCases {
    internal static void Run(Action<bool,string> assert){
        // TC-SLOT-03. Explicit stock points rather than calling the production
        // projection helpers. Asymmetric stock catches width/height swaps.
        const double w=150,h=160,t=16,stock=w*h*t;
        var samples=new[]{
            ("右侧",new Point(122,130),new Point(150,130),new Point(117,130),new Point(150,160)),
            ("左侧",new Point(28,125),new Point(0,125),new Point(33,125),new Point(0,160)),
            ("上侧",new Point(48,132),new Point(48,160),new Point(48,127),new Point(150,160)),
            ("下侧",new Point(67,28),new Point(67,0),new Point(67,33),new Point(150,0))
        };
        Edge Reverse(Edge e)=>new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid);
        Edge[] Shape(Point c,Point mouth,Point tip){
            var n=mouth.X==c.X?new Point(5,0):new Point(0,5);
            return new[]{new Edge(c-n,c+n,c,Math.PI,tip),new Edge(mouth+n,c+n),
                new Edge(mouth-n,mouth+n),new Edge(c-n,mouth-n)};
        }
        Cut Cutout(Edge[] edges,double low=0,double high=t)=>new Cut((28*10+12.5*Math.PI)*(high-low),
            new[]{new Layer(low,high,edges,w,h)});
        LayeredPlate Plate(params Cut[] cuts)=>new LayeredPlate(w,h,t,stock-cuts.Sum(c=>c.Volume),cuts);
        // R176: the right width crossed the top of its own view. The left
        // width also placed part of the reserved box on the top edge.
        var stockNotches=Plate(samples.Select(p=>Cutout(Shape(p.Item2,p.Item3,p.Item4))).ToArray());
        foreach(double scale in new[]{.5,1d,2d}){
            var zero=new Point(46.8,95.23);
            var boundary=EdgeNotch.ProjectContour(stockNotches,zero,scale,scale);
            bool Fits(double x,double y,bool vertical=true)=>EdgeNotch.WidthClear(
                new[]{new Footprint(zero+new Point(x,y)*scale,22.756,4,vertical?Math.PI/2:0)},boundary,.75);
            assert(!Fits(110,160) && !Fits(40,160) && !Fits(110,0) &&
                !Fits(150,90,false) && !Fits(0,90,false),"width avoids all stock edges");
            assert(!Fits(43,149) && !Fits(67,33,false) && !Fits(117,130),
                "width avoids projected rails and rounded ends");
            assert(Fits(110,90) && Fits(40,80),"clear interior placement retained");
            if(scale==1){
                assert(!Fits(110,154.528) && !Fits(40,149.528),"R176 upper-edge collision");
                assert(Fits(110,105.472) && Fits(40,100.472),"R176 opposite end clears contour");
            }
        }
        void Reject(string name,Action run){
            try{run();}
            catch(InvalidDataException ex){
                assert(ex.Message.StartsWith("G51 ") || ex.Message.StartsWith("S01 "),name);return;
            }
            assert(false,"accepted "+name);
        }
        // R168: vertical width at the 125 ordinate, and the two adjacent
        // notch lengths. Keep both text ends and the opposite lane reachable.
        foreach(double scale in new[]{.5,1d,2d}){
            var at=new Point(156.8,225.23);
            var width=EdgeNotch.LabelCandidates('Y',at,10*scale,new Point(-1,0),false,7);
            assert(width.Length==4 && width.All(v=>Math.Abs(v.Y-at.Y)>5*scale) &&
                width.Any(v=>v.Y>at.Y) && width.Any(v=>v.Y<at.Y) &&
                width.All(v=>v.X<=at.X),"width can move clear of a parallel ordinate");
            foreach(int sign in new[]{-1,1}){
                double lane=5*scale+7;
                var anchor=new Point(82.8,235.783571);
                var depth=EdgeNotch.LabelCandidates('Y',anchor,33*scale,new Point(sign,0),true,lane);
                assert(Math.Abs(depth[0].X-anchor.X+2*sign*lane)<1e-6 && depth[0].Y==anchor.Y,
                    "open depth projects to opposite rail with paper clearance");
                var horizontal=EdgeNotch.LabelCandidates('X',anchor,33*scale,new Point(0,sign),true,lane);
                assert(Math.Abs(horizontal[0].Y-anchor.Y+2*sign*lane)<1e-6 && horizontal[0].X==anchor.X,
                    "horizontal notch depth opposite lane");
            }
        }
        // Original R169 bottom and top width labels, translated to their
        // respective baselines. Exercise rotated cases on the same sheet.
        foreach(var vertical in new[]{true,false}){
            Point Rotate(double x,double y)=>vertical?new Point(-y,x):new Point(x,y);
            var label=new Footprint(Rotate(6.13,1.75),12.26,3.5,vertical?Math.PI/2:0);
            Footprint Line(double x,double y,double X,double Y)=>Footprint.Segment(Rotate(x,y),Rotate(X,Y));
            bool Clear(params Footprint[] segments)=>EdgeNotch.WidthClear(new[]{label},segments,.75);
            assert(!Clear(),"missing native width segments");
            assert(!Clear(Line(1.12,-13,1.12,.97)) && !Clear(Line(11.11,-13,11.11,.97)),
                "R169 extension inside text");
            assert(!Clear(Line(-4,-1,13,-1)),"R169 printed descender meets underline");
            var broken=new[]{Line(-6,1,-2,1),Line(14,1,22,1)};
            assert(Clear(broken) && !EdgeNotch.WidthClear(new[]{label},broken,2),
                "broken line keeps user clearance");
            var trial=new EdgeNotch.Placement();
            var touching=Line(12.26,1,18,1);
            var padded=new Footprint(Rotate(6.13,1.75),18.26,3.5,vertical?Math.PI/2:0);
            var pad=EdgeNotch.Pad;
            double Inset(string text)=>EdgeNotch.Padding(text,18.26,3.5,12.26,18.26);
            var inset=Inset(pad+"10 贯穿"+pad);
            assert(inset==1.75 && Inset("10 贯穿")==0 && Inset(pad+"10 贯穿")==0 &&
                EdgeNotch.Padding(pad+"10 贯穿"+pad,18.26,3.5,18.26,18.26)==0,"only measured symmetric blanks");
            bool Pass(Footprint l,double gap=.75)=>EdgeNotch.PaddedClear(padded,new[]{l},inset,gap);
            assert(Pass(Line(-6,1,-3,1)) && Pass(Line(15.26,1,20,1)) &&
                !Pass(Line(-6,1,-3,1),1.8),"R175 end contact protected by measured blanks");
            assert(!Pass(Line(-6,1,-2.9,1)) && !Pass(Line(-3,0,6,11)) &&
                !Pass(Line(-3,-4,-3,1)) && !Pass(touching) && !Pass(Line(-1,-1,12,-1)),
                "R175 slanted leader, inset crossing, underline and R169 witnesses remain blocked");
            trial.Observe(new Point(30,40),new Point(31,40),new[]{label},broken.Append(touching).ToArray());
            var first=trial.ToString();
            trial.Observe(new Point(1,2),new Point(1,2),new[]{label},broken);
            assert(first==trial.ToString() && first.Contains("目标 (30.000,40.000)，实读 (31.000,40.000)") &&
                first.EndsWith(vertical?"最近线段 (-1.000,12.260) 至 (-1.000,18.000)":
                    "最近线段 (12.260,1.000) 至 (18.000,1.000)"),"first post-move line endpoints before restore");
        }
        // R172, paper mm. All four original width labels overlap their
        // witnesses. The old 10 mm overhang still overlaps an arrow tail.
        foreach(var sample in new[]{
            ('X',94.8,215.23,88.672222,212.755,100.927778,216.755,1),
            ('Y',156.8,225.23,155.275,219.102222,159.275,231.357778,1),
            ('Y',86.8,220.23,85.275,214.102222,89.275,226.357778,-1),
            ('X',113.8,135.23,107.672222,132.755,119.927778,136.755,-1)
        }){
            var (axis,x,y,left,bottom,right,top,sign)=sample;
            var anchor=new Point(x,y);
            var along=axis=='X'?new Point(1,0):new Point(0,1);
            var normal=axis=='X'?new Point(0,sign):new Point(sign,0);
            var label=new Footprint(new Point((left+right)/2,(top+bottom)/2),
                axis=='X'?right-left:top-bottom,axis=='X'?top-bottom:right-left,axis=='X'?0:Math.PI/2);
            assert(label.Aligned(axis=='X') && !label.Aligned(axis!='X') &&
                !new Footprint(anchor,12,4,.2).Aligned(axis=='X'),"width reading direction");
            var lines=new[]{-1,1}.SelectMany(s=>{
                var rail=anchor+along*(s*5);
                return new[]{Footprint.Segment(rail-normal*2,rail+normal*12),
                             Footprint.Segment(rail,rail+along*(s*6.35))};
            }).ToArray();
            bool Clear(Point shift)=>EdgeNotch.WidthClear(new[]{label.Translate(shift)},lines,.75);
            assert(!Clear(new Point(0,0)) && !Clear(along*15) && !Clear(along*(-15)),
                "R172 centered and fixed overhang collide");
            var extent=new EdgeNotch.MarkExtent(axis,anchor,new[]{label},lines,.75);
            var candidates=EdgeNotch.LabelCandidates(axis,anchor,10,normal*(-1),false,7,extent);
            var offsets=EdgeNotch.OffsetLabels(axis,anchor,normal*(-1),extent);
            assert(offsets.Distinct().Count()==6 && offsets.All(p=>(p-anchor).Dot(normal)<=-9 && Clear(p-anchor)) &&
                offsets.Count(p=>Math.Abs((p-anchor).Dot(along))>=19)==4,
                "offset remains on closed side and clears original witnesses");
            var report=new EdgeNotch.Placement();
            report.Record(new[]{label},lines,true,false);
            report.Record(new[]{label},lines,false,false);
            assert(report.ToString()=="读回 2，方向不符 1，过近 1，同向最大净距 0.000 mm","bounded failed width summary");
            assert(candidates.Length==8 && candidates.Take(2).All(p=>Clear(p-anchor)) &&
                (candidates[0]-anchor).Dot(along)>0 && (candidates[1]-anchor).Dot(along)<0,
                "R172 measured overhang clears both original tails");
        }
        var cuts=samples.Select(s=>Cutout(Shape(s.Item2,s.Item3,s.Item4))).ToArray();
        foreach(var (name,c,mouth,tip,corner) in samples){
            var edges=Shape(c,mouth,tip);
            var rails=new[]{edges[1],edges[3]};
            var arc=edges[0];
            foreach(var rim in new[]{arc,Reverse(arc)}){
                Edge Choose(Point actual)=>SlotFragments.BoundedArc(rim.A,rim.B,c,5,
                    q=>Math.Sqrt((q-actual).Dot(q-actual)));
                Edge[] Cap(Point actual)=>EdgeNotch.WallBoundary(edges.Skip(1).Append(
                    SlotFragments.JoinTrimmed(new[]{Choose(actual)})).ToArray());
                var read=Cutout(Cap(tip));
                assert(Plate(read).Matches(Plate(Cutout(edges))),name+" unsplit trimmed mouth");
                Reject(name+" same radius and area on opposite half",()=>Cutout(Cap(c+(c-tip))));
            }
            bool vertical=mouth.X==c.X;
            bool Route(Edge[] lines,params Edge[] trimmed)=>EdgeNotch.FromRim(w,h,lines,c,5,
                ()=>trimmed.Length==0?new[]{Reverse(arc)}:trimmed);
            Edge Quarter(Point a,Point b)=>new Edge(a,b,c,0,c+((a-c)+(b-c))*(1/Math.Sqrt(2)));
            var left=Quarter(arc.A,tip);
            var right=Quarter(tip,arc.B);
            Point Along(double angle)=>c+(arc.A-c)*Math.Cos(angle)+(tip-c)*Math.Sin(angle);
            Edge Fragment(double start,double end)=>new Edge(Along(start),Along(end),c,0,Along((start+end)*.5));
            var shortArc=Fragment(1.54,1.56);
            var tipArc=Fragment(Math.PI,1.56);
            assert(Route(rails,Fragment(0,1.54),shortArc,tipArc) &&
                EdgeNotch.CarriesTip(tipArc,tip) && !EdgeNotch.CarriesTip(shortArc,tip),
                name+" nearest midpoint is not necessarily the tip carrier");
            assert(EdgeNotch.CarriesTip(left,tip) && EdgeNotch.CarriesTip(Reverse(right),tip) &&
                !EdgeNotch.CarriesTip(right,c),name+" seam exactly on far tangent");
            assert(Route(rails,Fragment(.32,1.86),Fragment(0,.32),Fragment(Math.PI,1.86)),
                name+" arbitrary seam angles with shuffled and reversed edges");
            assert(!EdgeNotch.FromRim(w,h,rails.Take(1).ToArray(),c,5,()=>throw new Exception("unrelated rim read")),
                name+" ignore curves without two rails");
            assert(Route(rails,right,Reverse(left)) && Route(rails,left,right),name+" split semicircle on same outer loop");
            assert(!Route(rails,left) && !Route(rails,Quarter(arc.A,c+(c-tip)),Quarter(c+(c-tip),arc.B)),
                name+" quarter arc and opposite semicircle");
            try{
                Route(rails,left,right,right);
                assert(false,name+" repeated trim");
            }catch(InvalidDataException ex){assert(ex.Message.StartsWith("G53 "),name+" repeated trim");}
            assert(Route(rails) && Route(rails.Reverse().Select(Reverse).ToArray()),name+" routed either winding");
            assert(!Route(rails.Take(1).ToArray()) && !Route(rails.Append(rails[0]).ToArray()),name+" bad rails");
            var p=Plate(Cutout(edges));
            var reversed=Plate(Cutout(edges.Reverse().Select(Reverse).ToArray()));
            assert(p.Matches(reversed) && LayerRecord.Create(p,"Plate",null,8,0)==
                LayerRecord.Create(reversed,"Plate",null,8,0),name+" seal stable across winding");
            var site=p.Sites.Single();
            var review=new LayeredReview(site);
            assert(review.Form==name+"开口槽" && review.Faces=="贯穿" &&
                site.Depth==16 && site.Web==0,name+" direction and depth");
            var width=LayeredWidths.Read(p).Single();
            assert(width.Axis==(vertical?'X':'Y') && width.Value==10 && rails.Any(width.A.Same) &&
                rails.Any(width.B.Same) && !width.A.Same(width.B),name+" transverse width between rails");
            assert(width.ThroughLabel && !width.Reference && width.LabelMatches(new[]{"10"," 贯穿"},false) &&
                !width.LabelMatches(new[]{"10"},false) && !width.LabelMatches(new[]{"10 贯穿"},true) &&
                !width.LabelMatches(new[]{"33 贯穿"},false),name+" true through width only");
            var loc=LayeredLocations.Read(p).Single();
            assert(loc.Axis==(vertical?0:1) && loc.Value==(vertical?c.X:c.Y) && loc.Edge.Same(arc),name+" transverse datum");
            var length=LayeredLengths.Read(p).Single();
            assert(length.Open && length.Axis==(vertical?'Y':'X') && length.Value==33 &&
                length.First.Same(arc) && length.Mouth.Equals(mouth),name+" inward extent to far tangent");
            var lip=new Edge(edges[2].B,corner);
            assert(length.Supports(lip) && length.Supports(Reverse(lip)) && !length.Supports(edges[2]) &&
                !length.Supports(new Edge(edges[2].A,corner)) && !length.Supports(rails[0]) &&
                !length.Supports(new Edge(edges[2].B,corner+new Point(1,1))),name+" physical stock lip only");
            Reject(name+" blind",()=>Plate(Cutout(edges,1)));
            Reject(name+" rear blind",()=>Plate(Cutout(edges,0,15)));
            Reject(name+" wrong arc",()=>Plate(Cutout(Shape(c,mouth,c+(c-tip)))));
            Reject(name+" skewed arc",()=>Plate(Cutout(Shape(c,mouth,tip+new Point(.1,.1)))));
            Reject(name+" second stock contact",()=>Plate(Cutout(vertical?
                Shape(new Point(5,c.Y),new Point(5,mouth.Y),new Point(5,tip.Y)):
                Shape(new Point(c.X,5),new Point(mouth.X,5),new Point(tip.X,5)))));
            Reject(name+" wrong opening length",()=>Plate(Cutout(Shape(c,mouth+(c-mouth)*.1,tip))));
        }
        // Reopened STEP measurements, one cylinder per fragment. Never use
        // synthetic endpoints as substitutes for the measured cap or its tip.
        var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"edge-notch-fragments.csv")).Skip(1)
            .Select(line=>line.Split(',')).GroupBy(row=>row[0]).ToDictionary(g=>g.Key,g=>g.ToArray());
        assert(rows.Count==4,"four STEP notch directions");
        int sampleIndex=0;
        foreach(var side in new[]{"right","left","top","bottom"}){
            var (_,c,mouth,tip,_)=samples[sampleIndex++];
            var boundary=Shape(c,mouth,tip);
            var walls=rows[side].GroupBy(r=>r[1]).Select(g=>{
                Edge Measured(string[] row){
                    var m=row.Skip(2).Select(v=>double.Parse(v,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    var fragment=new Edge(new Point(m[1],m[2]),new Point(m[3],m[4]),new Point(m[7],m[8]),0,new Point(m[5],m[6]));
                    var wall=SlotFragments.JoinTrimmed(new[]{fragment});
                    assert(Math.Abs(wall.Sweep*5*t-m[9])<1e-5,side+" STEP wall area");
                    return wall;
                }
                var pair=g.ToArray();
                var lower=Measured(pair[0]);
                assert(pair.Length==2 && pair[0][2]=="0" && pair[1][2]=="16.0" && lower.Same(Measured(pair[1])),
                    side+" STEP both rims");
                return lower;
            }).ToArray();
            assert(walls.Length==3 && walls.Count(e=>EdgeNotch.CarriesTip(e,tip))==1,side+" STEP tip carrier");
            var lines=boundary.Skip(1).ToArray();
            assert(EdgeNotch.FromRim(w,h,new[]{lines[0],lines[2]},c,5,()=>walls),side+" STEP entrance");
            var joined=EdgeNotch.WallBoundary(lines.Concat(walls).ToArray());
            assert(Plate(Cutout(joined)).Matches(Plate(Cutout(boundary))),side+" STEP split faces match intact notch");
            foreach(var bad in new[]{walls.Skip(1),walls.Append(walls[0]),walls.Take(1)}){
                try{
                    EdgeNotch.WallBoundary(lines.Concat(bad).ToArray());
                    assert(false,side+" missing or repeated wall");
                }catch(InvalidDataException ex){assert(ex.Message.StartsWith("G53 "),side+" bad STEP wall rejected");}
            }
        }
        var all=Plate(cuts);
        assert(all.Sites.Length==4 && LayeredWidths.Read(all).Length==4 && LayeredLocations.Read(all).Length==4 &&
            LayeredLengths.Read(all).Length==4 && all.Matches(Plate(cuts.Reverse().ToArray())),"four independent notches");
        assert(cuts.Select(c=>LayerRecord.Create(Plate(c),"Plate",null,8,0)).Distinct().Count()==4,
            "notch direction and location remain distinguishable");
        Reject("top overlaps right",()=>Plate(cuts[0],Cutout(Shape(
            new Point(123,132),new Point(123,160),new Point(123,127)))));
        assert(EdgeNotch.Corner(new Edge(new Point(0,7),new Point(0,0)),0,0) &&
            EdgeNotch.Corner(new Edge(new Point(w,0),new Point(w,7)),0,w) &&
            EdgeNotch.Corner(new Edge(new Point(0,0),new Point(5,0)),1,0) &&
            EdgeNotch.Corner(new Edge(new Point(42,h),new Point(0,h)),1,h),"corner segments survive broken stock sides");
        assert(!EdgeNotch.Corner(new Edge(new Point(3,h),new Point(6,h)),1,h) &&
            !EdgeNotch.Corner(new Edge(new Point(w,0),new Point(w,10)),0,0) &&
            !EdgeNotch.Corner(new Edge(new Point(.8e-6,.8e-6),new Point(0,12)),0,0) &&
            !EdgeNotch.Corner(new Edge(new Point(0,h),new Point(9,h-1)),1,h),"invalid stock references rejected");
    }
}
