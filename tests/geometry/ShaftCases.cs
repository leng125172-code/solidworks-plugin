using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Band=SWOffline.Layout.ShaftProfile.Band;

internal static class ShaftCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action act,string label){
            try{act();}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("J01 ",StringComparison.Ordinal)){
                assert(true,label);return;
            }
            assert(false,label);
        }
        bool Local(int main,int local,int other)=>ShaftProfile.UseDetail("槽宽",true,main,local,other);
        assert(Local(0,0,0) && Local(0,1,0) && !Local(1,0,0) &&
            !ShaftProfile.UseDetail("轴径",false,0,0,0),"respect existing owner");
        foreach(var counts in new[]{(1,1,0),(0,2,0),(2,0,0),(0,0,1)}){
            try{Local(counts.Item1,counts.Item2,counts.Item3);assert(false,"duplicate or unrelated view");}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("J05 "),"specific owner rejection");}
        }
        foreach(var sym in new[]{"<MOD-DIAM>","Ø","⌀"})
            assert(NominalText.PlainStock(new[]{sym,"29,00"},.029,true) &&
                NominalText.PlainStock(new[]{sym+"29"},.029,true),"plain diameter "+sym);
        foreach(var parts in new[]{new[]{"29"},new[]{"Ø28"},new[]{"Ø29贯穿"},new[]{"Ø2","9"},
            new[]{"Ø29","H7"},new[]{"R29"},new[]{"Ø29","±1"},new[]{"Ø29","贯穿"}})
            assert(!NominalText.PlainStock(parts,.029,true),"unsafe diameter "+string.Join("/",parts));
        assert(NominalText.PlainStock(new[]{"2.0"},.002,false) &&
            !NominalText.PlainStock(new[]{"2贯穿"},.002,false) &&
            !NominalText.PlainStock(new[]{"Ø2"},.002,false),"plain width");
        var csv=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"shaft-bands.csv"));
        assert(csv[0]=="case,start,end,diameter,volume" && csv.Length==16,"STEP band fixture schema");
        var rows=csv.Skip(1).Select(s=>s.Split(',')).ToLookup(a=>a[0]);
        double Number(string value)=>double.Parse(value,CultureInfo.InvariantCulture);
        foreach(var sample in new[]{
            (id:"clip",purpose:"CLIP",label:"外卡簧槽",stations:"56,32;58,29;66,32"),
            (id:"relief",purpose:"RELIEF",label:"轴肩退刀槽",stations:"20,40;24,24;66,28"),
            (id:"oil",purpose:"OIL",label:"环形油槽",stations:"12,32;15,29;25,32;28,29;38,32;41,29;51,32;54,29;66,32")
        }){
            var bands=rows[sample.id].Select(r=>new Band(Number(r[1]),Number(r[2]),Number(r[3]))).ToArray();
            var volume=rows[sample.id].Select(r=>Number(r[4])).Distinct().Single();
            var shaft=new ShaftProfile(66,volume,bands.Reverse().ToArray());
            string record="V1|A|R2|"+sample.purpose+"|"+sample.stations;
            assert(shaft.Bind("A",record)==sample.label,"verified design purpose "+sample.id);
            bool clip=sample.id=="clip",oil=sample.id=="oil",relief=sample.id=="relief";
            for(int index=0;index<shaft.Grooves.Length;index++){
                var groove=shaft.Grooves[index];
                var width=shaft.Dimensions().Single(d=>d.Role==$"槽 {index+1} 宽");
                var diameter=shaft.Dimensions().Single(d=>d.Role==$"槽 {index+1} 底径");
                Func<Point[],bool> Match(ShaftProfile.Dimension d)=>shaft.Witness<Point>(d,
                    (x,y)=>new Point(x,y),(a,b)=>a.X==b.X && a.Y==b.Y);
                var wide=Match(width);
                var radial=Match(diameter);
                foreach(double l in new[]{groove.Diameter,bands[2*index].Diameter})
                    foreach(double r in new[]{groove.Diameter,bands[2*index+2].Diameter}){
                        var left=new Point(groove.Start,l);var right=new Point(groove.End,r);
                        assert(wide(new[]{left,right}) && wide(new[]{right,left}) &&
                            !wide(new[]{left,left}) && !wide(new[]{right}),"opposing shoulder rims "+sample.id);
                        assert(radial(new[]{left})==(l==groove.Diameter) && radial(new[]{right})==(r==groove.Diameter),
                            "reject other band diameter");
                    }
                foreach(var other in shaft.Grooves.Where(b=>b.Start!=groove.Start)){
                    var edge=new Point(other.Start,other.Diameter);
                    assert(!wide(new[]{edge,new Point(other.End,other.Diameter)}) && !radial(new[]{edge}),
                        "equal adjacent groove size cannot substitute");
                }
            }
            var cut=LayeredSections.Shaft(shaft);
            double stock=relief?40:32,area=clip?2106:relief?2072:2076;
            int sites=clip?1:relief?2:4;
            assert(cut.Length==66 && cut.Start.X==0 && cut.End.X==66 &&
                cut.Start.Y==stock/2 && cut.End.Y==stock/2 && cut.Faces==1 &&
                cut.Area==area && cut.Targets.Length==0 && cut.Voids.Length==2*sites &&
                cut.Sites.SequenceEqual(Enumerable.Range(0,sites)) && cut.Crossings.SequenceEqual(cut.Sites) &&
                cut.Sites.All(i=>cut.Voids.Count(v=>v.Site==i)==2),"axial cut "+sample.id);
            double limit=clip?.75:relief?.5:2d/3;
            assert(cut.MinimumShaftScale==limit && DrillLayout.Printable(cut,stock,limit) &&
                !DrillLayout.Printable(cut,stock,limit-.001),"printed groove threshold "+sample.id);
            if(relief){
                var opposite=new ShaftProfile(66,volume,bands.Select(b=>new Band(66-b.End,66-b.Start,b.Diameter)).ToArray());
                assert(LayeredSections.Shaft(opposite).MinimumShaftScale==limit,"smaller left shoulder controls print scale");
            }
            LayeredCutLayout[] Plan(double w,double h,double? scale=null)=>DrillLayout.Plan(
                new[]{cut},stock,Array.Empty<Footprint>(),w,h,null,1,scale.HasValue?
                new[]{LayeredCutLayout.Pinned(new Point(w/2,h/2),scale.Value,true,"A")}:null);
            assert(Plan(420,297,limit).Single().Scale==limit && Plan(420,297,limit-.001)==null,
                "existing shaft view readability "+sample.id);
            assert(Plan(96,70).Single().Scale==.75,"shaft fits three-quarter scale "+sample.id);
            var small=Plan(90,70);
            assert(Plan(420,297).Single().Scale==1 && (clip?small==null:small.Single().Scale==2d/3),
                "only readable planned shaft sections "+sample.id);
            // Independent STEP station outlines, including the relief's reduced end.
            Point[] Edge(int sign,double shift)=>bands.SelectMany((b,i)=>{
                double height=(stock+sign*b.Diameter)/2+(i==1?shift:0);
                return new[]{new Point(b.Start,height),new Point(b.End,height)};
            }).ToArray();
            void Hatch(double shift){
                var loop=Edge(-1,shift).Concat(Edge(1,shift).Reverse()).ToArray();
                LayeredHatchCheck.Check(cut,stock,new[]{new LayeredHatchCheck.Face(area,new[]{loop})});
            }
            Hatch(0);
            bool rejected=false;
            try{Hatch(.25);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("G65 ",StringComparison.Ordinal)){rejected=true;}
            assert(rejected,"reject eccentric groove of equal area "+sample.id);
            assert(shaft.Length==66 && shaft.Grooves.Length==(oil?4:1) && shaft.Pitch==(oil?13:0),"groove count and pitch");
            var dims=shaft.Dimensions().ToArray();
            assert(dims.Length==(clip?5:relief?6:14),"complete dimensions "+sample.id);
            void Check(string role,double x,double end,double d,double endD){
                var dim=dims.Single(m=>m.Role==role);
                assert(dim.X==x && dim.End==end && dim.D==d && dim.EndD==endD &&
                    dim.Radial==(x==end) && dim.Value==(x==end?d:end-x),"shaft references "+role);
            }
            Check("总长",0,66,relief?40:32,relief?28:32);
            Check("轴径",0,0,relief?40:32,relief?40:32);
            if(relief)Check("另一端轴径",24,24,28,28);
            if(clip)Check("右端留边",58,66,32,32);
            else Check("左端定位",0,relief?20:12,relief?40:32,relief?40:32);
            for(int i=0;i<shaft.Grooves.Length;i++){
                double x=clip?56:relief?20:12+13*i,d=relief?24:29;
                Check($"槽 {i+1} 宽",x,x+(clip?2:relief?4:3),d,d);
                Check($"槽 {i+1} 底径",x,x,d,d);
                if(i>0)Check($"节距 {i}",x-13,x,29,29);
            }
            foreach(var bad in new[]{null,"",record.Replace("V1|","V2|"),record.Replace("|R2|","||"),record.Replace("R2","-"),
                record.Replace("|R2|","| R2|"),record.Replace("|R2|","|R\n2|"),
                record.Replace(sample.purpose,relief?"OIL":oil?"CLIP":"RELIEF"),
                record.Replace(sample.purpose,"UNKNOWN"),record.Replace("66,","65,"),record+";67,32",
                record.Replace(relief?"24,24":"29",relief?"24,25":"28")})
                Reject(()=>shaft.Bind("A",bad),"invalid shaft record "+sample.id);
            Reject(()=>shaft.Bind("B",record),"wrong active configuration");
            Reject(()=>new ShaftProfile(66,volume+1,bands),"extra stock");
            Reject(()=>new ShaftProfile(65,volume,bands),"wrong shaft length");
            var g=bands[1];
            bands[1]=new Band(g.Start+.1,g.End,g.Diameter);
            Reject(()=>new ShaftProfile(66,volume,bands),"gap between bands");
            bands[1]=new Band(g.Start+1,g.End+1,g.Diameter);
            bands[0]=new Band(0,g.Start+1,bands[0].Diameter);
            bands[2]=new Band(g.End+1,bands[2].End,bands[2].Diameter);
            if(oil)Reject(()=>new ShaftProfile(66,volume,bands),"unequal pitch with unchanged volume");
            if(clip){
                var shifted=new ShaftProfile(66,volume,bands);
                Reject(()=>shifted.Bind("A",record),"same volume and width but stale position");
            }
        }
    }
}
