using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Entry=SWOffline.Layout.HoleDesign.Entry;
using Record=SWOffline.Layout.HoleDesign.Record;
using Site=SWOffline.Layout.HoleDesign.Site;
using Use=SWOffline.Layout.HoleDesign.Use;
using Section=SWOffline.Layout.HoleProfile.Section;

internal static class CompoundScheduleCases {
    internal static void Run(Action<bool,string> assert){
        const string chamfer="A|20|30|15|front|through|5|15|thread|6|1|14|6H|D1|0|7|90|-|-|-|-|RH|chamfer";
        const string protective="B|40|30|15|front|through|5|15|thread|6|1|10|6H|D1|0|0|0|-|-|-|10@5|LH|protective";
        const string straight="C|60|30|15|front|through|5|15|thread|6|1|15|6H|D1|0|0|0|-|-|-|-|RH|-";
        Record[] Read(int version,params string[] rows)=>HoleSchedule.Read(
            key=>key=="SWP_Holes"?version+"|Plate|R1|"+rows.Length:rows[int.Parse(key.Substring("SWP_Hole_".Length))-1],
            "Plate",rows.Length);
        string Set(string row,int column,string value){
            var fields=row.Split('|');
            fields[column-1]=value;
            return String.Join("|",fields);
        }
        void Reject(Action run,string reason){
            try{run();throw new Exception("accepted "+reason);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20 "),"H20 for "+reason);}
        }
        foreach(string row in new[]{chamfer,protective,straight})
        foreach(string placeholder in new[]{"-","/","…"})
            Reject(()=>Read(9,Set(row,14,placeholder)),"unidentified thread record");
        Reject(()=>HoleSchedule.Read(k=>k=="SWP_Holes"?"9|Plate|-|1":straight,"Plate",1),
            "missing design revision");
        foreach(bool rear in new[]{false,true})
        foreach(bool cone in new[]{false,true}){
            string row=Set(cone?chamfer:protective,5,rear?"back":"front");
            var r=Read(9,row).Single();
            var p=r.Site.Profile;
            double outer=cone?7:10,height=cone?1:5;
            assert(r.Purpose==Use.Thread && r.EntryKind==(cone?Entry.Chamfer:Entry.Protective) &&
                p.Type==(cone?HoleProfile.Shape.Countersink:HoleProfile.Shape.Counterbore) &&
                p.Through && p.Rear==rear && r.LeftHand==!cone && r.Nominal==6 && r.Pitch==1 &&
                r.ThreadDepth==15-height && p.Walls[0].A==outer && p.Walls[1].A==5 &&
                Math.Abs(p.Walls[1].Start-height)<1e-9 && Math.Abs(p.EntryAngle-(cone?90:0))<1e-7,
                "TC-TAP-04 M6 entry, machining face and full lower wall");
            Site Measured(double depth,double rim,double pilot){
                var sections=rear
                    ?new[]{new Section(0,15-depth,pilot,pilot),new Section(15-depth,15,cone?pilot:rim,rim)}
                    :new[]{new Section(0,depth,rim,cone?pilot:rim),new Section(depth,15,pilot,pilot)};
                return new Site(r.Site.Id,r.Site.X,r.Site.Y,new HoleProfile(15,sections));
            }
            Site[][] Match(Site actual,Record design)=>HoleDesign.Group(new[]{actual},new[]{design},"Plate","R1");
            var measured=Measured(height,outer,5);
            assert(Match(measured,r).Single().Single()==measured,"bind to measured compound wall");
            Reject(()=>Match(measured,Read(9,Set(row,5,rear?"front":"back")).Single()),"wrong machining face");
            Reject(()=>Match(Measured(height+.01,outer,5),r),"changed cone angle or recess depth");
            Reject(()=>Match(Measured(height,outer+.000001,5),r),"changed entry rim");
            Reject(()=>Match(Measured(height,outer,5.000001),r),"changed pilot");
            foreach(var entry in new[]{Entry.None,cone?Entry.Protective:Entry.Chamfer,(Entry)9})
                Reject(()=>Match(measured,new Record(r.Site,"Plate","R1",Use.Thread,"D1","6H",6,1,r.ThreadDepth,
                    r.LeftHand,entry)),"in-memory entry mismatch");
            Reject(()=>Match(measured,new Record(r.Site,"Plate","R1",Use.Plain,"D1",entryKind:r.EntryKind)),
                "in-memory nonthread entry");
            Reject(()=>Match(measured,new Record(r.Site,"Plate","R1",Use.Thread,"D1","6H",6,1,15,
                r.LeftHand,r.EntryKind)),"in-memory thread extends into entry");
            foreach(var bad in new[]{Set(row,23,"-"),Set(row,23,cone?"protective":"chamfer"),Set(row,23,""),
                Set(row,23,"Chamfer"),Set(row,22,"-"),Set(row,14,""),Set(row,14,"-"),Set(row,13,""),
                Set(row,7,"6"),Set(row,10,"5"),Set(row,10,cone?"7":"10"),Set(row,11,"0"),
                Set(row,12,cone?"13.999999":"9.999999"),Set(row,12,cone?"14.000001":"10.000001"),
                Set(row,12,"15"),Set(row,8,"14"),Set(Set(row,6,"blind"),8,"14"),Set(row,5,"side"),
                Set(row,15,"118"),Set(row,18,"12@2/8@4"),Set(row,19,"8@5"),Set(row,20,"10@2@90"),
                Set(row,cone?21:16,cone?"10@5":"7"),Set(row,cone?17:21,cone?"0":"10@5/7@6"),
                Set(row,cone?16:21,cone?"5.5":"5.5@5"),Set(row,cone?16:21,cone?"0":"-")})
                Reject(()=>Read(9,bad),"invalid compound record "+bad);
            var plain=row.Replace(cone?"thread|6|1|14|6H":"thread|6|1|10|6H","plain|0|0|0|");
            plain=Set(plain,22,"-");
            Reject(()=>Read(9,plain),"plain entry");
            Reject(()=>Read(9,plain.Replace("plain|0|0|0||","pin|5|0|0|H7|")),"pin entry");
            assert(Read(9,Set(plain,23,"-")).Single().EntryKind==Entry.None,"no thread inferred from profile");
            string legacy=row.Substring(0,row.LastIndexOf('|'));
            Reject(()=>Read(9,legacy),"missing v9 entry");
            Reject(()=>Read(8,Set(legacy,12,"15")),"implicit compound thread in v8");
        }
        var angled=Read(9,Set(Set(chamfer,17,"120"),12,"14.422650")).Single();
        var rounded=new Site("A",20,30,new HoleProfile(15,new[]{
            new Section(0,.577350,7,5),new Section(.577350,15,5,5)}));
        assert(HoleDesign.Group(new[]{rounded},new[]{angled},"Plate","R1").Single().Single()==rounded,
            "six-place cone junction follows declared angle");
        var mixed=Read(9,chamfer,protective,straight,chamfer.Replace("A|20","D|80"),
            chamfer.Replace("A|20","E|100").Replace("RH","LH"),chamfer.Replace("A|20","F|120").Replace("front","back"));
        var sites=mixed.Select(r=>r.Site).ToArray();
        var groups=HoleDesign.Group(sites,mixed.Reverse().ToArray(),"Plate","R1");
        assert(groups.Length==5 && groups.Single(g=>g.Length==2).Select(s=>s.Id).SequenceEqual(new[]{"A","D"}),
            "count by entry, hand and face");
        Reject(()=>HoleDesign.Group(sites.Skip(1).ToArray(),mixed,"Plate","R1"),"extra entry");
        Reject(()=>HoleDesign.Group(sites,mixed.Skip(1).ToArray(),"Plate","R1"),"missing entry");
        Reject(()=>Read(9,chamfer,Set(protective,2,"20")),"coaxial ambiguity");
        Reject(()=>Read(9,chamfer,Set(protective,1,"A")),"duplicate rim");
        Reject(()=>HoleSchedule.Read(k=>"9|Plate|R1|2","Plate",1),"wrong count");
        Reject(()=>Read(9,Set(straight,12,"14")),"short straight through tap");
        foreach(string role in new[]{"chamfer","protective"})Reject(()=>Read(9,Set(straight,23,role)),"missing entry shape");
        foreach(int version in Enumerable.Range(1,8).Append(10))Reject(()=>Read(version,chamfer),"wrong version "+version);
        Reject(()=>Read(9,chamfer+"|-"),"extra field");
    }
}
