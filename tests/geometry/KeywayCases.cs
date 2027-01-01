using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class KeywayCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string name){
            try{action();}
            catch(InvalidDataException e) when(e.Message.StartsWith("J20 ",StringComparison.Ordinal)){
                assert(true,name);return;
            }
            assert(false,name);
        }
        // STEP readback in tests/check_keyway_step.py, including curved end intersections.
        const double volume=51782.07947620776;
        const string record="V1|A|R3|KEY|+Z|66,32,11,44,8,4";
        var key=new KeywayProfile(66,32,15,51,8,4,volume);
        key.Bind("A",record);
        assert(key.Start==11 && key.End==55 && key.Total==44 && key.Floor==12 &&
            key.Width==8 && key.Depth==4 && Math.Abs(key.SideHeight-3.49193338483)<1e-9 &&
            key.Area==1936,"key depth from crown, not chord");
        foreach(var bad in new[]{null,"",record.Replace("V1","V2"),record.Replace("R3",""),record.Replace("R3","-"),
            record.Replace("KEY","OIL"),record.Replace("+Z","-Z"),record.Replace("R3","R\n3"),
            record.Replace("11,44","15,36"),record.Replace("8,4","8,3.491933385"),record+",4"})
            Reject(()=>key.Bind("A",bad),"invalid keyway design record");
        Reject(()=>key.Bind("B",record),"other configuration");
        Reject(()=>new KeywayProfile(66,32,15,51,8,key.SideHeight,volume),"chord as crown");
        Reject(()=>new KeywayProfile(66,32,15,51,8,4,volume+.01),"wrong stock volume");
        Reject(()=>new KeywayProfile(66,32,15,51,8,4,double.NaN),"missing volume");
        Reject(()=>new KeywayProfile(66,32,4,40,8,4,volume),"left end opens");
        Reject(()=>new KeywayProfile(66,32,26,62,8,4,volume),"right end opens");
        Reject(()=>new KeywayProfile(66,32,15,51,8,.1,volume),"floor above chord");
        var shifted=new KeywayProfile(66,32,16,52,8,4,volume);
        Reject(()=>shifted.Bind("A",record),"same-volume shifted key with stale record");
        shifted.Bind("A",record.Replace(",11,",",12,"));
        var points=new Point[]{new(0,-16),new(66,-16),new(66,16),new(55,16),
            new(55,12),new(11,12),new(11,16),new(0,16)};
        var edges=Enumerable.Range(0,8).Select(i=>new Edge(points[i],points[(i+1)%8])).ToArray();
        for(int i=0;i<8;i++){
            var unordered=edges.Skip(i).Concat(edges.Take(i)).Reverse().Select(e=>new Edge(e.B,e.A)).ToArray();
            var indices=key.Match(1936,unordered);
            assert(indices.Distinct().Count()==8 && indices.Select((j,k)=>unordered[j].Same(edges[k])).All(b=>b),
                "axial section references after reordering");
        }
        Reject(()=>shifted.Match(1936,edges),"equal-area section shifted axially");
        Reject(()=>key.Match(1936.1,edges),"wrong material area");
        Reject(()=>key.Match(1936,edges.Skip(1).ToArray()),"missing edge");
        edges[6]=edges[2];
        Reject(()=>key.Match(1936,edges),"duplicate crown");
    }
}
