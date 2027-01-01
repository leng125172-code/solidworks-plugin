using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Wall=SWOffline.Layout.SealProfile.Wall;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class SealCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string reason){
            try{action();}
            catch(InvalidDataException e) when(e.Message.StartsWith("J10 ",StringComparison.Ordinal)){
                assert(true,reason);return;
            }
            assert(false,reason);
        }
        // Independent FreeCAD measurement from check_seal_step.py, in mm and mm³.
        const double volume=29141.413454698923;
        foreach(bool rear in new[]{false,true}){
            double mouth=rear?0:12, floor=rear?3:9, far=rear?12:0;
            double low=rear?0:9, high=rear?3:12;
            var walls=new[]{new Wall(48,low,high),new Wall(62,0,12),new Wall(24,0,12),new Wall(40,low,high)};
            var seat=new SealProfile(12,volume,walls);
            assert(seat.Stock==62 && seat.Bore==24 && seat.Thickness==12 && seat.Inner==40 && seat.Outer==48,
                "seat and groove diameters are independent of wall order");
            assert(seat.Back==rear && seat.Mouth==mouth && seat.Floor==floor &&
                seat.Depth==3 && seat.Web==9 && seat.Area==216,"axial section and machining face");
            string side=rear?"-Z":"+Z";
            string record="V1|A|R1|SEAL|"+side+"|62,24,12,40,48,3";
            seat.Bind("A",record);
            seat.Bind("A",record.Replace(",3",",3.000"));
            foreach(string bad in new[]{null,"",record+"|",record.Replace("V1","V2"),record.Replace("R1",""),record.Replace("R1","-"),
                record.Replace("R1"," R1"),record.Replace("R1","R\n1"),record.Replace("SEAL","OIL"),
                record.Replace(side,rear?"+Z":"-Z"),record+",3",record.Replace(",3",""),record.Replace(",3",",3e0")})
                Reject(()=>seat.Bind("A",bad),"incorrect design purpose, face, revision or format");
            foreach(string value in new[]{"62","24","12","40","48","3"})
                Reject(()=>seat.Bind("A",record.Replace(value,"0")),"stale size "+value);
            Reject(()=>seat.Bind("B",record),"stale configuration");
            Reject(()=>seat.Bind("",record),"empty configuration");
            Reject(()=>new SealProfile(12,volume-1,walls),"removed volume mismatch");
            Reject(()=>new SealProfile(12,double.NaN,walls),"missing volume");
            Reject(()=>new SealProfile(13,volume,walls),"wrong thickness");
            Reject(()=>new SealProfile(12,volume,walls.Skip(1).ToArray()),"missing wall");
            void Invalid(Wall inner,Wall outer,string reason){
                var changed=new[]{walls[1],walls[2],inner,outer};
                Reject(()=>new SealProfile(12,volume,changed),reason);
            }
            Invalid(new Wall(40,low,high-.1),walls[0],"different bottom or mouth heights");
            Invalid(new Wall(40,4,7),new Wall(48,4,7),"buried same-volume groove");
            Invalid(new Wall(40,0,12),new Wall(48,0,12),"through ring");
            Invalid(walls[0],walls[0],"coincident diameters");
            Reject(()=>seat.Rim(0),"section sign");
            foreach(int sign in new[]{-1,1}){
                Point At(double r,double z)=>new Point(sign*r,z);
                var rim=new[]{At(12,far),At(31,far),At(31,mouth),At(24,mouth),
                              At(24,floor),At(20,floor),At(20,mouth),At(12,mouth)};
                assert(seat.Rim(sign).SequenceEqual(rim),"independent axial material vertices");
                var order=new[]{3,0,4,7,1,6,2,5};
                var edges=order.Select(i=>new Edge(rim[(i+1)%8],rim[i])).ToArray();
                var ids=seat.Match(sign,216,edges);
                assert(ids.SequenceEqual(Enumerable.Range(0,8).Select(i=>Array.IndexOf(order,i))),
                    "recover real section references after reversal and shuffle");
                Reject(()=>seat.Match(-sign,216,edges),"other material island");
                Reject(()=>seat.Match(sign,432,edges),"combined area in place of individual area");
                Reject(()=>seat.Match(sign,216,edges.Skip(1).ToArray()),"missing axial edge");
                var moved=edges.Select(e=>new Edge(e.A+new Point(0,.5),e.B+new Point(0,.5))).ToArray();
                Reject(()=>seat.Match(sign,216,moved),"same area shifted section");
                var swapped=edges.Select(e=>new Edge(new Point(e.A.X,12-e.A.Y),new Point(e.B.X,12-e.B.Y))).ToArray();
                Reject(()=>seat.Match(sign,216,swapped),"wrong machining side despite correct area");
                edges[1]=edges[2];
                Reject(()=>seat.Match(sign,216,edges),"duplicate axial edge");
            }
        }
    }
}
