using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class ThreadHandScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string tap="A|20|30|15|front|through|8.5|15|thread|10|1.5|15|6H|D01|0|0|0|-|-|-|-";
        const string plain="P|80|30|15|front|through|8|15|plain|0|0|0||D02|0|0|0|-|-|-|-";
        const string pin="Q|95|30|15|front|through|8|15|pin|8|0|0|H7|D03|0|0|0|-|-|-|-";
        HoleDesign.Record[] Read(int version,params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?version+"|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        void Reject(Action run,string reason){
            try{run();assert(false,"accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20 "),"H20 for "+reason);}
        }
        var mixed=Read(8,tap+"|LH",tap.Replace("A|20","B|40")+"|RH",
            tap.Replace("A|20","C|60")+"|LH",plain+"|-",pin+"|-");
        assert(mixed.Select(r=>r.LeftHand).SequenceEqual(new[]{true,false,true,false,false}),
            "TC-TAP-05 hand bound to each site");
        var groups=HoleDesign.Group(mixed.Select(r=>r.Site).ToArray(),mixed.Reverse().ToArray(),"Plate","R1");
        assert(groups.Length==4 && groups.Single(g=>g.Length==2).Select(s=>s.Id).SequenceEqual(new[]{"A","C"}) &&
            groups.Any(g=>g.Length==1 && g[0].Id=="B"),"TC-TAP-05 isolate RH and LH of identical size and basis");
        int version=0;
        foreach(int width in new[]{14,15,17,18,19,20,21}){
            version++;
            string legacy=String.Join("|",tap.Split('|').Take(width));
            assert(!Read(version,legacy).Single().LeftHand,"legacy hand v"+version);
            Reject(()=>Read(version,legacy+"|LH"),"extra hand field v"+version);
        }
        Reject(()=>Read(8,tap),"v8 missing hand");
        foreach(var hand in new[]{"","-","lh","LH "," LH","left","-LH","LH|RH"})
            Reject(()=>Read(8,tap+"|"+hand),"ambiguous thread hand "+hand);
        Reject(()=>Read(8,tap.Replace("8.5","20")+"|LH"),"impossible left-hand pilot");
        Reject(()=>Read(8,tap.Replace("D01","")+"|LH"),"missing left-hand basis");
        foreach(string row in new[]{plain,pin}){
            foreach(string hand in new[]{"","LH","RH"})
                Reject(()=>Read(8,row+"|"+hand),"nonthread hand "+hand);
            var r=Read(8,row+"|-").Single();
            var bad=new HoleDesign.Record(r.Site,"Plate","R1",r.Purpose,r.Basis,r.Tolerance,r.Nominal,leftHand:true);
            Reject(()=>HoleDesign.Group(new[]{r.Site},new[]{bad},"Plate","R1"),"in-memory left-hand "+r.Purpose);
        }
    }
}
