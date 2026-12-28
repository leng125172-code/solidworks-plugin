using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class LayeredSheetCases {
    internal static void Run(Action<bool,string> assert){
        const double w=420,h=297,width=150,height=160,thickness=16;
        var title=new ReservedArea{name="title",x=230,y=10,width=180,height=56};
        var a3=new SheetZones(w,h,10,new[]{title});
        var a4=new SheetZones(210,h,10,new[]{new ReservedArea{name="title",x=10,y=10,width=190,height=56}});
        bool Same(Point a,Point b)=>Math.Abs(a.X-b.X)<1e-7 && Math.Abs(a.Y-b.Y)<1e-7;
        void Verify(LayeredSheet plan,double sheetWidth,SheetZones zones,bool rear){
            assert(plan.Scale>0 && plan.IsoScale>0 && (!rear || plan.RearScale>0),"positive sheet ratios");
            // Project the eight stock corners onto the two isometric basis vectors.
            // Expand each projected view by its required annotation space.
            var corners=(from x in new[]{0d,width} from y in new[]{0d,height} from z in new[]{0d,thickness}
                         select new Point((x-z)/Math.Sqrt(2),(x+2*y+z)/Math.Sqrt(6))).ToArray();
            var boxes=new List<Footprint>{
                new Footprint(plan.Main,width*plan.Scale+46,height*plan.Scale+48,0),
                new Footprint(plan.Side,thickness*plan.Scale+22,height*plan.Scale+42,0),
                new Footprint(plan.Iso,(corners.Max(p=>p.X)-corners.Min(p=>p.X))*plan.IsoScale+6,
                    (corners.Max(p=>p.Y)-corners.Min(p=>p.Y))*plan.IsoScale+6,0)
            };
            if(rear)boxes.Add(new Footprint(plan.Rear,width*plan.RearScale+32,height*plan.RearScale+32,0));
            assert(boxes.All(box=>box.Inside(sheetWidth,h,13)) && zones.Conflict(boxes,3)==null,
                "projected views clear frame and reserved zones");
            for(int i=1;i<boxes.Count;i++)
                assert(boxes.Take(i).All(box=>!box.Conflicts(boxes[i],5)),"projected views do not overlap");
        }
        void Reject(string label,Func<LayeredSheet> choose){
            try{_ = choose();}
            catch(InvalidDataException e){assert(e.Message.StartsWith("G54 ",StringComparison.Ordinal),label);return;}
            assert(false,"invalid multi-view layout accepted "+label);
        }
        var full=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,true,2);
        assert(full.Scale==1 && full.RearScale>=.5 && full.IsoScale>=.25,"A3 full-size master, legible rear and ISO");
        Verify(full,w,a3,true);
        var portrait=LayeredSheet.Choose(width,height,thickness,true,210,h,a4,true,1);
        assert(portrait.Scale==.5 && portrait.RearScale>=.25 && portrait.IsoScale>=.25,"A4 fit rear and master above full-width title");
        Verify(portrait,210,a4,true);
        var frontOnly=LayeredSheet.Choose(width,height,thickness,false,w,h,a3,false,1);
        assert(frontOnly.Scale==1,"front-only fixed scale");
        Verify(frontOnly,w,a3,false);
        var manual=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,.5);
        assert(manual.Scale==.5,"fixed scale cannot silently enlarge");
        Verify(manual,w,a3,true);
        // Reuse the reference positions at a smaller ratio. The extra space must
        // not cause the existing views to move, resize or exchange roles.
        var pinned=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,true,.5,full.Main,full.Side,
            full.Iso,full.IsoScale,full.Rear,full.RearScale);
        assert(Same(pinned.Main,full.Main) && Same(pinned.Side,full.Side) && Same(pinned.Rear,full.Rear) &&
            Same(pinned.Iso,full.Iso) && pinned.Scale==.5 && pinned.RearScale==full.RearScale &&
            pinned.IsoScale==full.IsoScale,"existing view centres and individual ratios are immutable");
        Verify(pinned,w,a3,true);
        var supplement=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,full.Scale,full.Main,full.Side);
        assert(Same(supplement.Main,full.Main) && Same(supplement.Side,full.Side),"supplement rear and ISO in free space");
        Verify(supplement,w,a3,true);
        var preserveIso=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,true,full.Scale,
            full.Main,full.Side,full.Iso,full.IsoScale);
        assert(Same(preserveIso.Main,full.Main) && Same(preserveIso.Side,full.Side) &&
            Same(preserveIso.Iso,full.Iso) && preserveIso.IsoScale==full.IsoScale,"supplement rear alone");
        Verify(preserveIso,w,a3,true);
        var preserveRear=LayeredSheet.Choose(width,height,thickness,true,w,h,a3,true,full.Scale,
            full.Main,full.Side,null,1,full.Rear,full.RearScale);
        assert(Same(preserveRear.Main,full.Main) && Same(preserveRear.Side,full.Side) &&
            Same(preserveRear.Rear,full.Rear) && preserveRear.RearScale==full.RearScale,"supplement ISO alone");
        Verify(preserveRear,w,a3,true);
        var stamp=new ReservedArea{name="stamp",x=full.Iso.X-5,y=full.Iso.Y-5,width=10,height=10};
        var stamped=new SheetZones(w,h,10,new[]{title,stamp});
        var relocated=LayeredSheet.Choose(width,height,thickness,true,w,h,stamped,true,1);
        assert(!Same(relocated.Iso,full.Iso),"new view relocates around stamp");
        Verify(relocated,w,stamped,true);
        Reject("stamp on pinned ISO",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,stamped,
            true,full.Scale,full.Main,full.Side,full.Iso,full.IsoScale));
        var blocked=new SheetZones(w,h,10,new[]{new ReservedArea{name="occupied",x=0,y=0,width=w,height=h}});
        Reject("no drawable area",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,blocked,true,1));
        Reject("wrong sheet",()=>LayeredSheet.Choose(width,height,thickness,true,210,h,a3,true,1));
        Reject("fixed oversize",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,2));
        Reject("nonfinite scale",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,double.NaN));
        Reject("zero thickness",()=>LayeredSheet.Choose(width,height,0,true,w,h,a3,true,1));
        Reject("nonfinite body",()=>LayeredSheet.Choose(double.PositiveInfinity,height,thickness,true,w,h,a3,true,1));
        Reject("overlaid existing side",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,full.Main,full.Main));
        Reject("existing view on frame",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,new Point(10,150),full.Side));
        Reject("ISO over title",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,
            full.Main,full.Side,new Point(315,38),.25));
        Reject("rear over ISO",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,
            full.Main,full.Side,full.Iso,full.IsoScale,full.Iso,.25));
        Reject("invalid rear ratio",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,
            full.Main,full.Side,full.Iso,full.IsoScale,full.Rear,0));
        Reject("invalid ISO ratio",()=>LayeredSheet.Choose(width,height,thickness,true,w,h,a3,false,1,
            full.Main,full.Side,full.Iso,double.NaN));
    }
}
