using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Band=SWOffline.Layout.ShaftProfile.Band;

internal static class ShaftDetailCases {
    static ShaftProfile Model(params Band[] bands)=>new ShaftProfile(bands.Last().End,
        bands.Sum(b=>Math.PI*.25*b.Width*b.Diameter*b.Diameter),bands);
    internal static void Run(Action<bool,string> assert){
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
}
