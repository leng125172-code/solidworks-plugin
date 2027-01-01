using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Record=SWOffline.Layout.HoleDesign.Record;
using Use=SWOffline.Layout.HoleDesign.Use;

// TC-HOLE-02. Scheduled fit text is not evidence of native tolerance or finish.
internal static class PinFitCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action run,string code,string reason){
            try{run();throw new Exception("accepted "+reason);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith(code+" ",StringComparison.Ordinal),reason);}
        }
        Record[] Read(params string[] rows)=>HoleSchedule.Read(k=>k=="SWP_Holes"?"1|Plate|R1|"+rows.Length:
            rows[int.Parse(k.Substring("SWP_Hole_".Length))-1],"Plate",rows.Length);
        // Same basis and same measured diameter within each pair. Only the
        // explicit use and fit distinguish the two named openings.
        var rows=new[]{
            "A|10|15|20|front|through|8|20|plain|0|0|0||D",
            "B|30|15|20|front|through|8|20|pin|8|0|0|H7|D",
            "C|50|15|20|front|through|10|20|plain|0|0|0||D",
            "D|70|15|20|front|through|10|20|pin|10|0|0|H7|D"
        };
        var records=Read(rows);
        var bores=new[]{8,8,10,10}.Select((d,i)=>new BoreGeometry{
            X=10+20*i,Y=15,Size=new Spec(Kind.Through,Side.Both,d,0,0)}).ToArray();
        assert(NoteGroups(bores).Length==2 && bores.All(b=>Supplement(b.Size)==""),
            "no fit or finish from bare cylindrical walls");
        var swapped=new[]{records[1],records[0],records[2],records[3]};
        Reject(()=>LayeredHoleSchedule.Apply(bores,20,swapped,"Plate"),"H20","same diameter, swapped named openings");
        assert(bores.All(b=>b.Size.Purpose==Use.Plain),"no partial assignment");
        LayeredHoleSchedule.Apply(bores,20,records,"Plate");
        var groups=NoteGroups(bores);
        assert(groups.Length==4,"ordinary and scheduled openings stay separate");
        const string live="<MOD-DIAM><hw-diam><hw-thru>",fit="销孔配合H7";
        var labels=new[]{"<MOD-DIAM>8贯穿","<MOD-DIAM>8贯穿"+fit,"<MOD-DIAM>10贯穿","<MOD-DIAM>10贯穿"+fit};
        var notes=bores.Select((b,i)=>(b.X,b.Y,20d,b.Size.Pilot,labels[i],live,i%2==0?"":fit)).ToArray();
        assert(MatchNotes(groups,notes.Reverse(),20,0,true).Count==4,"four independently associated callouts");
        foreach(int i in new[]{1,3}){
            var pin=bores[i].Size;
            var d=pin.Pilot;
            var label=labels[i];
            assert(Expected(pin,1)==label && Expected(bores[i-1].Size,1)==labels[i-1],"only the requested H7 qualifier");
            var source=new CutCallout(d,"<MOD-DIAM>","贯穿");
            var linked=new CutCallout(d,"<MOD-DIAM>","贯穿"+fit);
            assert(source.PinSource(pin,"","") && linked.Matches(pin,1,label,"","") &&
                !source.PinSource(bores[i-1].Size,"",""),"native diameter on a scheduled cut");
            assert(!LabelMatches(pin,1,label,live.Replace("<hw-diam>",d.ToString()),fit) &&
                !LabelMatches(pin,1,label+"Ra1.6",live,fit+"Ra1.6") &&
                !LabelMatches(pin,1,label,live+"<hw-threaddesc>",fit),"no literal diameter, finish or thread");
            var wrong=notes.ToArray();
            wrong[i].X=bores[i-1].X;
            Reject(()=>MatchNotes(groups,wrong.Reverse(),20,0,true),"H41","fit attached to ordinary hole");
            var revised=new Spec(pin,Read(rows[i].Replace("H7","H8")).Single());
            assert(!LabelMatches(revised,1,label,live,fit) && !linked.Matches(revised,1,label,"","") &&
                LabelMatches(revised,1,label.Replace("H7","H8"),live,"销孔配合H8"),"changed fit invalidates old callout");

            var site=records[i].Site;
            foreach(var bad in new[]{
                new Record(site,"Plate","R1",Use.Pin,"-","H7",d),
                new Record(site,"Plate","R1",Use.Pin,"/","H7",d),
                new Record(site,"Plate","R1",Use.Pin,"—","H7",d),
                new Record(site,"Plate","R1",Use.Pin,"","H7",d),
                new Record(site,"Plate","R1",Use.Pin,"D","6H",d),
                new Record(site,"Plate","R1",Use.Pin,"D","H7",d+1),
                new Record(site,"Plate","R1",Use.Pin,"D","H7",d,1),
                new Record(site,"Plate","R1",Use.Pin,"D","H7",d,0,20),
                new Record(site,"Plate","R1",Use.Pin,"D","H7",d,leftHand:true),
                new Record(site,"Plate","R1",Use.Pin,"D","H7",d,entryKind:HoleDesign.Entry.Chamfer)}){
                Reject(()=>HoleDesign.Group(new[]{site},new[]{bad},"Plate","R1"),"H20","invalid pin intent");
                var stale=new Spec(pin,bad);
                Reject(()=>Expected(stale,1),"H20","do not format an unbound fit");
                string suffix="销孔配合"+bad.Tolerance;
                var echo=new CutCallout(d,"<MOD-DIAM>","贯穿"+suffix);
                var text=labels[i-1]+suffix;
                assert(!ValidDefinition(stale,live,suffix) && !LabelMatches(stale,1,text,live,suffix) &&
                    !source.PinSource(stale,"","") && !echo.Matches(stale,1,text,"",""),
                    "matching visible text cannot authorize an inconsistent fit");
            }
        }
        foreach(string bad in new[]{"pin|8|0|0|H7|-","pin|8|0|0|6H|D","pin|8|1|0|H7|D","thread|10|1|20|H7|D",
            "pin|8|0|0|H7 Ra1.6|D","plain|0|0|0|H7|D"})
            Reject(()=>Read(rows[1].Replace("pin|8|0|0|H7|D",bad)),"H20","invalid schedule "+bad);
        var blind=Read("Z|80|15|20|back|blind|10|12|pin|10|0|0|JS10|D5").Single();
        var rear=new Spec(new Spec(Kind.Blind,Side.Rear,10,0,12),blind);
        assert(LabelMatches(rear,1,"反面<MOD-DIAM>10<HOLE-DEPTH>12销孔配合JS10",
            "<MOD-DIAM><hw-diam><HOLE-DEPTH><hw-depth>","销孔配合JS10"),"retain blind pin and other specified fit");
    }
}
