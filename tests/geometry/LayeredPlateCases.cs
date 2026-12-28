using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class LayeredPlateCases {
    internal static void Run(Action<bool,string> assert){
        const double width=150,height=160,thickness=16,stock=width*height*thickness;
        var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"slot-walls.csv")).Skip(1)
            .Select(line=>line.Split(',').Select(s=>double.Parse(s,CultureInfo.InvariantCulture)).ToArray())
            .Where(r=>r[0]>=1 && r[0]<=10).GroupBy(r=>(int)r[0])
            .ToDictionary(g=>g.Key,g=>g.ToArray());
        // The file records removed volume per site. Site 7 comprises two
        // disconnected cuts, site 9 one continuous stepped cut.
        double Volume(int site)=>rows[site].Select(r=>r[12]).Distinct().Single();
        double solid=stock-Enumerable.Range(1,10).Sum(Volume);
        Layer Slice(int site,int index=0,double? low=null,double? high=null,double dx=0,double dy=0){
            var section=rows[site].GroupBy(r=>(Low:r[1],High:r[2])).OrderBy(g=>g.Key.Low).ElementAt(index);
            var edges=section.Select(r=>{
                Point At(int col)=>new Point(r[col]+dx,r[col+1]+dy);
                return new Edge(At(3),At(5),At(9),r[11],At(7));
            }).Reverse().ToArray();
            return new Layer(low??section.Key.Low,high??section.Key.High,edges,width);
        }
        double Amount(Layer layer)=>layer.Area*(layer.High-layer.Low);
        Cut Single(Layer layer)=>new Cut(Amount(layer),new[]{layer});
        Cut[] Fixture(bool reverse){
            return Enumerable.Range(1,10).SelectMany(site=>{
                int count=rows[site].Select(r=>(r[1],r[2])).Distinct().Count();
                var layers=Enumerable.Range(0,count).Select(i=>Slice(site,i)).ToArray();
                if(reverse)Array.Reverse(layers);
                return site==7?layers.Select(Single).ToArray():new[]{new Cut(Volume(site),layers)};
            }).ToArray();
        }
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        void Verify(Cut[] cuts){
            var plate=new LayeredPlate(width,height,thickness,solid,cuts);
            assert(plate.Sites.Length==10,"ten sites from eleven removed solids");
            SlotProfile Site(double x,double y)=>plate.Sites.Single(s=>
                Near(s.Layers[0].Center.X,x) && Near(s.Layers[0].Center.Y,y));
            var horizontal=Site(25,140);
            assert(horizontal.Type==Kind.Through && horizontal.Layers[0].Length==34 &&
                Near(horizontal.Layers[0].Degrees,0),"B01 horizontal");
            var front=Site(75,140);
            assert(front.Type==Kind.FrontBlind && front.Depth==6 && front.Web==10,"B02 front depth");
            var open=Site(122,140);
            assert(open.Type==Kind.Through && open.Layers[0].Open && open.Layers[0].Length==33,"B03 edge opening");
            var vertical=Site(25,100);
            assert(vertical.Type==Kind.Through && Near(vertical.Layers[0].Degrees,90),"B04 vertical");
            var angled=Site(75,100);
            assert(angled.Type==Kind.FrontBlind && angled.Depth==7 && Near(angled.Layers[0].Degrees,30),"B05 inclined");
            var rear=Site(125,100);
            assert(rear.Type==Kind.RearBlind && rear.Depth==5 && rear.Web==11,"B06 rear depth");
            var pair=Site(25,60);
            assert(pair.Type==Kind.Opposed && pair.Web==5 && pair.Layers.Length==2 &&
                pair.Layers[0].High==6 && pair.Layers[1].Low==11,"B07 remaining material");
            var window=Site(75,60);
            assert(window.Type==Kind.Through && window.Layers[0].Arcs==4 && window.Layers[0].Radius==4,"B08 window");
            var step=Site(125,60);
            assert(step.Type==Kind.Stepped && step.Depth==4 && step.Layers.Length==2 &&
                step.Layers[0].Width==8 && step.Layers[1].Width==16,"B09 single stepped cut");
            var dove=Site(75,20);
            assert(dove.Type==Kind.Dovetail && dove.Depth==8 && Near(dove.FlankAngle,60) &&
                dove.Layers[0].Length==150 && dove.Layers.Last().Width==12,"B10 full length dovetail");
        }
        var original=Fixture(false);
        assert(original.Length==11 && Near(Amount(Slice(7))+Amount(Slice(7,1)),Volume(7)),"two B07 voids");
        Verify(original);
        var baseline=new LayeredPlate(width,height,thickness,solid,original);
        var table=new LayeredPlate(width,height,thickness,solid,original).Sites.Select(s=>new LayeredReview(s)).ToArray();
        assert(table[0].Location=="中心 25 / 140" && table[0].Size.Contains("圆心距 24"),"pitch not length");
        assert(table[2].Location=="圆心 122 / 140" && table[2].Size=="向内 33，宽 10","edge opening datum");
        assert(table[4].Size.EndsWith("30°") && table[4].Web=="9","inclined rail");
        assert(table[5].Faces=="背深 5" && table[5].Section.Contains("背视"),"rear view");
        assert(table[6].Faces=="正深 5，背深 6" && table[6].Web=="5" &&
            !table[6].Faces.Contains("贯穿"),"opposed review");
        assert(table[7].Size.Contains("4 × R4"),"window radius count");
        assert(table[8].Faces=="正深 4，下层贯穿" && table[8].Size.Contains("上 38 × 16") &&
            table[8].Size.Contains("下 32 × 8") && table[8].Web=="—","stepped review");
        assert(table[9].Size=="口宽 12，斜面 60°" && table[9].Web=="8","dovetail review");
        var marks=LayeredWidths.Read(baseline);
        assert(baseline.NeedsBack && marks.Length==13,"ten front and three rear spans");
        void Expect(int site,bool rear,char axis,double mm){
            assert(marks.Count(m=>m.Site==site-1 && m.Back==rear && m.Axis==axis &&
                Near(m.Value,mm))==1,"B"+site+" width or window side");
        }
        Expect(1,false,'Y',10);Expect(2,false,'Y',10);Expect(3,false,'Y',10);
        Expect(4,false,'X',8);Expect(5,false,'A',10);Expect(6,true,'Y',10);
        Expect(7,true,'Y',10);Expect(7,false,'Y',10);
        Expect(8,false,'X',36);Expect(8,false,'Y',22);
        Expect(9,false,'Y',16);Expect(9,true,'Y',8);Expect(10,false,'Y',12);
        assert(marks.Where(m=>m.Site==2).All(m=>m.A.A.X!=m.A.B.X && m.B.A.X!=m.B.B.X),
            "avoid virtual closing edge at open end");
        assert(marks.Where(m=>m.Site==6).All(m=>Near(m.Anchor.X,25) && Near(m.Anchor.Y,60)),
            "overlaid opposed widths retain both references");
        var reverseLayers=Fixture(true);
        assert(baseline.Matches(new LayeredPlate(width,height,thickness,solid,reverseLayers.Reverse().ToArray())),
            "preview accepts reordered bodies");
        assert(!baseline.Matches(null),"missing model blocked");
        // Vary which of the two opposing mouths is encountered first.
        for(int i=0;i<reverseLayers.Length;i++)
            Verify(reverseLayers.Skip(i).Concat(reverseLayers.Take(i)).Reverse().ToArray());

        LayeredPlate Simple(params Layer[] layers)=>new LayeredPlate(width,height,thickness,
            stock-layers.Sum(Amount),layers.Select(Single).ToArray());
        assert(!Simple(Slice(2)).NeedsBack && Simple(Slice(6)).NeedsBack,"back view based on entry");
        assert(!Simple(Slice(7,1),Slice(7)).Matches(Simple(Slice(7,1,low:9.5),Slice(7))),
            "same projected width with changed web blocked");
        assert(!Simple(Slice(2)).Matches(Simple(Slice(2,dx:1))),"shifted opening blocked");
        var changed=Simple(Slice(7,1,low:9.5),Slice(7,high:4.25)).Sites.Single();
        assert(changed.Type==Kind.Opposed && changed.Web==5.25 && changed.Layers[0].High==4.25 &&
            changed.Layers[1].Low==9.5,"altered front and rear depths");
        var lower=Slice(9,high:10.5);var upper=Slice(9,1,low:10.5);
        double stepVolume=Amount(lower)+Amount(upper);
        var resized=new LayeredPlate(width,height,thickness,stock-stepVolume,
            new[]{new Cut(stepVolume,new[]{upper,lower})}).Sites.Single();
        assert(resized.Type==Kind.Stepped && resized.Depth==5.5,"altered step shoulder");

        void Reject(string label,Func<LayeredPlate> build){
            try{_ = build();}
            catch(InvalidDataException e){assert(e.Message.StartsWith("G51 ",StringComparison.Ordinal),label);return;}
            assert(false,"accepted "+label);
        }
        LayeredPlate Full(Cut[] cuts,double volume)=>new LayeredPlate(width,height,thickness,volume,cuts);
        Reject("missing rear void",()=>Full(original.Where((_,i)=>i!=6).ToArray(),solid));
        Reject("stock volume drift",()=>Full(original,solid-1));
        Reject("nonfinite solid volume",()=>Full(original,double.NaN));
        Reject("nonfinite stock",()=>new LayeredPlate(width,double.PositiveInfinity,thickness,solid,original));
        Reject("negative thickness",()=>new LayeredPlate(width,height,-1,solid,original));
        Reject("null cut array",()=>Full(null,solid));
        Reject("missing cut",()=>Full(new Cut[]{null},solid));
        Reject("missing contour",()=>Full(new[]{new Cut(Volume(1),null)},stock-Volume(1)));
        Reject("missing layer",()=>Full(new[]{new Cut(Volume(1),new Layer[]{null})},stock-Volume(1)));
        Reject("missing depth",()=>Simple(Slice(1,low:16)));
        Reject("closed cut tangent to stock",()=>Simple(Slice(1,dx:-8)));
        Reject("ambiguous third coaxial cut",()=>Simple(Slice(7),Slice(7,1),Slice(7,1,low:13)));
        Reject("duplicate slot",()=>Simple(Slice(1),Slice(1)));
        Reject("overlapping slots",()=>Simple(Slice(1),Slice(1,dx:31)));
        Reject("inclined cut outside stock",()=>Simple(Slice(5,dy:50)));
        Reject("round end beyond left stock edge",()=>Simple(Slice(1,dx:-8.1)));
        Reject("vertical cut below stock",()=>Simple(Slice(4,dy:-86)));
        Reject("rounded window outside stock",()=>Simple(Slice(8,dx:58)));
        Reject("opposing cuts overlap",()=>Simple(Slice(7,high:12),Slice(7,1)));
        Reject("opposing cuts touch",()=>Simple(Slice(7,high:11),Slice(7,1)));
        Reject("opposing cuts off axis",()=>Simple(Slice(7),Slice(7,1,dx:.2)));
        Reject("opposed voids misreported as connected",()=>Full(new[]{
            new Cut(Volume(7),new[]{Slice(7),Slice(7,1)})},stock-Volume(7)));
        Reject("step split across touching voids",()=>Simple(lower,upper));
        Reject("step shoulder shifted",()=>Full(new[]{
            new Cut(stepVolume,new[]{lower,Slice(9,1,low:10.5,dy:.5)})},stock-stepVolume));
        Reject("equal and opposite volume errors",()=>Full(new[]{
            new Cut(Volume(1)+3,new[]{Slice(1)}),new Cut(Volume(2)-3,new[]{Slice(2)})},
            stock-Volume(1)-Volume(2)));
        Reject("shifted dovetail misses one end",()=>Full(new[]{new Cut(Volume(10),
            Enumerable.Range(0,5).Select(i=>Slice(10,i,dx:.1)).ToArray())},stock-Volume(10)));
    }
}
