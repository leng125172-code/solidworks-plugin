using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Section=SWOffline.Layout.HoleProfile.Section;

// P0 contracts below the COM boundary. These never grant native drawing credit.
internal static class PlateBenchmarkCases {
    static void CheckHandedLabels(Action<bool,string> check){
        foreach(bool blind in new[]{false,true})
        foreach(double pitch in new[]{1.5,1.25}){
            var site=new HoleDesign.Site("LH",35,30,new HoleProfile(25,new[]{new Section(0,blind?20:25,8.5,8.5)}));
            var raw=new Spec(blind?Kind.Blind:Kind.Through,blind?Side.Front:Side.Both,8.5,0,blind?20:0);
            Spec Make(bool left)=>new Spec(raw,new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,
                "D01","6H",10,pitch,blind?16:25,left));
            if(!blind){
                foreach(bool left in new[]{false,true}){
                    var record=new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,"D01","6H",10,pitch,25,left);
                    foreach(string suffix in new[]{"","-LH","-RH","-lh","-LH-LH"}){
                        bool ok=true;
                        try{WizardTap.Check("swTapThruThreadThru","M10"+suffix,"6H",10,0,record,"T01");}
                        catch(InvalidDataException ex) when(ex.Message.StartsWith("H43 T01 ")){ok=false;}
                        check(ok==(suffix=="" || suffix==(left?"-LH":"-RH")),"TC-TAP-05 Wizard hand "+suffix);
                    }
                }
            }
            var lh=Make(true);
            var rh=Make(false);
            string drill=blind?"<MOD-DIAM><hw-tapdrldia><HOLE-DEPTH><hw-tapdrldepth>":"<MOD-DIAM><hw-thrutapdrldia><hw-thru>";
            string tap="<hw-threaddesc>-6H"+(blind?"<HOLE-DEPTH><hw-threaddepth>":"<hw-thru>");
            string native="M10-6H"+(blind?"<HOLE-DEPTH>16":"贯穿");
            var (a,b)=PlateTapRows(lh,2,drill,tap,native);
            string label="2XM10"+(pitch==1.5?"":"X1.25")+"-LH"+
                (blind?"<HOLE-DEPTH>16底孔<MOD-DIAM>8.5<HOLE-DEPTH>20":"");
            check(!rh.Equals(lh) && Expected(lh,2)==label && LabelMatches(lh,2,label,a,b),"TC-TAP-05 bound LH");
            check(!LabelMatches(rh,2,label,a,b) && !LabelMatches(lh,2,label.Replace("-LH",""),a,b) &&
                  !LabelMatches(lh,2,label,a.Replace("-LH",""),b.Replace("-LH","")) &&
                  !LabelMatches(lh,2,label,a.Replace("<hw-threaddesc>","M10"),b.Replace("<hw-threaddesc>","M10")) &&
                  !LabelMatches(lh,2,label.Replace("-LH","-LH-LH"),a,b),"TC-TAP-05 wrong hand or frozen nominal");
            check(!LabelMatches(lh,1,"<MOD-DIAM>8.5贯穿M10X1.5-6H贯穿",drill,tap),"TC-TAP-05 legacy omission");
            bool rejected=false;
            try{PlateTapRows(lh,1,drill,tap,native.Replace("M10","M10-RH"));}
            catch(InvalidDataException){rejected=true;}
            check(rejected,"TC-TAP-05 reject conflict");
        }
    }

    internal static void Run(Action<bool,string> assert){
        ThreadHandScheduleCases.Run(assert);
        CheckHandedLabels(assert);
        // TC-TAP-03. Require an independently verified through pilot and
        // full thread intent even if the wizard extends beyond the plate.
        var thin=new HoleDesign.Site("Thin",20,20,new HoleProfile(10,new[]{new Section(0,10,6.8,6.8)}));
        var throughTap=new HoleDesign.Record(thin,"Plate","R1",HoleDesign.Use.Thread,"T","6H",8,1.25,10);
        var partialTap=new HoleDesign.Record(thin,"Plate","R1",HoleDesign.Use.Thread,"T","6H",8,1.25,8);
        HoleDesign.Group(new[]{thin},new[]{throughTap},"Plate","R1");
        foreach(string kind in new[]{"swTapBlind","swTapBlindCosmeticThread"}){
            foreach(var (record,depth,size,grade,valid) in new[]{
                (throughTap,15d,"M8","6H",true),(throughTap,15d,"M8x1.25","6H",true),
                (partialTap,15d,"M8","6H",false),(throughTap,10d,"M8","6H",false),
                (throughTap,9d,"M8","6H",false),(throughTap,double.PositiveInfinity,"M8","6H",false),
                (throughTap,15d,"M8x1","6H",false),(throughTap,15d,"M8","5H",false)}){
                bool accepted=true;
                try{WizardTap.Check(kind,size,grade,8,depth,record,"Thin",null);}
                catch(InvalidDataException e) when(e.Message.StartsWith("H43 Thin ")){accepted=false;}
                assert(accepted==valid,"TC-TAP-03 "+kind+" "+size+" "+depth);
            }
        }
        var tap=new Spec(Classify(0,10,new[]{new Wall(20,20,6.8,0,10)}).Single().Size,throughTap);
        assert(tap.Type==Kind.Through && tap.ThreadDepth==10 && !Expected(tap,1).Contains("<HOLE-DEPTH>"),
            "TC-TAP-03 no blind depth on through tap");
        const string thinDrill="<MOD-DIAM><hw-tapdrldia><HOLE-DEPTH><hw-tapdrldepth>";
        const string thinThread="<hw-threaddesc>-6H<HOLE-DEPTH><hw-threaddepth>";
        const string thinText="M8-6H<HOLE-DEPTH>15.00";
        foreach(var (pilot,depth,valid) in new[]{
                (15d,10d,true),(15d,10.000000000000002d,true),(15d,9.999999999999998d,true),
                (15d,9.99999999d,false),(10d,10.000000000000002d,false),
                (double.NaN,10.000000000000002d,false),(10d,10d,false),(9d,10d,false),(15d,9.999999,false),
                (double.NaN,10d,false),(double.PositiveInfinity,10d,false)}){
            bool accepted=true;
            try{WizardTap.Check("swTapBlindCosmeticThread","M8","6H",8,depth,throughTap,"Thin",null,pilot);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("H43 Thin ")){accepted=false;}
            assert(accepted==valid,"TC-TAP-03 verified blind pilot "+pilot+" length "+depth);
        }
        var clamped=PlateTapRows(tap,1,thinDrill,thinThread,thinText.Replace("15","10"),10);
        assert(clamped.above=="" && clamped.center=="<hw-threaddesc>","TC-TAP-03 native length clamped at exit");
        var thinRows=PlateTapRows(tap,1,thinDrill,thinThread,thinText,15);
        assert(thinRows.above=="" && thinRows.center=="<hw-threaddesc>" &&
            PlateTapMatches(tap,1,"M8",thinRows.above,thinRows.center) &&
            !PlateTapMatches(tap,1,thinText,thinDrill,thinThread),"TC-TAP-03 live through descriptor");
        foreach(var (depth,desc,text) in new (double?,string,string)[]{
            (null,thinThread,thinText),(10,thinThread,thinText),(9,thinThread,thinText),
            (double.NaN,thinThread,thinText),(double.PositiveInfinity,thinThread,thinText),
            (16,thinThread,thinText),(15,thinThread.Replace("<hw-threaddepth>","15"),thinText),
            (15,thinThread,thinText.Replace("M8","M6")),(15,thinThread,thinText.Replace("15","19"))}){
            bool rejected=false;
            try{PlateTapRows(tap,1,thinDrill,desc,text,depth);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("H41 ")){rejected=true;}
            assert(rejected,"TC-TAP-03 reject stale or unbound blind depth "+depth);
        }
        const string pilotRow="<MOD-DIAM> <hw-thrutapdrldia> <hw-thru>";
        const string threadRow="<hw-threaddesc> - 6H <hw-thru>";
        foreach(var (n,p,designation) in new[]{
                (2d,.4,"M2"),(2.5,.45,"M2.5"),(3,.5,"M3"),(4,.7,"M4"),(5,.8,"M5"),(6,1,"M6"),
                (8,1.25,"M8"),(10,1.5,"M10"),(12,1.75,"M12"),(16,2,"M16"),(20,2.5,"M20"),(24,3,"M24"),
                (10,1.25,"M10X1.25"),(12,1.5,"M12X1.5")}){
            // Synthetic pilot, deliberately independent of the thread lookup.
            double d=n*.8;
            var site=new HoleDesign.Site("T",20,20,new HoleProfile(15,new[]{new Section(0,15,d,d)}));
            var record=new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,"T","6H",n,p,15);
            HoleDesign.Group(new[]{site},new[]{record},"Plate","R1");
            var size=new Spec(new Spec(Kind.Through,Side.Both,d,0,0),record);
            string nominal=designation.Split('X')[0];
            var (a,b)=PlateTapRows(size,4,pilotRow,threadRow,nominal+" - 6H 完全贯穿");
            assert(a=="" && b.Contains("<hw-threaddesc>") &&
                Expected(size,4)=="4X"+designation && LabelMatches(size,4,"4X"+designation,a,b),"TC-TAP-01 "+designation);
            foreach(string wrong in new[]{designation,"4X"+designation+"贯穿","4X"+designation+"-6H",
                    "4X"+designation+"<HOLE-DEPTH>15","4X"+designation+"X1.5","4X"+designation+"-LH"})
                assert(!LabelMatches(size,4,wrong,a,b),"TC-TAP-01 reject "+wrong);
            assert(!LabelMatches(size,4,"4X"+designation,a,b.Replace("<hw-threaddesc>",nominal)) &&
                !LabelMatches(size,4,"4X"+designation,"<hw-threaddesc>",b),"TC-TAP-01 reject overrides");
            if(designation!=nominal){
                var fine=PlateTapRows(size,1,pilotRow,threadRow,designation+" - 6H 贯穿");
                assert(fine.center=="<hw-threaddesc>" && LabelMatches(size,1,designation,"",fine.center) &&
                    !LabelMatches(size,1,nominal,"",fine.center),"TC-TAP-05 linked fine pitch");
            }
        }
        var tappedSite=new HoleDesign.Site("B",20,20,new HoleProfile(25,new[]{new Section(0,20,6.8,6.8)}));
        var blindTap=new Spec(new Spec(Kind.Blind,Side.Front,6.8,0,20),
            new HoleDesign.Record(tappedSite,"Plate","R1",HoleDesign.Use.Thread,"B","6H",8,1.25,16));
        var rows=PlateTapRows(blindTap,1,"<MOD-DIAM><hw-tapdrldia><HOLE-DEPTH><hw-tapdrldepth>",
            "<hw-threaddesc>-6H<HOLE-DEPTH><hw-threaddepth>","M8-6H<HOLE-DEPTH>16.00");
        string blindLabel="M8<HOLE-DEPTH>16底孔<MOD-DIAM>6.80<HOLE-DEPTH>20";
        assert(LabelMatches(blindTap,1,blindLabel,rows.above,rows.center) &&
            !LabelMatches(blindTap,1,blindLabel.Replace("16","20"),rows.above,rows.center) &&
            !LabelMatches(blindTap,1,blindLabel,rows.above.Replace("<hw-threaddepth>","16"),rows.center) &&
            !LabelMatches(blindTap,1,blindLabel,rows.above,rows.center.Replace("<hw-tapdrldepth>","20")),
            "TC-TAP-02 linked thread and drill depth");
        foreach(string wrong in new[]{"M8X1.25-6H贯穿","M8-6H-LH贯穿","M8-5H贯穿","M8-6H深15","M8X1-6H贯穿"}){
            bool blocked=false;
            try{PlateTapRows(tap,1,pilotRow,threadRow,wrong);}catch(InvalidDataException){blocked=true;}
            assert(blocked,"TC-TAP-03 ambiguous descriptor "+wrong);
        }
        // BM-02 / TC-ERR-01: no Wizard, specified tolerance or design record.
        // The same pilot diameter must not determine the use of a hole.
        var plain=Classify(0,15,new[]{new Wall(35,30,5,0,15),new Wall(90,30,6.8,15,0)});
        assert(plain.Length==2,"TC-ERR-01 count");
        foreach(var (x,d,n,p,printed) in new[]{(35,5d,6,1d,"5"),(90,6.8,8,1.25,"6.8")}){
            var hole=plain.Single(b=>b.X==x && b.Y==30);
            assert(hole.Size.Type==Kind.Through && hole.Size.Pilot==d &&
                hole.Size.Purpose==HoleDesign.Use.Plain && Expected(hole.Size,1)=="<MOD-DIAM>"+printed+"贯穿",
                "TC-ERR-01 plain "+printed);
            var site=new HoleDesign.Site("A",x,30,new HoleProfile(15,new[]{new Section(0,15,d,d)}));
            var record=new HoleDesign.Record(site,"Plate","R1",HoleDesign.Use.Thread,"T","6H",n,p,15);
            HoleDesign.Group(new[]{site},new[]{record},"Plate","R1");
            WizardTap.Check("swTapThruThreadThru","M"+n,"6H",n,0,record,"A",null);
            var threaded=new Spec(hole.Size,record);
            assert(threaded.Purpose==HoleDesign.Use.Thread && threaded.Nominal==n && threaded.Pitch==p,
                "BM-02 explicit design "+printed);
        }
        var plain68=plain.Single(b=>b.X==90).Size;
        foreach(string label in new[]{"<MOD-DIAM>6.80贯穿","<MOD-DIAM>6.800完全贯穿","<MOD-DIAM>6.8贯穿"}){
            assert(PlainThroughText(label)==Expected(plain68,1),"BM-02 exact decimal "+label);
            assert(new CutCallout(6.8,"<MOD-DIAM>","贯穿").Matches(plain68,1,label,"",""),"BM-02 linked "+label);
        }
        foreach(string label in new[]{"<MOD-DIAM>6.801贯穿","<MOD-DIAM>6.8H7贯穿","<MOD-DIAM>6.8.",
            "2X<MOD-DIAM>6.8贯穿","M8贯穿","<MOD-DIAM>6.8深15","<MOD-DIAM>6.8贯穿完全贯穿"})
            assert(!new CutCallout(6.8,"<MOD-DIAM>","贯穿").Matches(plain68,1,label,"",""),"BM-02 reject "+label);
        assert(PlainThroughText("4×<MOD-DIAM>5.00贯穿")=="4X<MOD-DIAM>5贯穿","BM-02 preserve count");
        // TC-ERR-02: catch both a mismatched record and a record which has
        // been edited to agree with the impossible diameter at the same site.
        HoleDesign.Site Pilot(double d)=>new HoleDesign.Site("B",130,40,
            new HoleProfile(15,new[]{new Section(0,15,d,d)}));
        foreach(double diameter in new[]{10.2,20}){
            var tag=new HoleDesign.Record(Pilot(diameter),"Plate","R1",HoleDesign.Use.Thread,"T","6H",12,1.75,15);
            bool blocked=false;
            try{HoleDesign.Group(new[]{Pilot(20)},new[]{tag},"Plate","R1");}
            catch(InvalidDataException e) when(e.Message.StartsWith("H20 ") &&
                e.Message.Contains("X=130") && e.Message.Contains("Y=40")){blocked=true;}
            assert(blocked,"TC-ERR-02 M12 on diameter 20");
        }
        // BM-01 / TC-HOLE-01 and 03. Use 3 mm of tip at included angle 118°.
        // The flat blind hole's 10 mm diameter is not a tip specification.
        double drill=6*Math.Tan(59*Math.PI/180);
        AxialProfiles.Wall Cut(double x,double start,double end,double a,double b)=>
            new AxialProfiles.Wall(new AxialProfiles.Ring(x,60,20-start,a),
                                   new AxialProfiles.Ring(x,60,20-end,b));
        var axes=AxialProfiles.Classify(20,0,new[]{
            Cut(30,0,20,6.6,6.6),Cut(70,0,12,10,10),Cut(110,12,15,drill,0),
            Cut(110,0,12,drill,drill),Cut(150,6.5,20,6.6,6.6),Cut(150,0,6.5,11,11)});
        assert(axes.Length==4,"TC-HOLE-03 coaxial merge");
        Spec At(double x)=>ForCallout(axes.Single(a=>a.X==x),true).Size;
        assert(Expected(At(30),1)=="<MOD-DIAM>6.6贯穿","TC-HOLE-01 through");
        assert(At(70).Type==Kind.Blind && At(70).Depth==12 && At(70).TipHeight==0,
            "TC-HOLE-01 flat");
        var tip=axes.Single(a=>a.X==110).Profile;
        assert(At(110).Type==Kind.Blind && At(110).Depth==12 && At(110).TipHeight==3 &&
            Math.Abs(tip.TipAngle-118)<1e-6 && tip.FullDepth==15 && tip.Remaining==5,"TC-HOLE-01 tip");
        assert(At(150).Type==Kind.Counterbore && At(150).Face==Side.Front &&
            At(150).Pilot==6.6 && At(150).Outer==11 && At(150).Depth==6.5,"TC-HOLE-03 counterbore");
    }
}
