using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;

internal static class TapDefinitionCases {
    internal static void Run(Action<bool,string> assert){
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"H13.properties"))
            .Select(l=>l.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
        var records=HoleSchedule.Read(k=>fields[k],"Plate",12).ToDictionary(r=>r.Site.Id);
        const string top="<MOD-DIAM> <hw-thruholedia> <hw-thru>";
        const string counter="<HOLE-SPOT><MOD-DIAM> <hw-cbdia> <HOLE-DEPTH> <hw-cbdepth>";
        const string sink="<HOLE-SINK><MOD-DIAM> <hw-csdia> X <hw-csang>";
        const string line="<MOD-DIAM> <hw-diam> ";
        foreach(var item in new[]{
            ("H01",new Spec(Kind.Through,Side.Both,8,0,0),"",line+"<hw-thru>"),
            ("H02",new Spec(Kind.Blind,Side.Front,10,0,12),"",line+"<HOLE-DEPTH> <hw-depth> 平底"),
            ("H04",new Spec(Kind.Counterbore,Side.Front,7,13,5),top,counter),
            ("H05",new Spec(Kind.Counterbore,Side.Rear,7,13,5),top,counter),
            ("H06",new Spec(Kind.Countersink,Side.Front,7,14,3.5),top,sink)}){
            var (id,shape,a,b)=item;
            var spec=new Spec(shape,records[id]);
            var label=Expected(spec,1);
            assert(spec.NeedsDefinition && LabelMatches(spec,1,label,a,b),id+" linked");
            var groups=NoteGroups(new[]{new BoreGeometry{X=15,Y=45,Size=spec}});
            var target=(15d,45d,spec.Face==Side.Rear?0d:20d,spec.HasMouth?spec.Outer:spec.Pilot,label,a,b);
            foreach(bool complete in new[]{true,false}){
                assert(MatchNotes(groups,new[]{target},20,0,complete).Count==1,id+" attached");
                var literal=target;
                literal.Item7=label;
                try{
                    MatchNotes(groups,new[]{literal},20,0,complete);
                    assert(false,id+" literal duplicate");
                }catch(InvalidDataException e){
                    assert(e.Message.StartsWith(id=="H06"?"H36 ":"H41 "),id+" rejected fixed variable");
                }
            }
            foreach(var key in new[]{"hw-diam","hw-depth","hw-thruholedia","hw-thru","hw-cbdia","hw-cbdepth","hw-csdia","hw-csang"}){
                var token="<"+key+">";
                if(!(a+b).Contains(token))continue;
                assert(!LabelMatches(spec,1,label,a.Replace(token,"7"),b.Replace(token,"7")),id+" literal "+key);
                assert(!LabelMatches(spec,1,label,a.Replace(token,token+token),b.Replace(token,token+token)),id+" repeated "+key);
            }
            if(!spec.HasMouth)continue;
            assert(LabelMatches(spec,2,Expected(spec,2),"2 x "+a,b),id+" native count prefix");
            assert(!LabelMatches(spec,2,Expected(spec,2),"3 x "+a,b),id+" wrong prefix");
            assert(!LabelMatches(spec,1,label,a,b==sink?counter:sink),id+" wrong mouth");
            assert(!LabelMatches(spec,1,label.Replace("反面","")+"反面",a,b),id+" wrong face placement");
        }
        // SW2021 extruded cuts carry the native diameter between prefix and suffix.
        foreach(var cutShape in new[]{
            (new Spec(Kind.Through,Side.Both,4,0,0),1,"","<MOD-DIAM>"," 贯穿"),
            (new Spec(Kind.Through,Side.Both,4,0,0),2,"","2 x <MOD-DIAM>"," 贯穿"),
            (new Spec(Kind.Blind,Side.Front,4,0,3),1,"","<MOD-DIAM>","<HOLE-DEPTH>3"),
            (new Spec(Kind.Counterbore,Side.Front,4,8,3),2,"2 x <MOD-DIAM>4 贯穿","<HOLE-SPOT><MOD-DIAM>","<HOLE-DEPTH>3"),
            (new Spec(Kind.Counterbore,Side.Rear,4,8,3),1,"<MOD-DIAM>4 贯穿","反面 <HOLE-SPOT><MOD-DIAM>","<HOLE-DEPTH>3")}){
            var (size,count,upper,prefix,suffix)=cutShape;
            var diameter=size.HasMouth?size.Outer:size.Pilot;
            var text=Expected(size,count);
            var actual=new CutCallout(diameter,prefix,suffix);
            assert(new CutCallout(diameter,prefix,suffix,true).Matches(size,count,text,upper,"")==
                (size.Type==Kind.Through),"stock profile allows through holes only");
            assert(actual.Matches(size,count,text,upper,""),"2021 extruded hole");
            assert(!default(CutCallout).Matches(size,count,text,upper,""),"needs dimension evidence");
            assert(!new CutCallout(diameter+.001,prefix,suffix).Matches(size,count,text,upper,""),"wrong native diameter");
            assert(!new CutCallout(diameter,prefix+"4",suffix).Matches(size,count,text,upper,""),"fixed diameter affix");
            assert(!new CutCallout(diameter,prefix,suffix+"1").Matches(size,count,text,upper,""),"stale depth");
            assert(!actual.Matches(size,count,text,upper,"4"),"extra lower data");
            assert(!actual.Matches(size,count,text+"1",upper,""),"stale display");
            var group=NoteGroups(Enumerable.Range(0,count).Select(i=>new BoreGeometry{X=i,Y=0,Size=size}).ToArray());
            var note=(0d,0d,size.Face==Side.Rear?0d:8d,diameter,text,upper,"",actual);
            assert(MatchNativeNotes(group,new[]{note},8,0,true).Count==1,"attached cut callout");
        }
        var flat=new Spec(new Spec(Kind.Blind,Side.Front,10,0,12),records["H02"]);
        var flatCut=new CutCallout(10,"<MOD-DIAM>","<HOLE-DEPTH>12");
        const string flatLabel="<MOD-DIAM>10<HOLE-DEPTH>12平底";
        assert(flatCut.FlatSource(flat,"","") && !flatCut.FlatSource(flat,"","平底"),"H02 fresh cut only");
        assert(flatCut.Matches(flat,1,flatLabel,"","平底"),"H02 explicit flat cut");
        foreach(var lower in new[]{"","平底平底","钻尖118°","平底钻尖118°"})
            assert(!flatCut.Matches(flat,1,flatLabel,"",lower),"H02 invalid qualifier "+lower);
        assert(!flatCut.Matches(flat,1,flatLabel.Replace("平底",""),"","平底"),"H02 absent from display");
        assert(!new CutCallout(10,"<MOD-DIAM>","<HOLE-DEPTH>11").FlatSource(flat,"",""),"H02 stale cut depth");
        assert(!new CutCallout(10,"<MOD-DIAM>","<HOLE-DEPTH>12",false,true).FlatSource(flat,"",""),"H02 cone");
        var conical=new Spec(new Spec(Kind.Countersink,Side.Front,7,14,3.5),records["H06"]);
        const string head="<MOD-DIAM>7 贯穿",mouth="<HOLE-SINK><MOD-DIAM>";
        var coneLabel=Expected(conical,1);
        var cone=new CutCallout(14,mouth," X 90°",false,true);
        assert(cone.Matches(conical,1,coneLabel,head,""),"H06 attached conical cut");
        assert(!cone.Matches(conical,1,coneLabel,"",""),"H06 missing pilot");
        assert(!cone.Matches(conical,1,coneLabel,head.Replace("7","8"),""),"H06 wrong pilot");
        assert(!cone.Matches(new Spec(new Spec(Kind.Countersink,Side.Front,7,14,4),records["H06"]),1,coneLabel,head,""),"H06 cone depth mismatch");
        foreach(var wrongCone in new[]{new CutCallout(14,mouth,"X90°"),new CutCallout(14,mouth,"X91°",false,true),
            new CutCallout(13,mouth,"X90°",false,true),new CutCallout(14,"反面"+mouth,"X90°",false,true)})
            assert(!wrongCone.Matches(conical,1,coneLabel,head,""),"H06 wrong cone evidence");
        var rearBore=new Spec(new Spec(Kind.Counterbore,Side.Rear,7,13,5),records["H05"]);
        var rearGroups=NoteGroups(new[]{new BoreGeometry{X=15,Y=45,Size=rearBore}});
        var rearPilot=RearPilotRow(rearBore,records["H05"].Site.Profile);
        assert(rearPilot=="<MOD-DIAM>7 贯穿","H05 measured through row");
        foreach(var wrong in new[]{"H01","H02","H04","H06","H07","H08","H10","H12"}){
            try{RearPilotRow(rearBore,records[wrong].Site.Profile);assert(false,"wrong rear profile "+wrong);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("H47 "),"reject mismatch "+wrong);}
        }
        var full=(15d,45d,0d,13d,Expected(rearBore,1),rearPilot,"",
            new CutCallout(13,"反面 <HOLE-SPOT> <MOD-DIAM>","<HOLE-DEPTH>5"));
        assert(MatchNativeNotes(rearGroups,new[]{full},20,0,true).Count==1,"H05 single rear callout");
        for(int i=0;i<6;i++){
            var bad=full;
            if(i==0)bad.Item3=20;
            if(i==1)bad.Item6="<MOD-DIAM>8 贯穿";
            if(i==2)bad.Item5=bad.Item5.Replace("反面","");
            if(i==3)bad.Item8=new CutCallout(13,"反面 <HOLE-SPOT> <MOD-DIAM>","<HOLE-DEPTH>6");
            if(i==4)bad.Item8=default;
            if(i==5)bad.Item5=bad.Item5.Replace("贯穿","");
            try{MatchNativeNotes(rearGroups,new[]{bad},20,0,true);assert(false,"invalid combined rear");}
            catch(InvalidDataException){assert(true,"reject stale or wrong-face callout");}
        }
        var rearLabel="反面<MOD-DIAM>13<HOLE-DEPTH>5";
        var incompleteRear=(15d,45d,0d,13d,rearLabel,"","",
            new CutCallout(13,"反面 <MOD-DIAM>","<HOLE-DEPTH>5"));
        foreach(bool complete in new[]{false,true}){
            try{
                MatchNativeNotes(rearGroups,new[]{incompleteRear},20,0,complete);
                assert(false,"H05 missing through pilot");
            }catch(InvalidDataException e){
                assert(e.Message.StartsWith("H41 X=15 Y=45 "),"H05 locate missing pilot");
            }
        }
        var small=(15d,45d,20d,7d,"<MOD-DIAM>7贯穿","","",new CutCallout(7,"<MOD-DIAM>","贯穿"));
        foreach(bool complete in new[]{false,true}){
            assert(MatchNativeNotes(rearGroups,new[]{small,incompleteRear},20,0,complete).Count==1,"H05 linked rim pair");
            assert(MatchNativeNotes(rearGroups,new[]{incompleteRear,small},20,0,complete).Count==1,"H05 pair order");
            for(int i=0;i<5;i++){
                var bad=small;
                if(i==0)bad.Item1+=.1;
                if(i==1)bad.Item3=0;
                if(i==2)bad.Item4=8;
                if(i==3)bad.Item8=default;
                if(i==4)bad.Item5="<MOD-DIAM>7";
                try{MatchNativeNotes(rearGroups,new[]{incompleteRear,bad},20,0,complete);assert(false,"H05 invalid pair");}
                catch(InvalidDataException){assert(true,"H05 reject unrelated pilot");}
            }
        }
        var pin=new Spec(new Spec(Kind.Through,Side.Both,8,0,0),records["H09"]);
        var through=new Spec(new Spec(Kind.Through,Side.Both,8.5,0,0),records["H10"]);
        var blind=new Spec(new Spec(Kind.Blind,Side.Front,8.5,0,16,2.553658),records["H11"]);

        const string straight="<MOD-DIAM> <hw-diam> <hw-thru>",fit="销孔配合H7";
        const string pinLabel="<MOD-DIAM>8贯穿销孔配合H7";
        var pinCut=new CutCallout(8,"<MOD-DIAM>","贯穿"+fit);
        assert(new CutCallout(8,"<MOD-DIAM>","贯穿").PinSource(pin,"",""),"H09 native cut source");
        assert(pinCut.Matches(pin,1,pinLabel,"",""),"H09 linked cut with scheduled fit");
        assert(!pinCut.Matches(pin,2,pinLabel,"",""),"H09 cut wrong count");
        assert(!pinCut.Matches(pin,1,pinLabel,"8",""),"H09 extra diameter");
        assert(!pinCut.Matches(through,1,pinLabel,"",""),"H09 no thread substitution");
        assert(!new CutCallout(8,"<MOD-DIAM>","贯穿销孔配合H8").Matches(pin,1,pinLabel,"",""),"H09 wrong fit");
        assert(!new CutCallout(8.1,"<MOD-DIAM>","贯穿").PinSource(pin,"",""),"H09 stale axis size");
        assert(!new CutCallout(8,"<MOD-DIAM>8","贯穿").PinSource(pin,"",""),"H09 literal diameter");
        assert(ValidDefinition(pin,straight,fit) && LabelMatches(pin,1,pinLabel,straight,fit),"H09 linked pin");
        assert(!ValidDefinition(pin,straight.Replace("<hw-diam>","8"),fit),"H09 static diameter");
        assert(!ValidDefinition(pin,straight.Replace("<hw-thru>","贯穿"),fit),"H09 static extent");
        foreach(string wrong in new[]{"<MOD-DIAM>8贯穿",pinLabel.Replace("H7","H8"),pinLabel.Replace("8","9")})
            assert(!LabelMatches(pin,1,wrong,straight,fit),"H09 fit and linked diameter required");

        const string tap="<hw-threaddesc> - 6H <hw-thru>";
        const string pilot="<MOD-DIAM> <hw-thrutapdrldia> <hw-thru>";
        const string tapLabel="M10X1.5-6H贯穿",pilotLabel="<MOD-DIAM>8.5贯穿";
        const string bottomTap="<hw-threaddesc> - 6H <HOLE-DEPTH> <hw-threaddepth>";
        const string bottomPilot="<MOD-DIAM> <hw-tapdrldia> <HOLE-DEPTH> <hw-tapdrldepth>";
        const string bottomTapLabel="M10X1.5-6H<HOLE-DEPTH>12",bottomPilotLabel="<MOD-DIAM>8.5<HOLE-DEPTH>16";
        const string tip="钻尖118°";
        var central=CenterTap(through,pilot,tap,"M10 - 6H 完全贯穿");
        assert(central=="<hw-threaddesc>X1.5 - 6H <hw-thru>","pitch from schedule");
        var shown="<MOD-DIAM>8.50完全贯穿M10X1.5-6H完全贯穿";
        assert(LabelMatches(through,1,shown,pilot,central),"central tap and localized precision");
        assert(!LabelMatches(through,1,shown.Replace("8.50","8.51"),pilot,central),"pilot mismatch");
        assert(!LabelMatches(through,1,shown,pilot,central.Replace("1.5","1.25")),"wrong scheduled pitch");
        assert(CenterTap(through,pilot,tap,"M10X1.5-6H贯穿")==null,"no double pitch");
        assert(CenterTap(pin,pilot,tap,"M10-6H贯穿")==null,"no pin substitution");
        assert(CenterTap(through,pilotLabel,tap,"M10-6H贯穿")==null,"reject literal pilot");
        foreach(var item in new[]{(through,pilot,tap,pilotLabel,tapLabel,""),
                                   (blind,bottomPilot,bottomTap,bottomPilotLabel,bottomTapLabel,tip)}){
            var (size,drillRow,tapRow,drillText,tapText,suffix)=item;
            var rows=ThreadRows(size,drillRow,tapRow,"M10 - 6H");
            var lower=LowerDefinition(rows.thread,rows.pilot,"");
            var display=tapText+"底孔"+drillText+suffix;
            assert(rows.thread==tapRow.Replace("desc>","desc>X1.5") && lower==rows.pilot &&
                   lower.Contains(drillRow) && LabelMatches(size,1,display,rows.thread,lower),"native thread above linked pilot");
            assert(!LabelMatches(size,1,display.Replace("底孔",""),rows.thread,lower) &&
                   !LabelMatches(size,1,display,rows.thread,lower.Replace("底孔","")) &&
                   !LabelMatches(size,1,display,rows.thread,lower.Replace("8.5","8").Replace("<MOD-DIAM>","")) &&
                   !LabelMatches(size,1,drillText+tapText+suffix,rows.thread,lower),"reject wrong row or pilot definition");
            assert(LowerDefinition(drillRow,tapRow,suffix)==tapRow+suffix,"retain existing pilot-first definitions");
            bool rejected=false;
            try{ThreadRows(size,drillText,tapRow,"M10 - 6H");}catch(InvalidDataException){rejected=true;}
            assert(rejected,"cannot swap unlinked pilot");
        }
        var drilled=new Spec(new Spec(Kind.Blind,Side.Front,8,0,12,2.403442),records["H03"]);
        const string drill="<MOD-DIAM> <hw-diam> <HOLE-DEPTH> <hw-depth>";
        const string printed="<MOD-DIAM>8<HOLE-DEPTH>12钻尖118°";
        var rawDrill=new CutCallout(8,"<MOD-DIAM>","<HOLE-DEPTH>12");
        var cutDrill=new CutCallout(8,"<MOD-DIAM>","<HOLE-DEPTH>12"+tip);
        assert(rawDrill.DrillCut(drilled,1,"","",false),"H03 straight cut depth");
        assert(cutDrill.Matches(drilled,1,printed,"",""),"H03 cut with measured tip");
        assert(!rawDrill.Matches(drilled,1,printed,"",""),"H03 missing angle");
        assert(!cutDrill.Matches(drilled,1,printed,"",tip),"H03 duplicate angle");
        assert(!cutDrill.Matches(blind,1,printed,"",""),"H03 excludes tapped pilot");
        foreach(var d in new[]{"14.403442","11.99","12钻尖118°","0",""})
            assert(!new CutCallout(8,"<MOD-DIAM>","<HOLE-DEPTH>"+d).DrillCut(drilled,1,"","",false),"H03 reject stale depth "+d);
        assert(drilled.NeedsDefinition && LabelMatches(drilled,1,printed,"",drill+" "+tip),"H03 lower row");
        assert(LabelMatches(drilled,1,printed,drill,tip),"H03 upper row");
        foreach(var bad in new[]{drill.Replace("<hw-diam>","8")+tip,drill.Replace("<hw-depth>","12")+tip,
                                  drill,drill+tip+tip,drill+"钻尖120°",tip,null})
            assert(!LabelMatches(drilled,1,printed,"",bad),"H03 reject unlinked or conflicting drill");
        foreach(var bad in new[]{printed.Replace("12","14.403442"),"反面"+printed,"2X"+printed})
            assert(!LabelMatches(drilled,1,bad,"",drill+tip),"H03 total depth, side or count");
        assert(!LabelMatches(drilled,1,printed,drill,drill+tip),"H03 duplicate native definition");
        var m12=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"M12.properties"))
            .Select(l=>l.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
        var tapped=HoleSchedule.Read(k=>m12[k],"TapPlate",4);
        var coarse=new Spec(new Spec(Kind.Through,Side.Both,10.2,0,0),tapped[0]);
        var bottom=new Spec(new Spec(Kind.Blind,Side.Front,10.2,0,18,5.1/Math.Tan(59*Math.PI/180)),tapped[1]);
        var fine=new Spec(new Spec(Kind.Through,Side.Both,10.5,0,0),tapped[2]);
        var plain=new Spec(new Spec(Kind.Through,Side.Both,12,0,0),tapped[3]);
        const string coarseText="M12X1.75-6H贯穿",fineText="M12X1.5-6H贯穿";
        var drillGroups=NoteGroups(new[]{new BoreGeometry{X=75,Y=75,Size=drilled}});
        foreach(bool complete in new[]{false,true}){
            var mark=(75d,75d,20d,8d,printed,"",drill+" "+tip);
            assert(MatchNotes(drillGroups,new[]{mark},20,0,complete).Count==1,"H03 linked existing callout");
            mark.Item7=mark.Item7.Replace("<hw-depth>","12");
            try{
                MatchNotes(drillGroups,new[]{mark},20,0,complete);
                assert(false,"H03 literal depth accepted during inspection");
            }catch(InvalidDataException e){assert(e.Message.StartsWith("H41 "),"H03 unlinked note rejected");}
        }
        const string bottomText="M12X1.75-6H<HOLE-DEPTH>14<MOD-DIAM>10.2<HOLE-DEPTH>18钻尖118°";
        assert(LabelMatches(coarse,1,coarseText,tap,"") && LabelMatches(fine,1,fineText,tap,""),
            "M12 through pitches read from design");
        assert(!LabelMatches(coarse,1,fineText,tap,"") && !LabelMatches(fine,1,coarseText,tap,""),
            "M12 pitches cannot be swapped");
        assert(LabelMatches(bottom,1,bottomText,bottomTap,bottomPilot+tip) &&
            !LabelMatches(bottom,1,bottomText.Replace("14","18"),bottomTap,bottomPilot+tip),
            "M12 blind thread depth independent from pilot");
        assert(!LabelMatches(coarse,1,coarseText.Replace("6H","6g"),tap,"") &&
            !LabelMatches(coarse,1,coarseText,"M12X1.75-6H<hw-thru>",""),
            "external class and literal thread blocked");
        assert(LabelMatches(plain,1,"<MOD-DIAM>12贯穿",straight,"") &&
            !LabelMatches(plain,1,coarseText,tap,""),"plain diameter 12 is not an M12 thread");
        foreach(string invalid in new[]{"6g","6h",""}){
            try{
                HoleSchedule.Read(k=>m12[k].Replace("|6H|","|"+invalid+"|"),"TapPlate",4);
                assert(false,"external or missing class accepted for hole");
            }catch(InvalidDataException){assert(true,"M12 class rejected");}
        }
        assert(ValidDefinition(through,tap,"") && LabelMatches(through,1,tapLabel,tap,""),"H10 single thread line");
        assert(!ValidDefinition(through,pilot,""),"H10 pilot alone");
        assert(!ValidDefinition(blind,bottomTap,tip),"H11 missing pilot");
        foreach(bool gb in new[]{true,false}){
            string u=gb?tap:pilot,l=gb?pilot:tap;
            string text=gb?tapLabel+pilotLabel:pilotLabel+tapLabel;
            assert(ValidDefinition(through,u,l) && LabelMatches(through,1,text,u,l),"H10 two linked lines");
            assert(!LabelMatches(through,1,text,l,u),"H10 inconsistent display order");
            assert(LabelMatches(through,2,"2X"+text,u,l) && !LabelMatches(through,2,text,u,l),"H10 quantity");
            foreach(string wrong in new[]{pilotLabel,text.Replace("1.5","1.25"),text.Replace("8.5","8"),
                    text.Replace("6H","5H"),text.Replace("贯穿",""),text+"贯穿"})
                assert(!LabelMatches(through,1,wrong,u,l),"H10 wrong thread or pilot label");
            foreach(var sub in new[]{("<hw-threaddesc>","M10X1.5"),("<hw-thrutapdrldia>","8.5"),
                    ("<hw-thru>","贯穿"),("6H","5H"),("<hw-thrutapdrldia>","<hw-tapdrldia>")})
                assert(!ValidDefinition(through,u.Replace(sub.Item1,sub.Item2),l.Replace(sub.Item1,sub.Item2)),
                    "H10 lost link "+sub.Item1);

            u=gb?bottomTap:bottomPilot;
            l=(gb?bottomPilot:bottomTap)+" "+tip;
            text=(gb?bottomTapLabel+bottomPilotLabel:bottomPilotLabel+bottomTapLabel)+tip;
            assert(ValidDefinition(blind,u,l) && LabelMatches(blind,1,text,u,l),"H11 linked depths in template order");
            assert(!LabelMatches(blind,1,(gb?bottomPilotLabel+bottomTapLabel:bottomTapLabel+bottomPilotLabel)+tip,u,l),
                "H11 inconsistent display order");
            foreach(string wrong in new[]{text.Replace("12","16"),text.Replace("16","12"),text.Replace("8.5","8"),
                    text.Replace("118","120"),text.Replace(tip,""),text.Replace("6H","6G"),text.Replace("M10","M12")})
                assert(!LabelMatches(blind,1,wrong,u,l),"H11 wrong geometry or design label");
            foreach(var sub in new[]{("<hw-threaddesc>","M10X1.5"),("<hw-threaddepth>","12"),
                    ("<hw-tapdrldia>","8.5"),("<hw-tapdrldepth>","16"),("<hw-threaddepth>","<hw-tapdrldepth>"),
                    ("<hw-tapdrldepth>","<hw-threaddepth>"),("<hw-threaddepth>","<hw-thru>"),("6H","5H")})
                assert(!ValidDefinition(blind,u.Replace(sub.Item1,sub.Item2),l.Replace(sub.Item1,sub.Item2)),
                    "H11 lost link "+sub.Item1);
        }
    }
}
