using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Section=SWOffline.Layout.HoleProfile.Section;

internal static class CounterScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string front="H04|105|75|20|front|through|7|20|plain|0|0|0||D4|0|0|0|-|-|-|13@5";
        const string back="H05|15|45|20|back|through|7|20|plain|0|0|0||D5|0|0|0|-|-|-|13@5";
        HoleDesign.Record[] Read(params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?"7|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        void Reject(Action run,string reason){
            try{run();assert(false,"accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20"),"H20 for "+reason);}
        }
        foreach(var entry in new[]{front,back}){
            bool rear=entry==back;
            var r=Read(entry).Single();
            var p=r.Site.Profile;
            assert(p.Type==HoleProfile.Shape.Counterbore && p.Through && p.Rear==rear &&
                p.Walls.Length==2 && p.Walls[0].A==13 && p.Walls[0].B==13 && p.Walls[0].End==5 &&
                p.Walls[1].A==7 && p.Walls[1].B==7 && p.Walls[1].Start==5 && p.Walls[1].End==20,
                "H04/H05 machining depth from large rim");
            var actual=new HoleDesign.Site(r.Site.Id,r.Site.X,r.Site.Y,new HoleProfile(20,rear?
                new[]{new Section(0,15,7,7),new Section(15,20,13,13)}:
                new[]{new Section(0,5,13,13),new Section(5,20,7,7)}));
            void Match(string row)=>HoleDesign.Group(new[]{actual},Read(row),"Plate","R1");
            Match(entry);
            Reject(()=>Match(entry.Replace(rear?"back":"front",rear?"front":"back")),"reversed machining face");
            Reject(()=>Match(entry.Replace("13@5","13@5.000001")),"changed depth");
            Reject(()=>Match(entry.Replace("13@5","13.000001@5")),"changed large rim");
            Reject(()=>Match(entry.Replace("|7|20|","|7.000001|20|")),"changed pilot");
            foreach(var field in new[]{"","13","@5","13@","13@@5","13@5/10@8","13@5@90","13@0","13@-1",
                "13@20","13@21","7@5","6@5","13@NaN","13@1e1","13@ 5","13@5.0000001"})
                Reject(()=>Read(entry.Replace("13@5",field)),"invalid cylindrical recess "+field);
            foreach(var bad in new[]{entry+"|-",entry.Replace("|13@5",""),entry.Replace("through|7|20","blind|7|12"),
                entry.Replace("through|7|20","through|7|19"),entry.Replace("plain|0|0|0|","thread|8|1|20|6H"),
                entry.Replace("plain|0|0|0|","pin|7|0|0|H7"),entry.Replace("|0|0|0|-|-|-","|118|0|0|-|-|-"),
                entry.Replace("|0|0|0|-|-|-","|0|14|90|-|-|-"),entry.Replace("|-|-|-","|15@4/10@10|-|-"),
                entry.Replace("|-|-|-","|-|9@10|-"),entry.Replace("|-|-|-","|-|-|14@4@90")})
                Reject(()=>Read(bad),"invalid counterbore semantics");
        }
        Reject(()=>Read(back.Replace("13@5","-")),"back through without entry");
        var mixed=Read(front,back,front.Replace("H04|105","H14|15"),
            "H12|105|15|20|front|blind|8|14|plain|0|0|0||D12|118|0|0|-|-|14@4@90|-",
            "H06|45|45|20|front|through|7|20|plain|0|0|0||D6|0|14|90|-|-|-|-");
        var groups=HoleDesign.Group(mixed.Select(r=>r.Site).ToArray(),mixed,"Plate","R1");
        assert(groups.Length==4 && groups.Single(g=>g.Length==2).Select(s=>s.Id).SequenceEqual(new[]{"H04","H14"}) &&
            groups.Any(g=>g.Length==1 && g[0].Id=="H05"),"group front recesses only, isolate rear and conical features");
    }
}
