using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.ChannelProfile;

static class ChannelCases {
    internal static void Run(Action<bool,string> assert){
        var cases=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"channel-profiles.csv"))
            .Skip(1).Select(line=>line.Split(',')).GroupBy(t=>t[0]).ToArray();
        assert(cases.Select(g=>g.Key).OrderBy(n=>n,StringComparer.Ordinal).SequenceEqual(
            "blind cross deep equal offset reversed separate tangent xz yz".Split(' ')),"channel set");
        var slices=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"channel-sections.csv"))
            .Skip(1).Select(line=>line.Split(',')).ToLookup(row=>row[0]);
        assert(slices.Count==6,"all section controls");
        foreach(var group in cases){
            var k=group.Key;
            var row=group.First();
            assert(group.All(r=>r.Length==14 && r.Take(9).SequenceEqual(row.Take(9))),k+" common solid");
            double D(string s)=>double.Parse(s,CultureInfo.InvariantCulture);
            XYZ P(string[] r,int j)=>new XYZ(D(r[j]),D(r[j+1]),D(r[j+2]));
            var lo=P(row,2);var hi=P(row,5);var vol=D(row[8]);
            var ends=group.Select(r=>new Mouth("XYZ".IndexOf(r[9],StringComparison.Ordinal),P(r,10),D(r[13]))).ToArray();
            void Reject(Mouth[] bad,double volume,string what){
                try{new ChannelProfile(lo,hi,bad,volume);}
                catch(InvalidDataException e){assert(e.Message.StartsWith("C31 ",StringComparison.Ordinal),what);return;}
                assert(false,k+" accepted "+what);
            }
            if(new[]{"blind","offset","tangent","separate"}.Contains(k)){
                assert(row[1]=="reject",k+" negative");
                Reject(ends,vol,k);
                continue;
            }
            bool single=k=="deep";
            assert(row[1]==(single?"single":"cross"),"expectation "+k);
            var result=new ChannelProfile(lo,hi,ends.Reverse(),vol);
            assert(result.Channels.Length==(single?1:2) && result.Intersection.HasValue!=single,k+" count");
            assert(result.Regions.Length==(single?2:4) && result.Regions.All(r=>r.U1>r.U0 && r.V1>r.V0),k+" section");
            if(k=="cross"){
                // Same native solid, R205. Only the precise reading satisfies
                // the original 0.005 mm³ bound against the integral.
                Reject(ends,40350.602556725586,"default precision R205");
                var measuredPart=new ChannelProfile(lo,hi,ends,40350.583221074005);
                assert(measuredPart.SolidVolume==40350.583221074005 &&
                    Math.Abs(66*40*16-measuredPart.RemovedVolume-40350.5822938821)<1e-6,
                    "accurate cross-channel volume R205");
            }
            var measured=slices[k].ToArray();
            assert(measured.Length==result.Regions.Length,k+" solid count");
            for(int i=0;i<measured.Length;i++){
                var region=result.Regions[i];
                var expected=measured[i];
                var dims=new[]{result.SectionOffset,region.U0,region.V0,region.U1,region.V1,region.Area};
                assert(expected.Length==8 && expected[1]=="XYZ"[result.U].ToString()+"XYZ"[result.V] &&
                    dims.Select((value,j)=>Math.Abs(value-D(expected[j+2]))<.00001).All(b=>b),k+" material "+i);
            }
            assert(result.Review().Contains(single?"单通道":"正交相交通道") &&
                result.Channels.All(p=>result.Review().Contains(p.EndView)),k+" passage view guidance");
            if(!single){
                var p=result.Intersection.Value;
                assert(Math.Abs(p.X-lo.X-33)<1e-5 && Math.Abs(p.Y-lo.Y-20)<1e-5 &&
                    Math.Abs(p.Z-lo.Z-8)<1e-5,k+" intersection");
                assert(result.SectionNormal==(k=="xz"?1:k=="yz"?0:2),k+" normal");
            }
            if(single || k=="cross" || k=="reversed"){
                var a=result.Channels[0];
                assert(a.Axis==0 && a.Diameter==4 && a.Length==66 && a.EndView=="侧视",k+" longitudinal");
                if(!single){
                    var b=result.Channels[1];
                    assert(b.Axis==1 && b.Diameter==6 && b.Length==40 && b.EndView=="俯视",k+" lateral");
                }
                assert(result.SectionOffset==(single?20:8) &&
                    result.Regions.Sum(r=>r.Area)==(single?792:2160),k+" section dimensions");
            }
            Reject(ends,vol+1,"volume");
            Reject(ends,double.NaN,"missing mass");
            Reject(ends.Skip(1).ToArray(),vol,"missing opening");
            Reject(ends.Concat(ends.Take(1)).ToArray(),vol,"duplicate");
            var a0=ends[0];
            foreach(double d in new[]{double.NaN,0,1+a0.Diameter}){
                var copy=ends.ToArray();
                copy[0]=new Mouth(a0.Axis,a0.Center,d);
                Reject(copy,vol,"diameter");
            }
        }
    }
}
