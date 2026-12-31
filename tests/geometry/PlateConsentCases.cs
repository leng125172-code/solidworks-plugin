using System;
using System.IO;
using SWOffline.Layout;

internal static class PlateConsentCases {
    internal static void Run(Action<bool,string> assert){
        void Denied(Action action,string code){
            try{action();}
            catch(InvalidDataException ex) when(ex.Message.StartsWith(code+" ",StringComparison.Ordinal)){
                assert(true,code);
                return;
            }
            throw new Exception("missing plate guard "+code);
        }
        const string part=@"C:\sample\fixture.SLDPRT";
        var drawing=PlatePrompts.Existing("主视图",12,0,false,true,"GB-A3",.75,"");
        var partDialog=PlatePrompts.NewPart("demo.SLDPRT","GB-A4","1:2",4,2,"","请核对标题栏。");
        foreach(var prompt in new[]{drawing,partDialog}){
            assert(prompt.Contains("左边为 X 零点") && prompt.Contains("下边为 Y 零点") &&
                prompt.Contains(PlatePrompts.Annotate) && prompt.Contains(PlatePrompts.Preview) &&
                prompt.Contains("不能用插件另存") && prompt.EndsWith(PlatePrompts.Next),"datum, scope and next step");
        }
        assert(drawing.Contains("12 个圆孔") && drawing.Contains("保留原图") && drawing.Contains("设计清单"),
            "existing drawing preserves original and explains schedule");
        assert(partDialog.Contains("demo.SLDPRT") && partDialog.Contains("GB-A4") && partDialog.Contains("1:2"),
            "new drawing identifies input, template and scale");
        var noHoles=PlatePrompts.Existing("主视图",0,3,false,false,"GB-A4",.75,"");
        assert(noHoles.Contains("3 个腰形通槽") && !noHoles.Contains("孔注") && !noHoles.Contains("不能用插件另存"),
            "slot-only sheet has no unsupported hole choices");
        assert(PlatePrompts.Added(8,5,1,0,false,1).Contains("孔注 1 项") &&
            !PlatePrompts.Added(8,5,1,0,false,1).Contains("槽宽"),"do not report irrelevant features");
        assert(PlateConsent.PreviewReason.Contains(PlatePrompts.Discard) &&
            PlateConsent.PreviewReason.Contains(PlatePrompts.Annotate),"coordinate-only recovery specifies both actions");
        PlateConsent.CheckCoverage("无孔板",0,false);
        PlateConsent.CheckCoverage("主视",7,true);
        Denied(()=>PlateConsent.CheckCoverage("主视",7,false),"H42");
        PlateConsent.CheckMark("主视",true,7,true,false);
        PlateConsent.CheckMark("侧视",false,7,false,false);
        PlateConsent.CheckMark("槽",true,0,false,true);
        Denied(()=>PlateConsent.CheckMark("空板",true,0,true,false),"H11");
        foreach(string name in new[]{"侧视","轴测","剖面"}){
            Denied(()=>PlateConsent.CheckMark(name,false,7,true,false),"H12");
            Denied(()=>PlateConsent.CheckMark(name,false,7,false,true),"H12");
        }
        Denied(()=>PlateConsent.CheckMark("主视",true,7,false,true),"H12");
        PlateConsent.Side(true,"主视");
        Denied(()=>PlateConsent.Side(false,"主视"),"V17");
        Denied(()=>new PlateConsent("","A",0,false),"V18");
        foreach(int holes in new[]{0,1,7,12}){
            foreach(bool notes in new[]{false,true}){
                var scope=new PlateConsent(part,"A",holes,notes);
                scope.Check(part,"A","A",false,holes,false);
                assert(scope.CoordinatesOnly==(holes!=0 && !notes),"preview eligibility");
                void Export()=>scope.Check(part.ToUpperInvariant(),"A","A",false,holes,true);
                if(scope.CoordinatesOnly){
                    Denied(Export,"H21");
                    Denied(()=>scope.Check(part,"A","A",false,0,true),"H21");
                }else Export();
                Denied(()=>scope.Check(part+".bak","A","A",false,holes,false),"V18");
                Denied(()=>scope.Check(part,"B","B",false,holes,false),"V18");
                Denied(()=>scope.Check(part,"A","B",false,holes,false),"V18");
                Denied(()=>scope.Check(part,"A","A",true,holes,false),"V18");
                Denied(()=>scope.Check(part,"A","A",false,holes+1,false),"V18");
            }
        }
        Denied(()=>new PlateConsent(part,"A",0,false).Check(part,"A","A",false,1,true),"H21");
        string[] approved={"front|x|20|1|3","side|t|8|2|4"};
        PlateConsent.Unchanged(approved,(string[])approved.Clone());
        Denied(()=>PlateConsent.Unchanged(approved,new[]{approved[0]}),"V19");
        Denied(()=>PlateConsent.Unchanged(approved,new[]{approved[0],"side|t|8|2|5"}),"V19");
        Denied(()=>PlateConsent.Unchanged(null,approved),"V19");
    }
}
