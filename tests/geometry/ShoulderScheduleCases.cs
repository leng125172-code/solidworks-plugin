using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Section=SWOffline.Layout.HoleProfile.Section;

internal static class ShoulderScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string row="H12|105|15|20|front|blind|8|14|plain|0|0|0||D12|118|0|0|-|-|14@4@90";
        HoleDesign.Record[] Read(params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?"6|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        void Reject(Action run,string reason){
            try{run();assert(false,"accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20"),"H20 for "+reason);}
        }
        foreach(bool rear in new[]{false,true}){
            var entry=rear?row.Replace("front","back"):row;
            var design=Read(entry).Single();
            var p=design.Site.Profile;
            assert(p.Type==HoleProfile.Shape.ConicalShoulder && !p.Through && p.Rear==rear &&
                Math.Abs(p.ShoulderAngle-90)<1e-9 && Math.Abs(p.TipAngle-118)<1e-9 &&
                p.Walls.Length==3 && p.Walls[0].End==4 && Math.Abs(p.Walls[1].End-7)<1e-9 &&
                p.Depth==14 && Math.Round(p.FullDepth,6)==16.403442 && Math.Round(p.Remaining,6)==3.596558,
                "H12 shoulder and tip "+rear);
            HoleDesign.Site Actual(double join,double land=4,double end=14,double apex=16.403442){
                var chain=new[]{new Section(0,land,14,14),new Section(land,join,14,8),
                    new Section(join,end,8,8),new Section(end,apex,8,0)};
                var actual=rear?chain.Reverse().Select(s=>new Section(20-s.End,20-s.Start,s.B,s.A)).ToArray():chain;
                return new HoleDesign.Site("H12",105,15,new HoleProfile(20,actual));
            }
            void Match(HoleDesign.Site site,HoleDesign.Record r)=>
                HoleDesign.Group(new[]{site},new[]{r},"Plate","R1");
            Match(Actual(7),design);
            var other=Read(entry.Replace("@90","@82")).Single();
            Match(Actual(Math.Round(other.Site.Profile.Walls[1].End,6)),other);
            assert(true,"six decimal CAD shoulder and tip "+rear);
            Reject(()=>Match(Actual(7.000002),design),"changed transition");
            Reject(()=>Match(Actual(7,4.000001),design),"changed entrance depth");
            Reject(()=>Match(Actual(7,4,14.000001),design),"changed straight depth");
            Reject(()=>Match(Actual(7,4,14,16.403445),design),"changed apex");
            Reject(()=>Match(Actual(7),other),"changed design shoulder");
            Reject(()=>Match(Actual(7),Read(entry.Replace("118","120")).Single()),"changed design tip");
            Reject(()=>Match(Actual(7),Read(rear?row:row.Replace("front","back")).Single()),"wrong face");
        }
        foreach(var field in new[]{"","14","14@4","14@4@90@118","14@@90","8@4@90","7@4@90","14@0@90",
            "14@-1@90","14@11@90","14@14@90","14@4@0","14@4@180","14@4@-1","14@4@5","14@4@90.0000001",
            "14@4@NaN","14@ 4@90","14@4@1e2"})
            Reject(()=>Read(row.Replace("14@4@90",field)),"bad shoulder "+field);
        foreach(var bad in new[]{row+"|-",row.Replace("|14@4@90",""),row.Replace("blind|8|14","through|8|20"),
            row.Replace("blind|8|14","blind|8|18"),row.Replace("118","0"),row.Replace("118","180"),
            row.Replace("118","-90"),row.Replace("plain|0|0|0|","pin|8|0|0|H7"),
            row.Replace("plain|0|0|0|","thread|10|1|10|6H"),row.Replace("118|0|0","118|14|90"),
            row.Replace("|-|-|","|15@4/10@10|-|"),row.Replace("|-|-|","|-|10@10|"),row.Replace("D12","")})
            Reject(()=>Read(bad),"invalid H12 semantics");
        var mixed=Read(row,"H08|105|45|20|front|through|8|20|plain|0|0|0||D8|0|0|0|-|10@10|-",
            "H03|75|75|20|front|blind|8|12|plain|0|0|0||D3|118|0|0|-|-|-");
        assert(mixed[1].Site.Profile.Type==HoleProfile.Shape.Taper &&
            mixed[2].Site.Profile.Type==HoleProfile.Shape.Straight,"H12 mixed v6 schedule");
    }
}
