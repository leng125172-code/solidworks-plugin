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
        var pin=new Spec(new Spec(Kind.Through,Side.Both,8,0,0),records["H09"]);
        var through=new Spec(new Spec(Kind.Through,Side.Both,8.5,0,0),records["H10"]);
        var blind=new Spec(new Spec(Kind.Blind,Side.Front,8.5,0,16,2.553658),records["H11"]);

        const string straight="<MOD-DIAM> <hw-diam> <hw-thru>",fit="销孔配合H7";
        const string pinLabel="<MOD-DIAM>8贯穿销孔配合H7";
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
