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
