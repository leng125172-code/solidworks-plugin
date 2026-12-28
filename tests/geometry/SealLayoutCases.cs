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
            Wall Groove(double d)=>new Wall(d,back?0:9,back?3:12);
            var p=new SealProfile(12,29141.413454698923,new[]{new Wall(24,0,12),Groove(40),Groove(48),new Wall(62,0,12)});
            var plan=SealLayout.Choose(p,w,h,zones,true,1);
            var s=plan.Sheet;
            var pinned=SealLayout.Choose(p,w,h,zones,true,s.Scale,s.Main,s.Side,s.Iso,s.IsoScale,
                back?s.Rear:null,back?s.RearScale:1);
            assert(pinned.Cut.Equals(plan.Cut) && plan.Cut.X==s.Main.X && s.Scale*62>=55 &&
                (s.RearScale>0)==back && zones.Conflict(new[]{new Footprint(plan.Cut,62*s.Scale+44,12*s.Scale+28,0)},5)==null,
                "axial section and pinned template");
            try{SealLayout.Choose(p,w,h,zones,false,20);assert(false,"oversize ring");}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("J11 "),"no room");}
        }
    }
}
