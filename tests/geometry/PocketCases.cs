using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Site=SWOffline.Layout.PocketProfile.Site;

internal static class PocketCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action action,string name){
            try{action();}
            catch(InvalidDataException){assert(true,name);return;}
            assert(false,name);
        }
        Edge[] Outline(params Point[] pts)=>Enumerable.Range(0,pts.Length)
            .Select(i=>new Edge(pts[i],pts[(i+1)%pts.Length])).ToArray();

        // FreeCAD XZ intersections at Y=0 of examples/grooves/{pocket,light,wall}.step.
        // Site coordinates start at the stock minimum (0,-20,0). Z is residual thickness.
        const string single="V1|A|R3|POCKET|+Z|66,40,16|13,8,40,24,6";
        const string pair="V1|A|R3|LIGHT|+Z|66,40,16|5,5,26,30,4|35,5,26,30,4";
        const string thin="V1|A|R3|WALL|+Z|66,40,16|2,2,62,36,2";
        var first=new Site(5,5,26,30,4);
        var second=new Site(35,5,26,30,4);
        var pocket=new PocketProfile(66,40,16,32640,new[]{new Site(13,8,40,24,6)});
        var light=new PocketProfile(66,40,16,23520,new[]{first,second});
        var wall=new PocketProfile(66,40,16,10992,new[]{new Site(2,2,62,36,2)});
        var pocketEdges=Outline(new(0,0),new(66,0),new(66,16),new(53,16),
            new(53,6),new(13,6),new(13,16),new(0,16));
        var lightEdges=Outline(new(0,0),new(66,0),new(66,16),new(61,16),
            new(61,4),new(35,4),new(35,16),new(31,16),new(31,4),new(5,4),new(5,16),new(0,16));
        var wallEdges=Outline(new(0,0),new(66,0),new(66,16),new(64,16),
            new(64,2),new(2,2),new(2,16),new(0,16));
        void Check(PocketProfile p,string record,double area,Edge[] edges){
            p.Bind("A",record);
            var wrongFace=p.Back?record.Replace("-Z","+Z"):record.Replace("+Z","-Z");
            foreach(var bad in new[]{null,"",record.Replace("V1","V2"),record.Replace("R3",""),record.Replace("R3","-"),
                wrongFace,record.Replace("R3","R\n3"),record.Replace("66,40","40,66"),
                record.Replace("40,16","40,17"),record+",1",record.Substring(0,record.LastIndexOf(','))})
                Reject(()=>p.Bind("A",bad),"invalid cavity record");
            Reject(()=>p.Bind("B",record),"wrong cavity configuration");
            Reject(()=>p.SectionMark(0),"invalidated prior design");
            p.Bind("A",record);
            for(int i=0;i<edges.Length;i++){
                var shuffled=edges.Skip(i).Concat(edges.Take(i)).Reverse()
                    .Select((e,j)=>j%2==0?new Edge(e.B,e.A):e).ToArray();
                var indices=p.Match(area,shuffled);
                assert(indices.Length==edges.Length && indices.Distinct().Count()==edges.Length &&
                    indices.Select((j,k)=>shuffled[j].Same(edges[k])).All(v=>v),
                    "cavity section edge references after mixed reversal");
            }
            Reject(()=>p.Match(area+.1,edges),"section area mismatch");
            Reject(()=>p.Match(double.NaN,edges),"missing section area");
            Reject(()=>p.Match(area,edges.Skip(1).ToArray()),"missing stock edge");
            var invalid=edges.ToArray();
            invalid[4]=invalid[3];
            Reject(()=>p.Match(area,invalid),"duplicated cavity wall");
            invalid[4]=new Edge(edges[4].A,edges[4].B,default,Math.PI);
            Reject(()=>p.Match(area,invalid),"arc replacing cavity floor");
        }
        Reject(()=>light.SectionMark(0),"unconfirmed usage");
        Check(pocket,single,656,pocketEdges);
        Check(light,pair,432,lightEdges);
        Check(wall,thin,188,wallEdges);
        assert(pocket.SectionMark(0)==(2,4,10d),"pocket depth");
        assert(light.SectionMark(0)==(0,8,4d) && light.SectionMark(1)==(0,4,4d),"independent left and right floor refs");
        assert(wall.SectionMark(0)==(0,4,2d),"thin bottom");

        // Rear openings mirror Z only. Keep model X order, and distinguish
        // the height of a floor above the opening from the residual material.
        var back=new PocketProfile(66,40,16,32640,pocket.Sites,true);
        var backEdges=Outline(new(0,16),new(66,16),new(66,0),new(53,0),
            new(53,10),new(13,10),new(13,0),new(0,0));
        Check(back,single.Replace("+Z","-Z"),656,backEdges);
        assert(back.Back && !pocket.Back && back.Sites[0].Floor==6 &&
            back.SectionMark(0)==(2,4,10d),"rear depth anchored to lower opening");
        assert(back.EntryZ(back.Back)==0 && pocket.EntryZ(pocket.Back)==16 &&
            back.PaperX(back.Back,11,143,37)==117 && pocket.PaperX(pocket.Back,11,143,37)==37,
            "rear view mirrors only paper abscissa about translated view centre");
        Reject(()=>back.Match(656,pocketEdges),"front section with same area for rear pocket");
        Reject(()=>pocket.Match(656,backEdges),"rear section with same area for front pocket");
        Reject(()=>back.Bind("A",single.Replace("+Z","-Z").Replace("24,6","24,10")),"rear depth as floor");
        var rearPair=new PocketProfile(66,40,16,25860,new[]{new Site(35,5,26,30,7),first},true);
        var rearPairEdges=Outline(new(0,16),new(66,16),new(66,0),new(61,0),
            new(61,9),new(35,9),new(35,0),new(31,0),new(31,12),new(5,12),new(5,0),new(0,0));
        Check(rearPair,"V1|A|R3|LIGHT|-Z|66,40,16|5,5,26,30,4|35,5,26,30,7",510,rearPairEdges);
        assert(rearPair.SectionMark(0)==(0,8,4d) && rearPair.SectionMark(1)==(0,4,7d),
            "rear lands measured from intact upper surface without swapping sites");
        Reject(()=>rearPair.Match(510,Outline(new(0,16),new(66,16),new(66,0),new(61,0),
            new(61,12),new(35,12),new(35,0),new(31,0),new(31,9),new(5,9),new(5,0),new(0,0))),
            "swapped rear floor heights at equal area");
        var rearWall=new PocketProfile(66,40,16,10992,wall.Sites,true);
        Check(rearWall,thin.Replace("+Z","-Z"),188,Outline(new(0,16),new(66,16),new(66,0),
            new(64,0),new(64,14),new(2,14),new(2,0),new(0,0)));
        assert(rearWall.SectionMark(0)==(0,4,2d),"rear thin pocket retains two millimetres");
        const string both="V1|A|R3|LIGHT|+Z,-Z|66,40,16|5,5,26,30,4|35,5,26,30,7";
        var mixed=new PocketProfile(66,40,16,25860,new[]{new Site(35,5,26,30,7,true),first});
        var section=Outline(new(0,0),new(35,0),new(35,9),new(61,9),new(61,0),new(66,0),
            new(66,16),new(31,16),new(31,4),new(5,4),new(5,16),new(0,16));
        Check(mixed,both,510,section);
        assert(mixed.Mixed && mixed.HasRear && !mixed.Back &&
            mixed.SectionMark(0)==(0,8,4d) && mixed.SectionMark(1)==(6,2,7d),"two distinct intact faces");
        Reject(()=>mixed.Match(510,rearPairEdges),"equal volume wrong faces");
        foreach(var bad in new[]{"+Z","-Z","-Z,+Z","+Z,+Z","-Z,-Z","+Z,-Z,+Z"})
            Reject(()=>mixed.Bind("A",both.Replace("+Z,-Z",bad)),"missing or wrong per-site directions");
        mixed.Bind("A",both.Replace("LIGHT","POCKETS"));
        assert(mixed.SectionMark(0)==(6,8,12d) && mixed.SectionMark(1)==(0,2,9d),"measure depth from each opening");
        var lower=new Site(7,5,26,30,4);
        var upper=new Site(13,45,30,35,7,true);
        var column=new PocketProfile(60,90,16,67590,new[]{upper,lower});
        const string colRecord="V1|A|R3|LIGHT|+Z,-Z|60,90,16|7,5,26,30,4|13,45,30,35,7";
        var yz=Outline(new(0,0),new(45,0),new(45,9),new(80,9),new(80,0),new(90,0),
            new(90,16),new(35,16),new(35,4),new(5,4),new(5,16),new(0,16));
        column.Bind("A",colRecord);
        assert(column.Vertical && column.CutAt==23 && column.Sites[0]==lower && column.Run==90,
            "cut through common X interval rather than stock centre");
        assert(column.Match(765,yz.Reverse().ToArray()).SequenceEqual(Enumerable.Range(0,12).Reverse()),
            "map all twelve YZ edges");
        assert(column.SectionMark(0)==(0,8,4d) && column.SectionMark(1)==(6,2,7d),"column floor references");
        assert(column.RunEdge(lower,true).Same(lower.Y(true)) && column.AcrossEdge(upper,false).Same(upper.X(false)) &&
            column.Placement(true,20,80,15,45,13).Equals(new Point(67,60)),"rear column mirrors X only");
        column.Bind("A",colRecord.Replace("LIGHT","POCKETS"));
        assert(column.SectionMark(0)==(6,8,12d) && column.SectionMark(1)==(0,2,9d),"column depth references");
        Reject(()=>column.Bind("A",colRecord.Replace("+Z,-Z","-Z,+Z")),"column swapped faces");
        Reject(()=>column.Bind("A",colRecord.Replace("13,45","14,45")),"column shift invisible in section");
        var shiftedColumn=new PocketProfile(60,90,16,67590,new[]{lower,new Site(17,45,30,35,7,true)});
        assert(shiftedColumn.Match(765,yz).Length==12 && shiftedColumn.CutAt==25,"X shift leaves YZ shape unchanged");
        Reject(()=>shiftedColumn.Bind("A",colRecord),"reject stale X offset despite same section and volume");
        Reject(()=>column.Match(765,section),"wrong section same count");
        Reject(()=>new PocketProfile(70,90,16,81990,new[]{lower,new Site(33,45,30,35,7,true)}),
            "common cut grazing wall");
        // Check actual reference spans, independently of traversal indices.
        for(int n=2;n<=6;n++)for(int mask=1;mask<(1<<n)-1;mask++){
            var row=Enumerable.Range(0,n).Select(i=>new Site(3+10*i,5,6,30,i+2,(mask&(1<<i))!=0)).ToArray();
            var shape=new PocketProfile(66,40,16,42240-row.Sum(s=>180*(16-s.Floor)),row.Reverse().ToArray());
            string data="V1|A|R3|LIGHT|"+string.Join(",",row.Select(s=>s.Back?"-Z":"+Z"))+
                "|66,40,16|"+string.Join("|",row.Select(s=>string.Join(",",s.Values)));
            shape.Bind("A",data);
            var lines=new System.Collections.Generic.List<Edge>();
            void Segment(double x,double y,double u,double v)=>lines.Add(new Edge(new Point(x,y),new Point(u,v)));
            foreach(bool rear in new[]{true,false}){
                double z=rear?0:16,start=0;
                foreach(var site in row.Where(s=>s.Back==rear)){
                    double floor=rear?16-site.Floor:site.Floor;
                    Segment(start,z,site.Left,z);Segment(site.Left,z,site.Left,floor);
                    Segment(site.Left,floor,site.Right,floor);Segment(site.Right,floor,site.Right,z);
                    start=site.Right;
                }
                Segment(start,z,66,z);
            }
            Segment(0,0,0,16);Segment(66,16,66,0);
            var map=shape.Match(1056-row.Sum(s=>6*(16-s.Floor)),lines.ToArray());
            var col=row.Select(s=>new Site(s.Bottom,s.Left,s.SpanY,s.SpanX,s.Floor,s.Back)).ToArray();
            var turned=new PocketProfile(40,66,16,42240-row.Sum(s=>180*(16-s.Floor)),col.Reverse().ToArray());
            turned.Bind("A","V1|A|R3|LIGHT|"+data.Split('|')[4]+
                "|40,66,16|"+string.Join("|",col.Select(s=>string.Join(",",s.Values))));
            assert(turned.Vertical && turned.CutAt==20 && turned.Match(1056-row.Sum(s=>6*(16-s.Floor)),
                lines.ToArray()).SequenceEqual(map),"transpose XZ to YZ");
            for(int i=0;i<n;i++){
                var target=shape.SectionMark(i);
                assert(turned.SectionMark(i)==target,"same local references after transpose");
                var origin=lines[map[target.From]];var floor=lines[map[target.To]];
                assert(origin.A.X<row[i].Left && origin.B.X>row[i].Right &&
                    origin.A.Y==(row[i].Back?16:0) && floor.A.X==row[i].Left && floor.B.X==row[i].Right &&
                    Math.Abs(origin.A.Y-floor.A.Y)==target.Value,"each web references the intact land across that site");
            }
        }
        Reject(()=>wall.SectionMark(1),"missing second cavity");
        Reject(()=>pocket.Bind("A",single.Replace("24,6","24,10")),"depth as floor thickness");
        Reject(()=>pocket.Bind("A",single.Replace("POCKET","WALL")),"unequal wall thickness");
        Reject(()=>pocket.Bind("A",single.Replace("POCKET","LIGHT")),"single as multiple pockets");
        Reject(()=>light.Bind("A",pair.Replace("LIGHT","POCKET")),"multiple as single pocket");
        Reject(()=>light.Bind("A",pair.Substring(0,pair.LastIndexOf('|'))),"missing second pocket");
        Reject(()=>light.Bind("A",pair.Replace("|35,","|5,")),"repeated first pocket");
        Reject(()=>wall.Bind("A",thin.Replace("36,2","36,14")),"wall depth as floor thickness");
        var shifted=new PocketProfile(66,40,16,23520,new[]{first,new Site(36,5,26,30,4)});
        Reject(()=>shifted.Bind("A",pair),"stale record at equal volume");
        shifted.Bind("A",pair.Replace("|35,","|36,"));
        Reject(()=>shifted.Match(432,lightEdges),"changed web at equal area");
        var movedY=new PocketProfile(66,40,16,32640,new[]{new Site(13,9,40,24,6)});
        Reject(()=>movedY.Bind("A",single),"changed Y offset invisible in XZ section");
        movedY.Bind("A",single.Replace("13,8","13,9"));
        Reject(()=>new PocketProfile(66,40,16,36000,new[]{new Site(5,2,26,10,4),
            new Site(35,24,26,10,4)}),"no shared section through both pockets");
        Reject(()=>new PocketProfile(66,40,16,23520,new[]{first,first}),"duplicate sites");
        Reject(()=>new PocketProfile(66,40,16,23520,new[]{first,new Site(30,5,26,30,4)}),"overlap");
        Reject(()=>new PocketProfile(66,40,16,23520,new[]{first,new Site(31,5,26,30,4)}),"no web");
        Reject(()=>new PocketProfile(66,40,16,32640,new[]{new Site(0,8,40,24,6)}),"open left side");
        Reject(()=>new PocketProfile(66,40,16,32640,new[]{new Site(13,16,40,24,6)}),"open upper side");
        Reject(()=>new PocketProfile(66,40,16,26880,new[]{new Site(13,8,40,24,0)}),"through window");
        Reject(()=>new PocketProfile(66,40,16,42240,new[]{new Site(13,8,40,24,16)}),"zero depth");
        Reject(()=>new PocketProfile(66,40,16,23521,new[]{first,second}),"volume mismatch");
        Reject(()=>new PocketProfile(66,40,16,double.NaN,new[]{first,second}),"missing volume");
    }
}
