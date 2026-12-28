using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class TaperScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string row="H08|105|45|20|front|through|8|20|plain|0|0|0||D8|0|0|0|-|10@10";
        HoleDesign.Record[] Read(params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?"5|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        void Reject(Action run,string reason){
            try{run();assert(false,"accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20"),"H20 for "+reason);}
        }
        foreach(bool back in new[]{false,true}){
            var entry=back?row.Replace("front","back"):row;
            var design=Read(entry).Single();
            var p=design.Site.Profile;
            var wall=p.Walls.Single();
            assert(p.Type==HoleProfile.Shape.Taper && p.Through && p.Rear==back && p.Taper==.1 &&
                wall.A==10 && wall.B==8 && wall.Start==0 && wall.End==20,"H08 continuous taper "+back);
            var fractional=Read(entry.Replace("10@10","9.6@12.5")).Single().Site.Profile;
            assert(fractional.Rear==back && Math.Abs(fractional.Taper-.08)<1e-12,"decimal taper "+back);
            foreach(var mismatch in new[]{entry.Replace("10@10","12@5"),entry.Replace("|8|20","|6|20").Replace("10@10","10@5"),
                back?row:row.Replace("front","back"),entry.Replace("0|0|0|-|10@10","0|10|90|-|-")})
                Reject(()=>HoleDesign.Group(new[]{Read(mismatch).Single().Site},new[]{design},"Plate","R1"),
                    "changed diameters, direction or transition");
        }
        foreach(var bad in new[]{"","10","10@","@10","10@@10","10@10/8@20","10@1:10","10@ 10","10@0","10@-10",
            "10@NaN","10@1e1","10@10.0000001","10@10.000001","8@10","6@10","10@20","10.000001@10","10@9.999999",
            "100000000000000000000000000000@1"})
            Reject(()=>Read(row.Replace("10@10",bad)),"bad taper "+bad);
        foreach(var bad in new[]{row.Replace("|10@10",""),row+"|-",row.Replace("through|8|20","blind|8|18"),
            row.Replace("through|8|20","through|8|18"),row.Replace("plain|0|0|0|","pin|8|0|0|H7"),
            row.Replace("plain|0|0|0|","thread|10|1|20|6H"),row.Replace("D8|0|0|0","D8|118|0|0"),
            row.Replace("D8|0|0|0","D8|0|14|90"),row.Replace("|-|","|15@4/10@10|"),row.Replace("D8","")})
            Reject(()=>Read(bad),"bad taper semantics");
        var mixed=Read(row,"H07|75|45|20|front|through|6|20|plain|0|0|0||D7|0|0|0|15@4/10@10|-",
            "H06|45|45|20|back|through|7|20|plain|0|0|0||D6|0|14|90|-|-",
            "H01|15|75|20|front|through|8|20|plain|0|0|0||D1|0|0|0|-|-");
        assert(mixed.Length==4 && mixed[1].Site.Profile.Type==HoleProfile.Shape.Stepped &&
            mixed[2].Site.Profile.Type==HoleProfile.Shape.Countersink && mixed[3].Site.Profile.Type==HoleProfile.Shape.Straight,
            "mixed v5 schedule preserves v4 structures");
    }
}
