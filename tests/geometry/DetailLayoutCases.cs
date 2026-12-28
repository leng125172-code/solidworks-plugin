using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Band=SWOffline.Layout.ShaftProfile.Band;

internal static class DetailLayoutCases {
    internal static void Run(Action<bool,string> assert){
        void Reject(Action f,string name){
            try{f();}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("J18 ")){assert(true,name);return;}
            assert(false,name);
        }
        var p=new ShaftProfile(66,Math.PI/4*(64*32*32+2*29*29),
            new[]{new Band(0,56,32),new Band(56,58,29),new Band(58,66,32)});
        var details=ShaftDetail.Required(p,1);
        var m=new double[]{1,0,0,0,1,0,0,0,1,.14,.18,0,5};
        int Match(double x=57,double r=2.5,double scale=5)=>DetailLayout.Match(details,new Point(x,31.25),r,scale,m);
        assert(Match()==0,"same index");
        Reject(()=>Match(x:56),"wrong shoulder");
        Reject(()=>Match(r:2),"wrong radius");
        Reject(()=>Match(scale:6),"stale scale");
        m[12]=2;Reject(()=>Match(scale:2),"too small");
        m[12]=5;m[0]=-1;Reject(()=>Match(),"mirrored detail");
        assert(DetailLayout.NextLabel(new[]{"A"," b "})=="C","unique detail labels");
        Reject(()=>DetailLayout.NextLabel(Enumerable.Range(65,26).Select(i=>((char)i).ToString())),"all labels taken");
        var index=new DetailIndex("B",new Point(100,100),2.5);
        assert(index.Covers(new Footprint(new Point(100,100),1,1,0),0),"inside index");
        assert(index.Covers(new Footprint(new Point(104,104),7,1,Math.PI/4),0),"rotated text hits index");
        assert(!index.Covers(new Footprint(new Point(104,104),7,1,-Math.PI/4),0),"rotated text clear");
        var near=new Footprint(new Point(104,100),2,1,0);
        assert(index.Covers(near,.5) && !index.Covers(near,.49),"exact index margin");
        assert(!index.Covers(new Footprint(new Point(102.4,102.4),.2,.2,0),0),"clear corner of circle bounds");
        Reject(()=>new DetailIndex("B",new Point(100,100),double.NaN),"invalid circle");
        var zones=new SheetZones(420,297,10,new[]{new ReservedArea{name="title",x=10,y=10,width=400,height=56}});
        var used=new List<Footprint>{new Footprint(new Point(150,200),180,100,0)};
        for(int i=0;i<4;i++){
            var center=DetailLayout.Place(25,420,297,zones,1,used);
            var box=DetailLayout.Reserve(center,25);
            assert(!used.Any(b=>b.Conflicts(box,5)) && zones.Conflict(new[]{box},5)==null,"detail clearance "+i);
            used.Add(box);
        }
        used.Add(new Footprint(new Point(210,148),420,297,0));
        Reject(()=>DetailLayout.Place(25,420,297,zones,1,used),"no space");
    }
}
