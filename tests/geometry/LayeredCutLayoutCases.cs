using System;
using System.Collections.Generic;
using System.Linq;
using SWOffline.Layout;
using SWOffline.Profiles;
using System.IO;

internal static class LayeredCutLayoutCases {
    internal static void Run(Action<bool,string> assert,LayeredPlate baseline){
        var title=new ReservedArea{name="title",x=230,y=10,width=180,height=56};
        var a3=new SheetZones(420,297,10,new[]{title});
        var a4=new SheetZones(210,297,10,new[]{new ReservedArea{name="title",x=10,y=10,width=190,height=56}});
        var cuts=LayeredSections.Read(baseline);
        LayeredSheet Default(double w,SheetZones zones,bool rear=true)=>LayeredSheet.Choose(150,160,16,rear,w,297,zones,true,1);
        void Check(LayeredSheet sheet,LayeredCutLayout[] plan,double w,SheetZones zones){
            assert(plan!=null && plan.Length==4 && plan.All(p=>p.Scale==plan[0].Scale),
                "four sections with one common scale");
            var boxes=new List<Footprint>{
                new Footprint(sheet.Main,150*sheet.Scale+46,160*sheet.Scale+48,0),
                new Footprint(sheet.Side,16*sheet.Scale+22,160*sheet.Scale+42,0),
                new Footprint(sheet.Rear,150*sheet.RearScale+32,160*sheet.RearScale+32,0),
                new Footprint(sheet.Iso,166/Math.Sqrt(2)*sheet.IsoScale+6,486/Math.Sqrt(6)*sheet.IsoScale+6,0)
            };
            assert(boxes.All(b=>b.Inside(w,297,13)) && zones.Conflict(boxes,3)==null,
                "main, side, rear and iso clear all reserved areas");
            for(int i=0;i<boxes.Count;i++)
                assert(boxes.Skip(i+1).All(b=>b.Gap(boxes[i])>5),"base view envelopes separate");
            for(int j=0;j<cuts.Length;j++){
                var item=plan[j];
                var cut=cuts[j];
                var unit=(cut.End-cut.Start)*(1/cut.Length);
                var projected=new[]{new Point(0,0),new Point(150,0),new Point(150,160),new Point(0,160)}
                    .Select(p=>p.Dot(unit)).ToArray();
                double length=projected.Max()-projected.Min();
                if(cut.Targets.Contains(4))assert(length>cut.Length+25,"oblique stock projection exceeds cut chord");
                double a=length*item.Scale+10,b=16*item.Scale+14;
                var actual=new Footprint(item.Center,item.Horizontal?a:b,item.Horizontal?b:a,0);
                assert(item.Scale>=.25 && item.Box.Inside(w,297,13) && actual.Inside(w,297,13),"section inside frame");
                assert(zones.Conflict(new[]{item.Box,actual},3)==null,"section avoids title and stamps");
                assert(boxes.All(box=>box.Gap(item.Box)>5 && box.Gap(actual)>5),"section clears annotations");
                // Validate the returned envelope even if neighbouring free space
                // would have concealed a box calculated from the shorter chord.
                assert(item.Box.Inside(item.Center,(item.Horizontal?a:b)+1e-6,(item.Horizontal?b:a)+1e-6,0) &&
                    !item.Box.Inside(item.Center,(item.Horizontal?a:b)-1e-6,(item.Horizontal?b:a)+1e-6,0) &&
                    !item.Box.Inside(item.Center,(item.Horizontal?a:b)+1e-6,(item.Horizontal?b:a)-1e-6,0),
                    "full projection plus section annotation space");
                boxes.Add(actual);
            }
        }
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var profiles=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed);
        DrawingProfile Corners(string name)=>CornerProfile.Create(profiles.profiles.Single(p=>p.name==name),"four corners");
        var landscape=Corners("GB-A3");
        var four=landscape.Zones();
        foreach(bool automatic in new[]{true,false}){
            var sheet=LayeredSheet.Choose(150,160,16,true,landscape.widthMm,landscape.heightMm,four,automatic,
                automatic?landscape.scaleNumerator/landscape.scaleDenominator:2d/3);
            var plan=LayeredCutLayout.Plan(baseline,sheet,landscape.widthMm,landscape.heightMm,four);
            Check(sheet,plan,landscape.widthMm,four);
            LayeredCutLayout[] Reuse(params LayeredCutLayout[] existing)=>
                LayeredCutLayout.Plan(baseline,sheet,landscape.widthMm,landscape.heightMm,four,existing);
            var pinned=plan.Select((p,i)=>LayeredCutLayout.Pinned(p.Center,p.Scale,p.Horizontal,"ZABC"[i].ToString())).ToArray();
            var reopened=Reuse(pinned);
            Check(sheet,reopened,landscape.widthMm,four);
            assert(reopened.Select((p,i)=>p.Center.X==plan[i].Center.X && p.Center.Y==plan[i].Center.Y &&
                p.Horizontal==plan[i].Horizontal && p.Scale==plan[i].Scale &&
                LayeredCutCheck.Label(reopened,i)==pinned[i].ExistingLabel).All(b=>b),"X17 retain all sections and labels");
            var last=pinned[3];
            pinned[3]=null;
            var partial=Reuse(pinned);
            assert(partial!=null && partial[3].ExistingLabel==null && LayeredCutCheck.Label(partial,3)=="C" &&
                partial.Take(3).All(v=>v.ExistingLabel!=null && v.Box.Gap(partial[3].Box)>5),"X17 fill missing section only");
            pinned[3]=LayeredCutLayout.Pinned(last.Center,last.Scale,last.Horizontal," a ");
            assert(Reuse(pinned)==null,"duplicate inherited section labels");
            pinned[3]=LayeredCutLayout.Pinned(sheet.Main,last.Scale,last.Horizontal,"D");
            assert(Reuse(pinned)==null,"section over main view");
            pinned[3]=LayeredCutLayout.Pinned(new Point(15,15),last.Scale,last.Horizontal,"D");
            assert(Reuse(pinned)==null,"section over sheet corner");
            pinned[3]=LayeredCutLayout.Pinned(last.Center,.05,last.Horizontal,"D");
            assert(Reuse(pinned)==null && Reuse(pinned.Take(2).ToArray())==null,"unreadable scale or missing section index");
            assert(LayeredCutCheck.Required(baseline,plan).Length==4,"complete section plan");
            assert((automatic?sheet.Scale>=2d/3:sheet.Scale==2d/3) && plan.All(c=>c.Scale>=.5),
                "A3 four corners retain readable B01-B10 views and four sections");
        }
        void RejectCuts(LayeredCutLayout[] plan){
            try{LayeredCutCheck.Required(baseline,plan);}
            catch(InvalidDataException e) when(e.Message.StartsWith("G64 ")){return;}
            throw new Exception("accepted missing section layout");
        }
        RejectCuts(null);
        RejectCuts(Array.Empty<LayeredCutLayout>());
        RejectCuts(new LayeredCutLayout[cuts.Length]);
        var small=Corners("GB-A4");
        bool refused=false;
        try{
            LayeredSheet.Choose(150,160,16,true,small.widthMm,small.heightMm,small.Zones(),small.autoScale,
                small.scaleNumerator/small.scaleDenominator);
        }catch(InvalidDataException e) when(e.Message.StartsWith("G54 ",StringComparison.Ordinal)){refused=true;}
        assert(refused,"A4 four corners cannot fit B01-B10 at readable scale; reject before creating views");
        var full=Default(420,a3);
        var positions=new[]{full.Main,full.Side,full.Rear,full.Iso};
        var result=LayeredCutLayout.Plan(baseline,full,420,297,a3);
        Check(full,result,420,a3);
        assert(full.Scale==1 && full.RearScale==.5 && full.IsoScale==.4 && result.All(p=>p.Scale==.5),"A3 1:1 with four readable sections");
        assert(positions.SequenceEqual(new[]{full.Main,full.Side,full.Rear,full.Iso}),"existing view anchors preserved");
        var compact=LayeredSheet.Choose(150,160,16,true,420,297,a3,false,.5);
        var spread=LayeredCutLayout.Plan(baseline,compact,420,297,a3);
        Check(compact,spread,420,a3);
        assert(spread.All(p=>p.Scale>=.5),"roomier sheet retains 1:2 or larger");
        var stamped=new SheetZones(420,297,10,new[]{title,new ReservedArea{name="stamp",
            x=spread[0].Center.X-4,y=spread[0].Center.Y-4,width=8,height=8}});
        Check(compact,LayeredCutLayout.Plan(baseline,compact,420,297,stamped),420,stamped);
        var portrait=Default(210,a4);
        var narrow=LayeredCutLayout.Plan(baseline,portrait,210,297,a4);
        if(narrow!=null)Check(portrait,narrow,210,a4);
        var stock=baseline.Width*baseline.Height*baseline.Thickness;
        var simple=Default(420,a3,false);
        var boundary=baseline.Sites[3].Layers.Single().Boundary;
        LayeredPlate One(double low){
            var cut=new SlotProfile.Layer(low,16,boundary,150);
            double volume=cut.Area*(cut.High-cut.Low);
            return new LayeredPlate(150,160,16,stock-volume,new[]{new LayeredPlate.Void(volume,new[]{cut})});
        }
        assert(LayeredCutLayout.Plan(One(0),simple,420,297,a3).Length==0,"through slot needs no depth section");
        var horizontal=LayeredCutLayout.Plan(One(10),simple,420,297,a3).Single();
        assert(horizontal.Horizontal && horizontal.Scale>=.5 &&
            horizontal.Box.Inside(horizontal.Center,150*horizontal.Scale+10.001,16*horizontal.Scale+14.001,0),
            "blind vertical stadium gives a horizontal cut across stock width");
        var blocked=new SheetZones(420,297,10,new[]{title,
            new ReservedArea{name="notes",x=10,y=10,width=219,height=55}});
        assert(LayeredCutLayout.Plan(baseline,full,420,297,blocked)==null,"no partial layout under main view");
        assert(LayeredCutLayout.Plan(baseline,full,210,297,a3)==null,"mismatched sheet");
        assert(LayeredCutLayout.Plan(baseline,Default(420,a3,false),420,297,a3)==null,"missing rear for rear openings");
    }
}
