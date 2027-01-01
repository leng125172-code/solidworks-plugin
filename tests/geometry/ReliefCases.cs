using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class ReliefCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string name){
            try{action();}
            catch(InvalidDataException){assert(true,name);return;}
            assert(false,name);
        }
        // G09 STEP in tests/check_corner_step.py with origin moved to (0,-20,0).
        const double volume=31791.769983530754;
        const string record="V1|A|R3|RELIEF|+Z|66,40,16,13,8,40,24,3,10";
        var p=new ReliefProfile(66,40,16,13,8,40,24,3,10,volume);
        p.Bind("A",record);
        assert(Math.Abs(p.Area-1044.8230016469242)<1e-7,"G09 measured floor area");
        var lines=new Edge[]{
            new(new(16,8),new(50,8)),new(new(16,32),new(50,32)),
            new(new(13,11),new(13,29)),new(new(53,11),new(53,29))};
        assert(p.Rims.Length==8 && lines.All(line=>p.Rims.Take(4).Count(e=>e.Same(line))==1),
            "G09 four straight walls");
        foreach(int x in new[]{13,53})foreach(int y in new[]{8,32}){
            var c=new Point(x,y);
            int sx=Math.Sign(x-33),sy=Math.Sign(y-20);
            var a=new Point(x-3*sx,y);
            var b=new Point(x,y-3*sy);
            var mid=c+new Point(sx,sy)*(3/Math.Sqrt(2));
            var full=new Edge(a,b,c,1.5*Math.PI,mid);
            assert(p.Rims.Skip(4).Count(e=>e.Same(full))==1,"G09 outward three-quarter relief");
            var major=new Edge(a,b,c,0,mid);
            assert(SlotFragments.Join(new[]{major},true).Same(full),"unsplit G09 relief");
            Reject(()=>SlotFragments.Join(new[]{major}),"ordinary slots reject reliefs");
            var seam=new Point(x+3*sx,y);
            var half=new Edge(a,seam,c,0,new Point(x,y+3*sy));
            var tail=new Edge(b,seam,c,0,c+new Point(sx,-sy)*(3/Math.Sqrt(2)));
            assert(SlotFragments.Join(new[]{tail,half},true).Same(full),"reversed STEP seam fragments");
            Reject(()=>SlotFragments.Join(new[]{half},true),"missing relief quarter");
            Reject(()=>SlotFragments.Join(new[]{tail},true),"missing relief half");
            Reject(()=>SlotFragments.Join(new[]{half,tail,half},true),"duplicated relief arc");
            Reject(()=>SlotFragments.Join(new[]{new Edge(a,b,c,0,c-(mid-c))},true),"inward fillet");
        }
        foreach(var bad in new[]{null,"",record.Replace("R3",""),record.Replace("R3","-"),record.Replace("RELIEF","OIL"),
            record.Replace("+Z","-Z"),record.Replace("V1","V2"),record.Replace("3,10","3,6"),
            record.Replace("40,24","46,30"),record.Replace("13,8","13,32"),record+",1"})
            Reject(()=>p.Bind("A",bad),"invalid relief design record");
        Reject(()=>p.Bind("B",record),"different configuration");
        Reject(()=>new ReliefProfile(66,40,16,13,8,40,24,3,10,volume+.1),"wrong volume");
        Reject(()=>new ReliefProfile(66,40,16,13,8,40,24,3,10,double.NaN),"missing volume");
        Reject(()=>new ReliefProfile(66,40,16,3,8,40,24,3,10,volume),"touching left edge");
        Reject(()=>new ReliefProfile(66,40,16,13,13,40,24,3,10,volume),"touching top edge");
        Reject(()=>new ReliefProfile(66,40,16,13,8,40,24,3,16,66*40*16-16*p.Area),"through cut");
        var shifted=new ReliefProfile(66,40,16,14,8,40,24,3,10,volume);
        Reject(()=>shifted.Bind("A",record),"stale record at equal volume");
        shifted.Bind("A",record.Replace("13,8","14,8"));
        var points=new Point[]{new(0,0),new(66,0),new(66,16),new(53,16),
            new(53,6),new(13,6),new(13,16),new(0,16)};
        var edges=Enumerable.Range(0,8).Select(i=>new Edge(points[i],points[(i+1)%8])).ToArray();
        var shuffled=new[]{4,3,7,6,1,5,0,2}.Select(i=>new Edge(edges[i].B,edges[i].A)).ToArray();
        var ids=p.Match(656,shuffled);
        assert(ids.Length==8 && ids.Distinct().Count()==8 && ids.Select((j,k)=>shuffled[j].Same(edges[k])).All(v=>v),"G09 section edge references");
        Reject(()=>shifted.Match(656,edges),"equal-area section shifted");
        Reject(()=>p.Match(599.4314575050762,edges),"section through relief arc");
        Reject(()=>p.Match(656,edges.Skip(1).ToArray()),"missing section edge");
        edges[6]=edges[2];
        Reject(()=>p.Match(656,edges),"duplicate section edge");
    }
}
