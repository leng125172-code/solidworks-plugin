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
        for(int i=0;i<records.Length;i++){
            var r=records[i];
            var invalid=new HoleDesign.Record(r.Site,"Plate","R1",r.Purpose,"/",r.Tolerance,r.Nominal,
                r.Pitch,r.ThreadDepth,r.LeftHand,r.EntryKind);
            var bad=new BoreGeometry{X=bores[i].X,Y=bores[i].Y,Size=new Spec(bores[i].Size,invalid)};
            assert(!BoundCompound(bad.Size),"TC-TAP-04 unbound entry");
            try{bad.TipReview();assert(false,"unbound compound review");}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H20 "),"reject placeholder design");}
            var review=bores[i].TipReview();
            assert(review.Contains("M6") && review.Contains(i==0?"孔口倒角":"保护沉孔") &&
                !review.Contains("沉头"),"TC-TAP-04 review must distinguish entry roles");
        }
        var protective=bores[1].Size;
        var chamfer=bores[0].Size;
        assert(LabelMatches(protective,1,Expected(protective,1),thread,spot),"TC-TAP-04 paired Wizard definitions");
        assert(!LabelMatches(protective,1,Expected(protective,1),"M6",spot) &&
            !LabelMatches(protective,1,Expected(protective,1),thread,spot.Replace("<hw-cbdepth>","5")) &&
            !LabelMatches(chamfer,1,Expected(chamfer,1),thread,"1X45°") &&
            !LabelMatches(chamfer,1,Expected(chamfer,1),thread,"<HOLE-SINK><MOD-DIAM><hw-csdia>X<hw-csang>"),
            "TC-TAP-04 reject stale literals and sink variables");
        const string raw="<MOD-DIAM>5完全贯穿";
        const string sink="<HOLE-SINK><MOD-DIAM>";
        const string counter="<HOLE-SPOT><MOD-DIAM>";
        const string t0="<MOD-DIAM><hw-thrutapdrldia><hw-thru>";
        const string t1="<hw-threaddesc>-6H<hw-thru>";
        foreach(var size in bores.Select(b=>b.Size)){
            bool cone=size.EntryKind==HoleDesign.Entry.Chamfer;
            string before=cone?sink:counter;
            string after=cone?"×90°":"<HOLE-DEPTH>5";
            string rendered=raw+before+(cone?"7":"10")+after;
            var src=new CutCallout(size.Outer,before,after,false,cone);
            assert(src.CompoundSource(size,raw,"",rendered) &&
                !src.CompoundSource(size,raw,"extra",rendered) &&
                !src.CompoundSource(size,raw.Replace("5","6"),"",rendered) &&
                !src.CompoundSource(size,raw,"",rendered+"1") &&
                !new CutCallout(size.Outer,before,after,false,!cone).CompoundSource(size,raw,"",rendered) &&
                !new CutCallout(5,before,after,false,cone).CompoundSource(size,raw,"",rendered),
                "TC-TAP-04 measured cut, round 108");
            const string wizard=raw+"M6-6H完全贯穿";
            assert(CompoundPilotSource(size,5,t0,t1,"","",wizard) &&
                !CompoundPilotSource(size,5,t0,"M6-6H<hw-thru>","","",wizard) &&
                !CompoundPilotSource(size,5,t0,t1,"","","M6") &&
                !CompoundPilotSource(size,5,t0,t1,"","Ø10",wizard) &&
                !CompoundPilotSource(size,5,t0,t1,"1","",wizard) &&
                !CompoundPilotSource(size,5.1,t0,t1,"","",wizard) &&
                !CompoundPilotSource(size,5,t0,t1,"","",wizard.Replace("M6","M8")),
                "TC-TAP-04 measured Wizard source, round 108");
        }
        const string tapName="RD1@View",rimName="RD2@View",run="D1@Cut@Plate",angle="D2@Cut@Plate";
        var coneExpr=CompoundExpression(chamfer,tapName,rimName,new[]{(angle,Math.PI/4,true),(run,.001,false)});
        var stepExpr=CompoundExpression(protective,tapName,rimName,new[]{(run,.005,false)});
        assert(CompoundPilotName(coneExpr)==tapName && CompoundPilotName(stepExpr.Replace("\r",""))==tapName,
            "recover the native pilot reference of both linked entries");
        foreach(var invalid in new[]{null,"","M6\n1 X 45°","\"RD1@View\"\n普通注释",
            coneExpr+"\nextra",stepExpr.Replace("RD1@View","@View"),coneExpr.Replace("RD1@View","RD1")})
            assert(CompoundPilotName(invalid)==null,"unrelated or malformed notes cannot identify a hidden source");
        assert(coneExpr=="\"RD1@View\"\r\n\"D1@Cut@Plate\" X \"D2@Cut@Plate\"" &&
            stepExpr=="\"RD1@View\"\r\n\"RD2@View\"<HOLE-DEPTH>\"D1@Cut@Plate\"","TC-TAP-04 live cut depth, angle and diameter");
        assert(CompoundLinked(chamfer,coneExpr,coneExpr.Replace("\r",""),new[]{"M6","1","X","45°"}) &&
            CompoundLinked(protective,stepExpr,stepExpr,new[]{"M6","<HOLE-SPOT>","<MOD-DIAM>","10","<HOLE-DEPTH>","5"}) &&
            !CompoundLinked(protective,stepExpr,stepExpr.Replace("\""+run+"\"","5"),new[]{"M6",CompoundEntry(protective)}) &&
            !CompoundLinked(chamfer,coneExpr,coneExpr,new[]{"M6","1","X","90°"}) &&
            !CompoundLinked(chamfer,coneExpr,coneExpr,new[]{"M6","<HOLE-SINK><MOD-DIAM>7X90°"}) &&
            !CompoundLinked(chamfer,coneExpr,coneExpr,new[]{"M6","literal"}),"TC-TAP-04 displayed fragments and retained references");
        assert(CompoundExpression(protective,tapName,rimName,new[]{("D1@Cut",.005,false)})==null &&
            CompoundExpression(protective,tapName,"RD2@OtherView",new[]{(run,.005,false)})==null &&
            CompoundExpression(chamfer,tapName,rimName,new[]{(run,.001,false),("D2@Other@Plate",Math.PI/4,true)})==null &&
            CompoundExpression(protective,tapName,rimName,new[]{(run,.004,false)})==null &&
            CompoundExpression(protective,tapName,tapName,new[]{(run,.005,false)})==null &&
            CompoundExpression(chamfer,tapName,rimName,new[]{(run,.001,false),(angle,Math.PI/4,false)})==null &&
            CompoundExpression(chamfer,tapName,rimName,new[]{(run,.001,false),(angle,Math.PI/2,true)})==null &&
            CompoundExpression(chamfer,tapName,rimName,new[]{(run,.001,false),(run,Math.PI/4,true)})==null,
            "TC-TAP-04 reject ambiguous, abbreviated or wrong cut references");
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
