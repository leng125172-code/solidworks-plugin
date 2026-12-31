using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class CompoundWizardCases {
    internal static void Run(Action<bool,string> assert){
        const string header="9|Plate|R1|2";
        const string a="T01|35|30|15|front|through|5|15|thread|6|1|14|6H|D01|0|7|90|-|-|-|-|RH|chamfer";
        const string b="T02|90|30|15|front|through|5|15|thread|6|1|10|6H|D02|0|0|0|-|-|-|10@5|RH|protective";
        const string stamp="SWP_Holes="+header+"\nSWP_Hole_1="+a+"\nSWP_Hole_2="+b;
        var records=HoleSchedule.Read(k=>k=="SWP_Holes"?header:k=="SWP_Hole_1"?a:b,"Plate",2);
        var axes=AxialProfiles.Classify(15,0,new[]{
            new Wall(new Ring(90,30,15,10),new Ring(90,30,10,10)),
            new Wall(new Ring(35,30,14,5),new Ring(35,30,0,5)),
            new Wall(new Ring(90,30,10,5),new Ring(90,30,0,5)),
            new Wall(new Ring(35,30,15,7),new Ring(35,30,14,5))
        }).OrderBy(c=>c.X).ToArray();
        var bores=axes.Select((axis,i)=>{
            var hole=ForCallout(axis,true);
            hole.Size=new Spec(hole.Size,records[i]);
            return hole;
        }).ToArray();
        var rows=BoreSectionAudit.Check(axes,bores,stamp,"Plate",15);
        assert(rows.Length==2 && rows.All(r=>r.Through && r.Face==Side.Front && r.Remaining==0 &&
            r.Segments.Length==2 && r.Segments[1].A==5),"TC-TAP-04 measured walls");
        assert(bores.All(h=>BoundCompound(h.Size) && !h.Size.NeedsSection && !BoundTap(h.Size)) &&
            NoteGroups(bores).Length==2 && !SheetPlan.NeedsCutPlan(bores),"TC-TAP-04 independent entry roles");
        assert(Expected(bores[0].Size,1)=="M61X45°" &&
            Expected(bores[1].Size,1)=="M6<HOLE-SPOT><MOD-DIAM>10<HOLE-DEPTH>5","TC-TAP-04 no blind depth or countersink");
        const string thread="<hw-threaddesc>";
        const string spot="<HOLE-SPOT><MOD-DIAM><hw-cbdia><HOLE-DEPTH><hw-cbdepth>";
        var protective=bores[1].Size;
        var chamfer=bores[0].Size;
        assert(LabelMatches(protective,1,Expected(protective,1),thread,spot),"TC-TAP-04 paired Wizard definitions");
        assert(!LabelMatches(protective,1,Expected(protective,1),"M6",spot) &&
            !LabelMatches(protective,1,Expected(protective,1),thread,spot.Replace("<hw-cbdepth>","5")) &&
            !LabelMatches(chamfer,1,Expected(chamfer,1),thread,"1X45°") &&
            !LabelMatches(chamfer,1,Expected(chamfer,1),thread,"<HOLE-SINK><MOD-DIAM><hw-csdia>X<hw-csang>"),
            "TC-TAP-04 reject stale literals and sink variables");
        foreach(var r in records){
            const string through="swTapThruCosmeticThread";
            foreach(var (kind,mm,all,size,ok) in new[]{
                (through,0d,true,"M6",true),(through,15d,true,"M6",true),
                (through,0d,true,"M8",false),(through,0d,true,"M6X0.75",false),
                (through,r.ThreadDepth,false,"M6",false),(through,14d,true,"M6",false),
                ("swTapBlindCosmeticThread",16d,false,"M6",false)}){
                bool accepted=true;
                try{WizardTap.Check(kind,size,"6H",6,mm,r,"Compound",all);}
                catch(InvalidDataException ex) when(ex.Message.StartsWith("H43 ")){accepted=false;}
                assert(accepted==ok,"TC-TAP-04 verify surviving thread "+r.Site.Id);
            }
        }
    }
}
