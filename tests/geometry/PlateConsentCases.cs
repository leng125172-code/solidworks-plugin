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
