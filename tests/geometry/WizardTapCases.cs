using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class WizardTapCases {
    internal static void Run(Action<bool,string> assert){
        foreach(var counts in new[]{(0,0),(0,2),(2,2),(1,0),(3,2),(-1,0)}){
            bool rejected=false;
            try{WizardTap.CheckCount("Front",counts.Item1,counts.Item2);}
            catch(InvalidDataException e) when(e.Message.StartsWith("H44 ") && e.Message.Contains("Front")){rejected=true;}
            assert(rejected==(counts.Item1<0 || counts.Item1>counts.Item2),"cosmetic thread count "+counts);
        }
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"M12.properties"))
            .Select(line=>line.Split('=')).ToDictionary(pair=>pair[0],pair=>pair[1]);
        var plate=HoleSchedule.Read(k=>fields[k],"TapPlate",4).ToDictionary(r=>r.Site.Id);
        var coarse=plate["T1"];
        var blind=plate["T2"];
        var fine=plate["T3"];
        var plain=plate["P1"];
        const string full="swTapThruThreadThru",through="swTapThru",bottom="swTapBlindCosmeticThread";
        void Check(bool expected,string label,string kind,HoleDesign.Record record,double depth,
                   string size="M12x1.75",string grade="6H",double nominal=12,bool? end=null){
            string location=record?.Site.Id??"X20 Y30";
            try{
                WizardTap.Check(kind,size,grade,nominal,depth,record,location,end);
            }catch(InvalidDataException ex) when(!expected){
                assert(ex.Message.StartsWith("H43 "+location+" ",StringComparison.Ordinal),label);
                return;
            }
            assert(expected,label);
        }

        const string cosmetic="swTapThruCosmeticThread";
        var partialTap=new HoleDesign.Record(coarse.Site,coarse.Configuration,coarse.Revision,
            HoleDesign.Use.Thread,"TAP-A","6H",12,1.75,14);
        Check(true,"explicit cosmetic through end",cosmetic,coarse,0,end:true);
        Check(false,"zero without thread end",cosmetic,coarse,0);
        Check(false,"zero with blind end",cosmetic,coarse,0,end:false);
        Check(false,"full cosmetic vs partial design",cosmetic,partialTap,0,end:true);
        Check(false,"full wizard vs partial design",full,partialTap,0);
        Check(false,"full cosmetic contradictory numeric depth",cosmetic,coarse,14,end:true);
        Check(true,"partial cosmetic on through pilot",cosmetic,partialTap,14,end:false);
        Check(true,"explicit thread through all",full,coarse,0);
        Check(true,"through pilot tapped to plate thickness",through,coarse,24);
        Check(true,"blind tap depth excludes 18 mm drill wall and tip",bottom,blind,14,"M12 × 1.75");
        Check(true,"explicit fine pitch",through,fine,24,"M12x1.5");
        Check(true,"localized fine pitch","swTapThruCosmeticThread",fine,24,"M12X1,5");
        Check(true,"size without pitch keeps the fine design pitch",through,fine,24,"M12");
        Check(true,"ordinary hole without schedule","swHoleThru",null,0,"","",0);
        Check(true,"ordinary hole with schedule","swHoleThru",plain,0,"","",0);
        Check(false,"ordinary wizard hole contradicts tap record","swHoleThru",coarse,0,"","",0);
        Check(false,"missing design even with full thread size",full,null,0);
        var noBasis=new HoleDesign.Record(coarse.Site,coarse.Configuration,coarse.Revision,
            HoleDesign.Use.Thread," ","6H",12,1.75,24);
        Check(false,"blank design basis",full,noBasis,0);
        Check(false,"full thread cannot override conflicting depth",full,coarse,14);
        Check(false,"ordinary diameter 12 is not a tap",full,plain,0);
        Check(false,"pipe thread cannot use metric record","swPipeTapThru",coarse,24);
        Check(false,"unknown wizard type","swUnrecognized",coarse,24);
        Check(false,"blind design on through feature",full,blind,0);
        Check(false,"through design on blind feature",bottom,coarse,24);
        Check(false,"coarse record with fine pitch",through,coarse,24,"M12x1.5");
        Check(false,"fine record with coarse pitch",through,fine,24);
        Check(false,"nominal text contradicts measured nominal",through,coarse,24,"M10x1.75");
        foreach(var grade in new[]{"6g","5H","",null})
            Check(false,"mismatched grade "+grade,through,coarse,24,grade:grade);
        foreach(double diameter in new[]{10.2,10,0,double.NaN,double.PositiveInfinity})
            Check(false,"wrong wizard nominal "+diameter,through,coarse,24,nominal:diameter);
        foreach(double depth in new[]{0,12,18,24,double.NaN,double.PositiveInfinity})
            Check(false,"invalid blind thread depth "+depth,bottom,blind,depth);
        foreach(double depth in new[]{0,14,23.9,24.1,double.NaN,double.PositiveInfinity})
            Check(false,"through pilot with mismatched tap depth "+depth,through,coarse,depth);
    }
}
