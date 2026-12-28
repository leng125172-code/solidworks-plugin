using System;
using System.IO;
using SWOffline.Layout;
using SWOffline.Profiles;

internal static class CornerCases {
    internal static void Run(Action<bool,string> assert){
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var set=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed);
        foreach(var source in set.profiles){
            var p=CornerProfile.Create(source,"new");
            assert(p.fourCorners && p.fields.Count==2 && p.reserved.Count==4,"four corners");
            foreach(var area in p.reserved){
                var mark=new Footprint(new Point(area.x+5,area.y+5),3,3,0);
                assert(p.Zones().Conflict(new[]{mark},.75)==area.name,"reserved "+area.name);
            }
            var copy=p.Copy("copy");
            copy.fields[0].property=copy.fields[1].property="Code";
            copy.CheckEditable();
            assert(p.fields[0].property=="图号" && !source.fourCorners && source.fields.Count==0,"profile isolation");
            void Reject(Action<DrawingProfile> modify){
                var bad=p.Copy("bad");
                modify(bad);
                try{bad.CheckEditable();}catch(InvalidDataException){assert(true,"reject");return;}
                throw new Exception("invalid corner profile accepted");
            }
            Reject(b=>b.reserved.RemoveAt(1));
            Reject(b=>b.reserved[2].x=b.reserved[0].x);
            Reject(b=>b.fields[0].property="other");
            Reject(b=>b.fields[1].numberPosition="左上");
            Reject(b=>b.fields[0].cell=new TitleCell{x=12,y=12,width=30,height=4});
            Reject(b=>b.fields.Clear());
        }
        assert(CornerProfile.CorrectAngle("左上",-Math.PI) && CornerProfile.CorrectAngle("底部",0)
            && !CornerProfile.CorrectAngle("左上",0) && !CornerProfile.CorrectAngle("底部",Math.PI),"opposing number angles");
    }
}
