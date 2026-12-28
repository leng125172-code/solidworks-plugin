using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class StepScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string row="H07|75|45|20|front|through|6|20|plain|0|0|0||D7|0|0|0|15@4/10@10";
        HoleDesign.Record[] Read(params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?"4|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        void Reject(Action run,string reason){
            try{run();assert(false,"accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20"),"H20 for "+reason);}
        }
        foreach(bool back in new[]{false,true}){
            var entry=back?row.Replace("front","back"):row;
            var design=Read(entry).Single();
            var p=design.Site.Profile;
            assert(p.Type==HoleProfile.Shape.Stepped && p.Through && p.Rear==back &&
                p.Walls.Select(w=>w.A).SequenceEqual(new double[]{15,10,6}) &&
                p.Walls.Select(w=>w.Start).SequenceEqual(new double[]{0,4,10}) &&
                p.Walls.Select(w=>w.End).SequenceEqual(new double[]{4,10,20}),"H07 cumulative shoulders "+back);
            var extra=Read(entry.Replace("15@4","17.5@2.25/15@4")).Single().Site.Profile;
            assert(extra.Walls.Length==4 && extra.Walls[0].A==17.5 && extra.Walls[1].Start==2.25,
                "more than two shoulders "+back);
            foreach(var mismatch in new[]{entry.Replace("10@10","11@10"),entry.Replace("10@10","10@11"),
                entry.Replace("15@4/","15@4/13@6/"),back?row:row.Replace("front","back")})
                Reject(()=>HoleDesign.Group(new[]{Read(mismatch).Single().Site},new[]{design},"Plate","R1"),
                    "changed shoulder or face");
        }
        foreach(var invalid in new[]{"","15@4","15@4/10","15@4/10@10@11","15@4/10@10/","10@10/15@4",
            "15@4/15@10","15@4/16@10","15@4/6@10","15@4/5@10","15@0/10@10","15@4/10@4","15@4/10@3",
            "15@4/10@20","15@4/10@21","15@4/10@10.0000001","15@4/10@NaN","15@4/ 10@10","15@4/-"})
            Reject(()=>Read(row.Replace("15@4/10@10",invalid)),invalid);
        foreach(var invalid in new[]{row.Replace("|15@4/10@10",""),row.Replace("through|6|20","blind|6|18"),
            row.Replace("through|6|20","through|6|18"),row.Replace("plain|0|0|0|","pin|6|0|0|H7"),
            row.Replace("plain|0|0|0|","thread|8|1|20|6H"),row.Replace("D7|0|0|0","D7|118|0|0"),
            row.Replace("D7|0|0|0","D7|0|14|90"),row.Replace("D7|0|0|0","D7|0|14|0")})
            Reject(()=>Read(invalid),"invalid step semantics");
        var mixed=Read(row,"H06|45|45|20|back|through|7|20|plain|0|0|0||D6|0|14|90|-",
            "H11|75|15|20|front|blind|8.5|16|thread|10|1.5|12|6H|D3|118|0|0|-",
            "H01|15|75|20|front|through|8|20|plain|0|0|0||D1|0|0|0|-");
        assert(mixed.Length==4 && mixed[1].Site.Profile.Type==HoleProfile.Shape.Countersink &&
            mixed[1].Site.Profile.Rear && mixed[2].Site.Profile.TipAngle>0 && mixed[3].Site.Profile.Through,
            "mixed v4 schedule preserves v3 structures");
    }
}
