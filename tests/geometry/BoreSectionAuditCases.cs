using System;
using System.IO;
using System.Globalization;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class BoreSectionAuditCases {
    internal static void Run(Action<bool,string> assert){
        string PathOf(string name)=>Path.Combine(AppContext.BaseDirectory,name);
        var lines=File.ReadAllLines(PathOf("H13.properties"));
        var stamp=String.Join("\n",lines.OrderBy(s=>s.Split('=')[0],StringComparer.Ordinal));
        var props=lines.ToDictionary(s=>s.Split('=')[0],s=>s.Split('=')[1]);
        var records=HoleSchedule.Read(k=>props[k],"Plate",12);
        var walls=File.ReadLines(PathOf("sections.csv")).Skip(1)
            .Select(row=>row.Split(',').Select(n=>double.Parse(n,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        AxialProfiles[] Read(double[][] input)=>AxialProfiles.Classify(20,0,input.Select(a=>
            new Wall(new Ring(a[0],a[1],20-a[2],a[4]),new Ring(a[0],a[1],20-a[3],a[5]))));
        var scheduled=Read(walls).Select(axis=>{
            var b=ForCallout(axis,true);
            b.Size=new Spec(b.Size,records.Single(r=>r.Site.X==b.X && r.Site.Y==b.Y));
            return b;
        }).ToArray();
        var measured=Read(walls.Reverse().ToArray()).Reverse().ToArray();
        var rows=BoreSectionAudit.Check(measured,scheduled,stamp,"Plate",20);
        assert(rows.Length==12 && rows.Sum(r=>r.Segments.Length)==walls.Length &&
            rows.Count(r=>r.Through)==8,"H31 re-read all measured segments in design order");
        assert(rows[3].Face==Side.Front && rows[4].Face==Side.Rear &&
            rows[4].Segments[0].Start==0 && rows[4].Segments[0].End==5 &&
            rows[4].Segments[0].A==13 && rows[4].Segments[1].A==7 &&
            rows[4].Remaining==0,"H31 same counterbore measured from opposite faces");
        assert(rows[1].Remaining==8 && Math.Abs(rows[2].Remaining-5.596558)<1e-9 &&
            rows[2].Segments.Last().B==0,"H31 flat and conical bottoms differ");
        assert(rows[6].Segments.Select(s=>s.End).SequenceEqual(new double[]{4,10,20}) &&
            rows[7].Segments.Single().B==8,"H31 all step endpoints and taper exit");
        assert(rows[10].Id=="H11" && rows[10].Segments[0].End==16 &&
            Math.Abs(rows[10].Remaining-1.446342)<1e-9,"H31 material from drill apex, not effective thread depth");
        assert(rows[11].Segments.Length==4 && rows[11].Segments[1].End==7 &&
            Math.Abs(rows[11].Remaining-3.596558)<1e-9,"H31 shoulder, inner wall and tip");

        var rear=Read(walls.Select(a=>a[3]==20 && a[2]==0 && a[4]==a[5] || a[0]==15 && a[1]==45
            ?a:new[]{a[0],a[1],20-a[3],20-a[2],a[5],a[4]}).ToArray());
        var rearStamp=stamp.Replace("front|blind","back|blind");
        foreach(int n in new[]{4,6,7,8})
            rearStamp=rearStamp.Replace(lines[n],lines[n].Replace("front|through","back|through"));
        var rearRecords=HoleSchedule.Read(k=>rearStamp.Split('\n').Single(line=>
            line.StartsWith(k+"=",StringComparison.Ordinal)).Split('=')[1],"Plate",12);
        var rearBound=rear.Select(a=>{
            var b=ForCallout(a,true);
            b.Size=new Spec(b.Size,rearRecords.Single(r=>r.Site.X==b.X && r.Site.Y==b.Y));
            return b;
        }).ToArray();
        var reflected=BoreSectionAudit.Check(rear,rearBound,rearStamp,"Plate",20);
        assert(reflected.Select((r,i)=>r.Face==(rows[i].Face==Side.Both?Side.Both:Side.Rear) &&
            r.Segments.Length==rows[i].Segments.Length &&
            Math.Abs(r.Remaining-rows[i].Remaining)<1e-9).All(x=>x),"H31 rear cuts keep web and segments");

        void Reject(string name,AxialProfiles[] axes=null,BoreGeometry[] bound=null,string design=null,
                    double thickness=20,string config="Plate"){
            bool blocked=false;
            try{BoreSectionAudit.Check(axes??measured,bound??scheduled,design??stamp,config,thickness);}
            catch(InvalidDataException e){blocked=e.Message.StartsWith("H31 ");}
            assert(blocked,"H31 reject "+name);
        }
        // Only the hand has changed. A previously bound callout must no
        // longer pass, even if its nominal, pitch and pilot still agree.
        string v8=String.Join("\n",stamp.Split('\n').Select(line=>line.StartsWith("SWP_Holes=")?
            line.Replace("=7|","=8|"):line+(line.Contains("|thread|")?"|RH":"|-")));
        assert(BoreSectionAudit.Check(measured,scheduled,v8,"Plate",20).Length==12,"H31 explicit RH matches");
        foreach(var id in new[]{"H10","H11"}){
            string switched=String.Join("\n",v8.Split('\n').Select(line=>line.Contains("="+id+"|")?
                line.Replace("|RH","|LH"):line));
            Reject("changed hand "+id,design:switched);
            var updated=HoleSchedule.Read(k=>switched.Split('\n').Single(line=>
                line.StartsWith(k+"=",StringComparison.Ordinal)).Split('=')[1],"Plate",12);
            var handBores=measured.Select(a=>{
                var b=ForCallout(a,true);
                b.Size=new Spec(b.Size,updated.Single(r=>r.Site.X==b.X && r.Site.Y==b.Y));
                return b;
            }).ToArray();
            assert(BoreSectionAudit.Check(measured,handBores,switched,"Plate",20).Length==12,"H31 LH handBores "+id);
            Reject("stale LH "+id,bound:handBores,design:v8);
        }
        // Keep the same mouth, pilot and outside stock. A stale middle
        // shoulder must be detected even without a drawing section.
        var singleWalls=walls.Where(a=>a[0]==75 && a[1]==45).ToArray();
        var singleStamp="SWP_Hole_1="+props["SWP_Hole_7"]+"\nSWP_Holes=7|Plate|R1|1";
        var singleBound=scheduled.Where(b=>b.X==75 && b.Y==45).ToArray();
        var singleAxes=Read(singleWalls);
        var step=BoreSectionAudit.Check(singleAxes,singleBound,singleStamp,"Plate",20).Single();
        assert(step.Id=="H07" && step.Face==Side.Front && step.Through &&
            step.Segments.Select(s=>(s.A,s.End)).SequenceEqual(new[]{(15d,4d),(10d,10d),(6d,20d)}),
            "H07 full independent profile without section");
        var shifted=singleWalls.Select(a=>(double[])a.Clone()).ToArray();
        shifted.Single(a=>a[3]==10)[3]=9;
        shifted.Single(a=>a[2]==10)[2]=9;
        var movedAxes=Read(shifted);
        var newStamp=singleStamp.Replace("10@10","10@9");
        Reject("stale inner shoulder",movedAxes,singleBound,singleStamp);
        Reject("old leader after design and geometry edit",movedAxes,singleBound,newStamp);
        Reject("wrong processing face",singleAxes,singleBound,singleStamp.Replace("|front|","|back|"));
        Reject("missing decision",singleAxes,singleBound,singleStamp.Replace("|D07|","||"));
        var revised=HoleSchedule.Read(key=>key=="SWP_Holes"?"7|Plate|R1|1":
            props["SWP_Hole_7"].Replace("10@10","10@9"),"Plate",1).Single();
        var fresh=ForCallout(movedAxes.Single(),true);
        fresh.Size=new Spec(fresh.Size,revised);
        assert(BoreSectionAudit.Check(movedAxes,new[]{fresh},newStamp,"Plate",20).Single().Segments[1].End==9,
            "H07 updated geometry, design and bound leader agree");
        Reject("missing axes",measured.Skip(1).ToArray());
        Reject("duplicate axes",measured.Skip(1).Append(measured[1]).ToArray());
        Reject("missing binding",bound:scheduled.Skip(1).ToArray());
        Reject("duplicate binding",bound:scheduled.Skip(1).Append(scheduled[2]).ToArray());
        Reject("unbound geometry",bound:measured.Select(a=>ForCallout(a,true)).ToArray());
        Reject("wrong configuration",config:"Changed");
        Reject("stock",thickness:20.001);
        Reject("invalid stock",thickness:double.NaN);
        Reject("missing design",design:"");
        Reject("duplicate fields",design:stamp+"\n"+lines[1]);
        Reject("missing site",design:stamp.Replace("SWP_Hole_3=","Unknown="));
        Reject("same mouth, opposite direction",design:stamp.Replace("|back|through|","|front|through|"));
        Reject("thread class drift",design:stamp.Replace("|6H|D11","|5H|D11"));
        Reject("fit drift",design:stamp.Replace("|H7|","|H8|"));
        Reject("missing basis",design:stamp.Replace("|D08|","||"));
        Reject("changed basis",design:stamp.Replace("|D08|","|D01|"));
        Reject("stale thread depth",design:stamp.Replace("|12|6H|","|13|6H|"));
        Reject("altered step",design:stamp.Replace("15@4/10@10","15@4/10@9"));
        Reject("wrong blind floor",design:stamp.Replace("|10|12|plain","|10|11|plain"));
        Reject("lost drill angle",design:stamp.Replace("|D03|118","|D03|0"));
        Reject("new shoulder angle",design:stamp.Replace("14@4@90","14@4@91"));
        Reject("incorrect taper",design:stamp.Replace("|10@10|-|-","|10@11|-|-"));
        Reject("front schedule for reversed stock",axes:rear,bound:rearBound);
        // An unchanged schedule and an apparently matching rim do not prove
        // the internal material or that previously bound dimensions are current.
        var moved=walls.Select(a=>(double[])a.Clone()).ToArray();
        moved.Single(a=>a[0]==75 && a[1]==15 && a[5]==0)[3]+=.01;
        Reject("moved drill apex",Read(moved));
        var changed=Read(walls).Select(axis=>{
            var b=ForCallout(axis,true);
            b.Size=new Spec(b.Size,records.Single(r=>r.Site.X==b.X && r.Site.Y==b.Y));
            return b;
        }).ToArray();
        changed[6].Size.Steps[1]=new HoleProfile.Section(4,10,9,9);
        Reject("stale bound inner diameter",bound:changed);
        // Tamper with a normalized section and its design, leaving the
        // original solid ring integral as an independent witness.
        var stale=Read(walls);
        stale[0].Profile.Walls[0]=new HoleProfile.Section(0,20,9,9);
        var altered=stamp.Replace("H01|15|75|20|front|through|8","H01|15|75|20|front|through|9");
        var rebound=scheduled.ToArray();
        rebound[0]=ForCallout(stale[0],true);
        rebound[0].Size=new Spec(rebound[0].Size,records[0]);
        Reject("stale material integral",axes:stale,bound:rebound,design:altered);
    }
}
