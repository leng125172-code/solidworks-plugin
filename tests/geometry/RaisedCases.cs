using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class RaisedCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string name){
            try{action();}
            catch(InvalidDataException){assert(true,name);return;}
            assert(false,name);
        }
        Edge[] Outline(params Point[] pts)=>Enumerable.Range(0,pts.Length)
            .Select(i=>new Edge(pts[i],pts[(i+1)%pts.Length])).ToArray();

        // FreeCAD common() at X=33 in examples/grooves/{step,rib,boss}.step.
        // The YZ datum is the lower left stock corner, Y=-20 and Z=0.
        const double bossVolume=47668.672105403166;
        const string stepRecord="V1|A|R3|STEP|+Z|66,40,16,0,20,20,12";
        const string ribRecord="V1|A|R3|RIB|+Z|66,40,16,0,18,4,14";
        const string bossRecord="V1|A|R3|BOSS|+Z|66,40,16,33,20,24,12";
        var step=new RaisedProfile("STEP",66,40,16,0,20,20,12,58080);
        var rib=new RaisedProfile("RIB",66,40,16,0,18,4,14,45936);
        var boss=new RaisedProfile("BOSS",66,40,16,33,20,24,12,bossVolume);
        void Pick(RaisedProfile p,int index,double y,double z){
            var yz=p.SectionMidpoint(index);
            assert(yz.X==y && yz.Y==z,"matched YZ witness "+p.Kind+"/"+index);
        }
        Pick(boss,1,40,8);Pick(boss,7,0,8);
        Pick(boss,0,20,0);Pick(boss,6,4,16);Pick(boss,4,20,28);
        Pick(rib,6,9,16);Pick(rib,3,22,23);Pick(step,1,40,14);
        Reject(()=>step.SectionMidpoint(6),"missing step edge");
        Reject(()=>boss.SectionMidpoint(-1),"negative witness");
        var stepEdges=Outline(new(0,0),new(40,0),new(40,28),new(20,28),new(20,16),new(0,16));
        var low=new RaisedProfile("STEP",66,40,16,0,0,20,12,58080);
        low.Bind("A",stepRecord.Replace(",20,20,",",0,20,"));
        assert(low.Match(880,Outline(new(0,0),new(40,0),new(40,16),new(20,16),new(20,28),new(0,28))).Length==6,"low step");
        Reject(()=>low.Match(880,stepEdges),"opposite end step");
        var ribEdges=Outline(new(0,0),new(40,0),new(40,16),new(22,16),new(22,30),
            new(18,30),new(18,16),new(0,16));
        var bossEdges=Outline(new(0,0),new(40,0),new(40,16),new(32,16),new(32,28),
            new(8,28),new(8,16),new(0,16));
        void Check(RaisedProfile p,string record,double area,Edge[] edges){
            p.Bind("A",record);
            foreach(var bad in new[]{null,"",record.Replace("V1","V2"),record.Replace("R3",""),record.Replace("R3","-"),
                record.Replace("+Z","-Z"),record.Replace("R3","R\n3"),record.Replace("66,40","40,66"),
                record.Replace(",16,",",17,"),record+",1",record.Substring(0,record.LastIndexOf(','))})
                Reject(()=>p.Bind("A",bad),"invalid raised feature record");
            Reject(()=>p.Bind("B",record),"wrong raised feature configuration");
            for(int i=0;i<edges.Length;i++){
                var shuffled=edges.Skip(i).Concat(edges.Take(i)).Reverse()
                    .Select((e,j)=>j%2==0?new Edge(e.B,e.A):e).ToArray();
                var indices=p.Match(area,shuffled);
                assert(indices.Length==edges.Length && indices.Distinct().Count()==edges.Length &&
                    indices.Select((j,k)=>shuffled[j].Same(edges[k])).All(v=>v),
                    "raised section edge references after mixed reversal");
            }
            Reject(()=>p.Match(area+.1,edges),"section area mismatch");
            Reject(()=>p.Match(double.NaN,edges),"missing section area");
            Reject(()=>p.Match(area,edges.Skip(1).ToArray()),"missing base edge");
            var invalid=edges.ToArray();
            invalid[1]=invalid[0];
            Reject(()=>p.Match(area,invalid),"duplicate edge");
            invalid[1]=new Edge(edges[1].A,edges[1].B,default,Math.PI);
            Reject(()=>p.Match(area,invalid),"arc replacing straight edge");
        }
        Check(step,stepRecord,880,stepEdges);
        Check(rib,ribRecord,696,ribEdges);
        Check(boss,bossRecord,928,bossEdges);
        Reject(()=>step.Bind("A",stepRecord.Replace("STEP","RIB")),"incorrect feature meaning");
        Reject(()=>rib.Bind("A",ribRecord.Replace(",4,14",",4,30")),"overall height as rise");
        Reject(()=>boss.Bind("A",bossRecord.Replace(",24,",",12,")),"radius as diameter");
        // At X=39 FreeCAD measures a chord rather than the full diameter.
        var chord=Outline(new(0,0),new(40,0),new(40,16),new(30.392304845413264,16),
            new(30.392304845413264,28),new(9.607695154586732,28),new(9.607695154586732,16),new(0,16));
        Reject(()=>boss.Match(889.4153162899183,chord),"off-axis boss section");
        Reject(()=>boss.Match(928,chord),"chord with stale section area");
        var moved=new RaisedProfile("BOSS",66,40,16,34,20,24,12,bossVolume);
        Reject(()=>moved.Bind("A",bossRecord),"equal-volume axial shift");
        moved.Bind("A",bossRecord.Replace(",33,",",34,"));
        var offset=new RaisedProfile("RIB",66,40,16,0,19,4,14,45936);
        Reject(()=>offset.Bind("A",ribRecord),"stale rib position");
        Reject(()=>offset.Match(696,ribEdges),"equal-area shifted rib");
        Reject(()=>new RaisedProfile("STEP",66,40,16,0,18,20,12,58080),"interior rise as step");
        Reject(()=>new RaisedProfile("RIB",66,40,16,0,36,4,14,45936),"edge rise as rib");
        Reject(()=>new RaisedProfile("BOSS",66,40,16,11,20,24,12,bossVolume),"boss crosses left edge");
        Reject(()=>new RaisedProfile("BOSS",66,40,16,33,29,24,12,bossVolume),"boss crosses upper edge");
        Reject(()=>new RaisedProfile("BOSS",66,40,16,33,20,24,12,bossVolume+.1),"wrong boss volume");
        Reject(()=>new RaisedProfile("STEP",66,40,16,0,20,20,12,double.NaN),"missing step volume");
        Reject(()=>new RaisedProfile("RIB",66,40,16,0,18,4,14,45937),"wrong rib volume");
        Reject(()=>new RaisedProfile("OTHER",66,40,16,0,18,4,14,45936),"unverified feature");
    }
}
