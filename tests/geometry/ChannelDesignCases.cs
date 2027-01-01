using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.ChannelProfile;

internal static class ChannelDesignCases {
    internal static void Run(Action<bool,string> assert){
        var data=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"channel-profiles.csv"))
            .Skip(1).Select(line=>line.Split(',')).ToLookup(row=>row[0]);
        ChannelProfile Load(string key){
            double D(string text)=>double.Parse(text,CultureInfo.InvariantCulture);
            XYZ P(string[] r,int i)=>new XYZ(D(r[i]),D(r[i+1]),D(r[i+2]));
            var rows=data[key].Reverse().ToArray();
            return new ChannelProfile(P(rows[0],2),P(rows[0],5),
                rows.Select(r=>new Mouth("XYZ".IndexOf(r[9],StringComparison.Ordinal),P(r,10),D(r[13]))),
                D(rows[0][8]));
        }
        void Reject(ChannelProfile profile,string record,string label){
            try{ChannelDesign.Verify(profile,"Plate",record);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("C46 ",StringComparison.Ordinal),label);return;}
            assert(false,"accepted "+label);
        }
        const string head="1|Plate|R1|D1|plain-through|";
        const string deep=head+"X+,66,0,8,4,66";
        const string cross=deep+"|Y+,33,20,8,6,40";
        var x=Load("deep");var xy=Load("cross");
        foreach(var key in new[]{"P05","P06"}){
            var property=File.ReadLines(Path.Combine(AppContext.BaseDirectory,key+".properties")).Single().Split('=');
            assert(property.Length==2 && property[0]=="SWP_Channel" &&
                ChannelDesign.Verify(key=="P05"?x:xy,"Plate",property[1]).Contains(key=="P05"?"D1":"D2"),
                key+" example property against measured model");
        }
        var summary=ChannelDesign.Verify(x,"Plate",deep);
        assert(new[]{"X+","Plate","R1","D1","Ø4","66"}.All(s=>summary.Contains(s)),"P05 entry and authority");
        assert(ChannelDesign.Verify(xy,"Plate",cross,out var high).Contains("Y+") &&
            high[0].Center.X==66 && high[1].Center.Y==20,"P06 explicit high face");
        assert(ChannelDesign.Verify(xy,"Plate",head+"X-,0,0,8,4,66|Y-,33,-20,8,6,40",out var low).Contains("Y-") &&
            low[0].Center.X==0 && low[1].Center.Y==-20,
            "P06 opposite signed faces with same geometry");
        ChannelDesign.Verify(xy,"Plate",head+"X-,0,0,8,4,66|Y+,33,20,8,6,40",out var mixed);
        assert(mixed[0].Center.X==0 && mixed[1].Center.Y==20,"independent entrance on each axis");
        assert(ChannelDesign.Verify(Load("reversed"),"Plate",
            head+"X-,-91.25,36.5,-11.75,4,66|Y+,-58.25,56.5,-11.75,6,40").Contains("X-"),"model coordinates");
        assert(ChannelDesign.Verify(Load("equal"),"Plate",cross.Replace(",6,40",",4,40")).Contains("Y+"),
            "equal diameter channels remain distinct");
        Reject(null,cross,"missing profile");
        Reject(Load("xz"),cross,"unsupported XZ crossing");
        Reject(Load("yz"),cross,"unsupported YZ crossing");
        Reject(x,cross,"extra specification");
        Reject(xy,deep,"missing specification");
        Reject(Load("reversed"),cross,"stale model coordinates");
        foreach(var invalid in new[]{null,"",deep+"\n",deep.Replace("1|Plate","2|Plate"),deep.Replace("Plate","plate"),
            deep.Replace("R1",""),deep.Replace("D1","-"),deep.Replace("plain-through","thread"),
            deep.Replace("plain-through","fit"),deep.Replace("X+","X-"),deep.Replace("X+","X"),
            deep.Replace("X+","Y+"),deep.Replace(",0,",",1,"),deep.Replace(",8,",",8.1,"),
            deep.Replace(",4,",",5,"),deep.Replace(",4,",",4e0,"),deep.Replace(",4,",",4.0000001,"),
            deep.Replace(",4,",",NaN,"),deep+"0",deep+"|"})
            Reject(x,invalid,"P05 malformed or inconsistent record "+invalid);
        Reject(xy,cross.Replace("Y+","X+"),"duplicate axis");
        Reject(xy,cross.Replace("Y+","Y-"),"wrong Y entry face");
    }
}
