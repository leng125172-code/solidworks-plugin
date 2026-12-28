using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Band=SWOffline.Layout.ShaftProfile.Band;

internal static class ShaftDetailCases {
    static ShaftProfile Model(params Band[] bands)=>new ShaftProfile(bands.Last().End,
        bands.Sum(b=>Math.PI*.25*b.Width*b.Diameter*b.Diameter),bands);
    internal static void Run(Action<bool,string> assert){
        ThreadedEnds(assert);
        void Fail(ShaftProfile p,double scale,string label){
            try{ShaftDetail.Required(p,scale);}
            catch(InvalidDataException e) when(e.Message.StartsWith("J18 ",StringComparison.Ordinal)){
                assert(true,label);return;
            }
            assert(false,label);
        }
        var clip=Model(new Band(0,56,32),new Band(56,58,29),new Band(58,66,32));
        assert(ShaftDetail.Required(clip,1.5).Length==0,"clip readable at 3:2");
        var c=ShaftDetail.Required(clip,1).Single();
        assert(c.Index==0 && c.Local.X==57 && c.Local.Y==31.25 && c.Radius==2.5 && c.Scale==5,
            "G05 width-controlled clip detail");
        assert(ShaftDetail.Required(clip,1.499).Length==1,"width below 3 mm");
        foreach(bool mirror in new[]{false,true}){
            var relief=Model(new Band(0,20,mirror?28:40),new Band(20,24,24),new Band(24,66,mirror?40:28));
            assert(ShaftDetail.Required(relief,1).Length==0,"depth exactly 2 mm");
            var d=ShaftDetail.Required(relief,.99).Single();
            assert(d.Local.X==22 && d.Local.Y==36 && d.Scale>1,"G07 taller shoulder determines center");
            foreach(var point in new[]{new Point(20,32),new Point(24,32),new Point(20,mirror?34:40),new Point(24,mirror?40:34)}){
                var delta=point-d.Local;
                assert((d.Radius-Math.Sqrt(delta.Dot(delta)))*.99>=.75-1e-8,"all shoulder corners inside circle");
            }
        }
        var oil=Model(new Band(0,12,32),new Band(12,15,29),new Band(15,25,32),new Band(25,28,29),
            new Band(28,38,32),new Band(38,41,29),new Band(41,51,32),new Band(51,54,29),new Band(54,66,32));
        assert(ShaftDetail.Required(oil,4d/3).Length==0,"oil readable at depth boundary");
        foreach(double scale in new[]{1,.5,6d/13}){
            var details=ShaftDetail.Required(oil,scale);
            assert(details.Length==4,"G08 independent details");
            for(int i=0;i<4;i++){
                var d=details[i];
                assert(d.Index==i && d.Local.X==13.5+i*13 && d.Local.Y==31.25 &&
                    d.Scale==5 && d.Scale*2*d.Radius>=24 && scale*2*d.Radius>=5-1e-8,"G08 indexed detail "+i);
                if(i>0)assert((d.Local.X-details[i-1].Local.X-d.Radius-details[i-1].Radius)*scale>=1-1e-8,
                    "oil index clearance "+i);
            }
        }
        Fail(oil,6d/13-.001,"oil index clearance below 1 mm");
        Fail(oil,.25,"overlapping oil circles");
        Fail(Model(new Band(0,10,32),new Band(10,10.1,29),new Band(10.1,40,32)),1,"no readable width");
        Fail(Model(new Band(0,10,32),new Band(10,12,31.9),new Band(12,40,32)),1,"no readable radial depth");
        Fail(null,1,"no shaft");
        foreach(double invalid in new[]{0,-1,double.NaN,double.PositiveInfinity,double.Epsilon})
            Fail(clip,invalid,"invalid main scale");
    }

    static void ThreadedEnds(Action<bool,string> assert){
        const string config="TapShaft";
        void Reject(ShaftProfile p,string record,string label){
            try{p.Bind(config,record,out _);}
            catch(InvalidDataException){assert(true,label);return;}
            assert(false,label);
        }
        foreach(bool right in new[]{false,true}){
            var p=right?Model(new Band(0,38,20),new Band(38,40,9),new Band(40,60,12)):
                Model(new Band(0,20,12),new Band(20,22,9),new Band(22,60,20));
            string bands=right?"38,20;40,9;60,12":"20,12;22,9;60,20";
            string design="|TapShaft|R1|RELIEF|"+bands;
            string side=right?"RIGHT":"LEFT";
            string record="V2"+design+"|"+side+"|12|1.75|6g|20|D1";
            var fixture=Path.Combine(AppContext.BaseDirectory,"M12-shaft-"+side.ToLowerInvariant()+".properties");
            assert(File.ReadAllLines(fixture).Single()=="SWP_Shaft="+record,side+" sample design");
            p.Bind(config,"V1"+design,out var plain);
            assert(plain==null && !p.Dimensions(plain).Any(d=>d.Role.StartsWith("外螺纹",StringComparison.Ordinal)),
                side+" plain Ø12 and relief do not imply a thread");
            p.Bind(config,record,out var thread);
            assert(thread!=null && thread.Right==right && thread.Suffix=="×1.75-6g",side+" explicit thread");
            var dims=p.Dimensions(thread).ToArray();
            var length=dims.Single(d=>d.Role=="外螺纹长度");
            var diameter=dims.Single(d=>d.Role=="外螺纹公称直径");
            double start=right?40:0;
            assert(!length.Radial && length.X==start && length.End==start+20 && length.Value==20,
                side+" thread length between end and relief");
            assert(diameter.Radial && diameter.X==start && diameter.Value==12 &&
                dims.Count(d=>d.Radial && d.Value==12)==1,side+" threaded rim replaces plain diameter");
            assert(thread.Matches(new[]{"M12×1.75-6g"}) && thread.Matches(new[]{"M","12.00","×1.75-6g"}),
                side+" split nominal text");
            foreach(string wrong in new[]{"Ø12","M10×1.75-6g","M12×1.5-6g","M12×1.75-6H",
                    "M12×1.75","M12×1.75-6g-LH","M12×1.75-6g贯穿"})
                assert(!thread.Matches(new[]{wrong}),side+" reject "+wrong);
            Reject(p,record.Replace(side,right?"LEFT":"RIGHT"),side+" incorrect machining end");
            Reject(p,record.Replace("RELIEF","OIL"),side+" oil groove");
            Reject(p,record.Replace("TapShaft","Other"),side+" stale configuration");
            Reject(p,record.Replace("|12|","|14|"),side+" nominal diameter mismatch");
            Reject(p,record.Replace("|20|D1","|19|D1"),side+" partial end length");
            Reject(p,record.Replace("|20|D1","|21|D1"),side+" thread crosses relief");
            Reject(p,record.Replace("D1",""),side+" missing design basis");
            foreach(string invalid in new[]{"0","-1","12","NaN",""})
                Reject(p,record.Replace("1.75",invalid),side+" invalid pitch "+invalid);
            foreach(string invalid in new[]{"6H","6","g","6gg",""})
                Reject(p,record.Replace("6g",invalid),side+" invalid external class "+invalid);
        }
    }
}
