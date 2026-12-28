using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class UndercutDesignCases {
    internal static void Run(Action<bool,string> assert){
        var data=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"undercut-sections.csv"))
            .Skip(1).Select(line=>line.Split(',')).ToLookup(row=>row[0]);
        foreach(var shape in new[]{"tee","dovetail"}){
            var rows=data[shape];
            bool tee=shape=="tee";
            double Num(string[] row,int index)=>double.Parse(row[index],CultureInfo.InvariantCulture);
            Point[] End(string id,double shift)=>rows.Where(r=>r[1]==id).OrderBy(r=>Num(r,2))
                .Select(r=>new Point(Num(r,4)+shift,Num(r,5)-3.75)).ToArray();
            UndercutProfile Load(double shift)=>new UndercutProfile(rows.Min(r=>Num(r,3)),rows.Max(r=>Num(r,3)),
                End("0",shift),End("1",shift),rows.Select(r=>Num(r,6)).Distinct().Single());
            var p=Load(0);
            string record=tee?"1|Plate|R1|D1|tee|Z+|X|66|40|16|20|10|11|20|6":
                "1|Plate|R1|D2|dovetail|Z+|X|66|40|16|20|12|8|60";
            var example=File.ReadLines(Path.Combine(AppContext.BaseDirectory,tee?"G02.properties":"G03.properties")).Single();
            assert(example=="SWP_Undercut="+record,shape+" example property");
            var cut=LayeredSections.Undercut(p);
            var busy=new Footprint(new Point(110,140),180,170,0);
            var layout=DrillLayout.Plan(new[]{cut},16,new[]{busy},420,297,null,1);
            assert(layout!=null && layout.Length==1 && !busy.Conflicts(layout[0].Box,5) &&
                DrillLayout.Printable(cut,16,layout[0].Scale),shape+" reserve readable section");
            assert(DrillLayout.Plan(new[]{cut},16,new[]{new Footprint(new Point(210,148.5),420,297,0)},
                420,297,null,1)==null,shape+" blocked section");
            var summary=UndercutDesign.Verify(p,"Plate",record);
            assert(new[]{"Plate","R1","Z+","沿 X","20 mm",tee?"颈深 6 mm":"槽底夹角 60°",tee?"D1":"D2"}
                .All(x=>summary.Contains(x)),shape+" design summary");
            assert(UndercutDesign.Verify(Load(-82.25),"Plate",record)==summary,shape+" Y datum translation");
            void Reject(string text,string reason){
                try{UndercutDesign.Verify(p,"Plate",text);}
                catch(InvalidDataException e){assert(e.Message.StartsWith("G46 ",StringComparison.Ordinal),shape+" "+reason);return;}
                assert(false,shape+" accepted "+reason);
            }
            string Changed(int i,string value){
                var fields=record.Split('|');
                fields[i]=value;
                return string.Join("|",fields);
            }
            foreach(var bad in new[]{null,"",record+"|",record+"\n",Changed(0,"2"),Changed(1,"Other"),
                Changed(2,""),Changed(3,"?"),Changed(4,tee?"dovetail":"tee"),Changed(5,"Z-"),Changed(6,"Y"),
                Changed(7,"6.6e1"),Changed(8,"40,0"),Changed(9,"NaN"),Changed(10,"0"),Changed(11,"10.0000001"),
                Changed(13,tee?"10":"120"),Changed(13,tee?"6":"30")})
                Reject(bad,"invalid design "+bad);
            for(int i=7;i<record.Split('|').Length;i++)Reject(Changed(i,"99"),"wrong measurement "+i);
        }
    }
}
