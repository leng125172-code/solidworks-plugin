using System;
using System.IO;
using SWOffline.Layout;
using SWOffline.Profiles;
using Wall=SWOffline.Layout.SealProfile.Wall;

internal static class SealLayoutCases {
    internal static void Run(Action<bool,string> assert){
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var set=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed);
        foreach(var source in set.profiles)
        foreach(bool back in new[]{false,true}){
            var template=CornerProfile.Create(source,"ring");
            var zones=template.Zones();
            var w=template.widthMm;var h=template.heightMm;
            if(back){
                var dual=new PocketProfile(66,40,16,25860,new[]{new PocketProfile.Site(5,5,26,30,4),
                    new PocketProfile.Site(35,5,26,30,7,true)});
                if(w==210){
                    // Two dimensioned faces plus the aligned section cannot fit the
                    // remaining A4 space at the supported readable scales.
                    try{AxialLayout.Choose(null,null,w,h,zones,true,1,pocket:dual);assert(false,"crowded A4");}
                    catch(InvalidDataException e){assert(e.Message.StartsWith("J11 "),"ask for larger paper");}
                }else{
                    var col=new PocketProfile(60,90,16,67590,new[]{new PocketProfile.Site(7,5,26,30,4),
                        new PocketProfile.Site(13,45,30,35,7,true)});
                    var columnPlan=AxialLayout.Choose(null,null,w,h,zones,true,1,pocket:col);
                    var c=columnPlan.Sheet;
                    assert(c.Main.Y==columnPlan.Cut.Y && c.Scale*60>=55 && c.RearScale==c.Scale,
                        "vertical section matches main height and keeps readable scale");
                    var keepCol=AxialLayout.Choose(null,null,w,h,zones,false,c.Scale,c.Main,c.Side,c.Iso,
                        c.IsoScale,c.Rear,c.RearScale,pocket:col,existingCut:columnPlan.Cut);
                    assert(keepCol.Cut.Equals(columnPlan.Cut),"retain vertical pocket section");
                    var both=AxialLayout.Choose(null,null,w,h,zones,true,1,pocket:dual);
                    var dualSheet=both.Sheet;
                    double span=66*dualSheet.Scale+46,rise=40*dualSheet.Scale+44;
                    var mainBox=new Footprint(dualSheet.Main,span,rise,0);
                    var backBox=new Footprint(dualSheet.Rear,span,rise,0);
                    assert(dualSheet.RearScale==dualSheet.Scale && !mainBox.Conflicts(backBox,5) &&
                        zones.Conflict(new[]{mainBox,backBox},5)==null,"both faces need full annotation space");
                    var fixedDual=AxialLayout.Choose(null,null,w,h,zones,false,dualSheet.Scale,dualSheet.Main,dualSheet.Side,
                        dualSheet.Iso,dualSheet.IsoScale,dualSheet.Rear,dualSheet.RearScale,pocket:dual,existingCut:both.Cut);
                    assert(fixedDual.Sheet.Rear.Equals(dualSheet.Rear) && fixedDual.Cut.Equals(both.Cut),"preserve both faces");
                }
                var part=new PocketProfile(66,40,16,32640,new[]{new PocketProfile.Site(9,8,40,24,6)},true);
                part.Bind("A","V1|A|R3|POCKET|-Z|66,40,16|9,8,40,24,6");
                var pocketZones=zones;
                if(w==210){
                    try{AxialLayout.Choose(null,null,w,h,zones,true,1,pocket:part);assert(false,"crowded rear A4");}
                    catch(InvalidDataException e){assert(e.Message.StartsWith("J11 "),"keep A4 corner blocks clear");}
                    // A separate, compact four-corner format with a shorter title block.
                    pocketZones=new SheetZones(w,h,10,new[]{
                        new ReservedArea{name="图号",x=10,y=275,width=60,height=12},
                        new ReservedArea{name="偏差",x=146,y=266,width=54,height=21},
                        new ReservedArea{name="技术要求",x=10,y=38,width=100,height=20},
                        new ReservedArea{name="标题栏",x=10,y=10,width=190,height=28}},true);
                }
                var planRear=AxialLayout.Choose(null,null,w,h,pocketZones,true,1,pocket:part);
                var sheetRear=planRear.Sheet;
                double k=sheetRear.RearScale;
                var rearBox=new Footprint(sheetRear.Rear,66*k+46,40*k+44,0);
                assert(k==sheetRear.Scale && k*66>=55 && pocketZones.Conflict(new[]{rearBox},5)==null &&
                    !rearBox.Conflicts(new Footprint(planRear.Cut,66*k+46,16*k+28,0),5),"rear pocket dimension space");
                var fixedRear=AxialLayout.Choose(null,null,w,h,pocketZones,false,k,sheetRear.Main,sheetRear.Side,
                    sheetRear.Iso,sheetRear.IsoScale,sheetRear.Rear,k,pocket:part,existingCut:planRear.Cut);
                assert(fixedRear.Sheet.Rear.Equals(sheetRear.Rear) && fixedRear.Cut.Equals(planRear.Cut),"preserve pocket back and cut");
                assert(part.PaperX(part.Back,12,78,21)==69 && part.PaperX(part.Back,12,78,61)==29 && part.EntryZ(part.Back)==0,
                       "asymmetric rear opening measured from projected right");
            }
            if(!back){
                foreach(var finish in new[]{
                    new EdgeFinishProfile("CHAMFER",66,40,16,3,3,0,0,41943),
                    new EdgeFinishProfile("CHAMFER",66,40,16,6,3,0,0,41646),
                    new EdgeFinishProfile("OUTER",66,40,16,6,6,0,0,41730.10603623233),
                    new EdgeFinishProfile("INNER",66,40,16,5,5,20,12,58434.093030394215)}){
                    var result=AxialLayout.Choose(null,null,w,h,zones,true,1,finish:finish);
                    var v=result.Sheet;
                    var again=AxialLayout.Choose(null,null,w,h,zones,false,v.Scale,v.Main,v.Side,v.Iso,v.IsoScale,finish:finish);
                    var retained=AxialLayout.Choose(null,null,w,h,zones,true,v.Scale,v.Main,v.Side,v.Iso,v.IsoScale,
                        finish:finish,existingCut:result.Cut);
                    assert(retained.Cut.Equals(result.Cut) && retained.Sheet.Scale==v.Scale,"retain vertical cut at main scale");
                    assert(result.Cut.Y==v.Main.Y && result.Cut.Equals(again.Cut) && v.Scale*66>=55 &&
                        zones.Conflict(new[]{new Footprint(result.Cut,finish.Height*v.Scale+40,40*v.Scale+26,0)},5)==null,
                        "edge finish vertical section");
                }
                foreach(var pocket in new[]{
                    new PocketProfile(66,40,16,32640,new[]{new PocketProfile.Site(13,8,40,24,6)}),
                    new PocketProfile(66,40,16,23520,new[]{new PocketProfile.Site(5,5,26,30,4),new PocketProfile.Site(35,5,26,30,4)}),
                    new PocketProfile(66,40,16,10992,new[]{new PocketProfile.Site(2,2,62,36,2)})}){
                    var result=AxialLayout.Choose(null,null,w,h,zones,true,1,pocket:pocket);
                    var v=result.Sheet;
                    var again=AxialLayout.Choose(null,null,w,h,zones,false,v.Scale,v.Main,v.Side,v.Iso,v.IsoScale,pocket:pocket);
                    assert(result.Cut.X==v.Main.X && result.Cut.Equals(again.Cut) && v.Scale*66>=55 &&
                        zones.Conflict(new[]{new Footprint(result.Cut,66*v.Scale+46,16*v.Scale+28,0)},5)==null,
                        "pocket pinned cross section");
                }
                foreach(var shape in new[]{
                    new RaisedProfile("STEP",66,40,16,0,20,20,12,58080),
                    new RaisedProfile("RIB",66,40,16,0,18,4,14,45936),
                    new RaisedProfile("BOSS",66,40,16,33,20,24,12,47668.672105403166)}){
                    var result=AxialLayout.Choose(null,null,w,h,zones,true,1,raised:shape);
                    var v=result.Sheet;
                    var again=AxialLayout.Choose(null,null,w,h,zones,false,v.Scale,v.Main,v.Side,v.Iso,v.IsoScale,raised:shape);
                    assert(result.Cut.Y==v.Main.Y && result.Cut.Equals(again.Cut) && v.Scale*66>=55 &&
                        zones.Conflict(new[]{new Footprint(result.Cut,shape.Height*v.Scale+26,shape.Width*v.Scale+26,0)},5)==null,
                        "vertical section for "+shape.Kind);
                }
                var relief=new ReliefProfile(66,40,16,13,8,40,24,3,10,31791.769983530754);
                var cavity=AxialLayout.Choose(null,null,w,h,zones,true,1,relief:relief);
                var a=cavity.Sheet;
                var saved=AxialLayout.Choose(null,null,w,h,zones,false,a.Scale,a.Main,a.Side,a.Iso,a.IsoScale,relief:relief);
                assert(saved.Cut.Equals(cavity.Cut) && a.Scale*66>=55 && new LayeredRadius(relief).Matches("4-R3"),"relief pinned and grouped");
                var key=new KeywayProfile(66,32,15,51,8,4,51782.07947620776);
                var slot=AxialLayout.Choose(null,key,w,h,zones,true,1);
                var sheet=slot.Sheet;
                var repeat=AxialLayout.Choose(null,key,w,h,zones,false,sheet.Scale,sheet.Main,sheet.Side,sheet.Iso,sheet.IsoScale);
                assert(repeat.Cut.Equals(slot.Cut) && slot.Cut.X==sheet.Main.X && sheet.Scale*66>=55 &&
                    zones.Conflict(new[]{new Footprint(slot.Cut,66*sheet.Scale+44,32*sheet.Scale+36,0)},5)==null,
                    "keyway section clears four corners");
            }
            Wall Groove(double d)=>new Wall(d,back?0:9,back?3:12);
            var p=new SealProfile(12,29141.413454698923,new[]{new Wall(24,0,12),Groove(40),Groove(48),new Wall(62,0,12)});
            var plan=AxialLayout.Choose(p,null,w,h,zones,true,1);
            var s=plan.Sheet;
            if(w==420){
                // An engineer dragged the section off the parent projection axis.
                var main=new Point(100,222);
                var side=new Point(180,222);
                var iso=new Point(340,140);
                var rear=new Point(245,194);
                AxialLayout Keep(Point at)=>AxialLayout.Choose(p,null,w,h,zones,true,1,
                    main,side,iso,.5,back?rear:null,1,existingCut:at);
                void Reject(Point at,string reason){
                    try{Keep(at);assert(false,reason);}
                    catch(InvalidDataException ex){assert(ex.Message.StartsWith("J11 "),reason);}
                }
                var moved=new Point(122,127.1);
                var kept=Keep(moved);
                assert(kept.Cut.Equals(moved) && kept.Sheet.Scale==1 && kept.Sheet.Main.Equals(main) &&
                    kept.Sheet.Side.Equals(side) && kept.Sheet.Iso.Equals(iso) && (!back || kept.Sheet.Rear.Equals(rear)),
                    "retain off-axis section and other projections");
                Reject(new Point(122,127),"reserved technical block plus five millimetres");
                Reject(new Point(67,135),"cut annotation rail inside frame margin");
                Reject(main,"cut overlaps main");
                Reject(side,"cut overlaps side");
                Reject(iso,"cut overlaps iso");
                if(back)Reject(rear,"cut overlaps rear");
                try{AxialLayout.Choose(p,null,w,h,zones,true,1,existingCut:moved);assert(false,"cut without parent");}
                catch(InvalidDataException ex){assert(ex.Message.StartsWith("J11 "),"cut without parent");}
            }
            var pinned=AxialLayout.Choose(p,null,w,h,zones,true,s.Scale,s.Main,s.Side,s.Iso,s.IsoScale,
                back?s.Rear:null,back?s.RearScale:1);
            assert(pinned.Cut.Equals(plan.Cut) && plan.Cut.X==s.Main.X && s.Scale*62>=55 &&
                (s.RearScale>0)==back && zones.Conflict(new[]{new Footprint(plan.Cut,62*s.Scale+44,12*s.Scale+28,0)},5)==null,
                "axial section and pinned template");
            try{AxialLayout.Choose(p,null,w,h,zones,false,20);assert(false,"oversize ring");}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("J11 "),"no room");}
        }
    }
}
