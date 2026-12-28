using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.ChannelProfile;

internal static class ChannelSheetCases {
    internal static void Run(Action<bool,string> assert){
        ChannelProfile Read(string id){
            var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"channel-profiles.csv"))
                .Skip(1).Select(s=>s.Split(',')).Where(row=>row[0]==id).ToArray();
            double Number(string s)=>double.Parse(s,CultureInfo.InvariantCulture);
            XYZ Pt(string[] row,int i)=>new XYZ(Number(row[i]),Number(row[i+1]),Number(row[i+2]));
            return new ChannelProfile(Pt(rows[0],2),Pt(rows[0],5),
                rows.Select(row=>new Mouth("XYZ".IndexOf(row[9],StringComparison.Ordinal),
                    Pt(row,10),Number(row[13]))),Number(rows[0][8]));
        }
        var deep=Read("deep");var cross=Read("cross");
        var main=new double[]{1,0,0,0,1,0,0,0,1,.12,.21,0,2};
        var side=new double[]{0,0,1,0,1,0,-1,0,0,.218,.21,0,2};
        assert(ChannelSheet.CutCoordinate(deep,main,2)==210,"deep section datum");
        assert(ChannelSheet.CutCoordinate(cross,side,2)==202,"side reversed depth");
        assert(ChannelSheet.CutCoordinate(Read("reversed"),side,2)==241.5,"translated reverse section");
        void WrongCut(double[] transform,double k){
            try{ChannelSheet.CutCoordinate(cross,transform,k);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("C42 "), "reject unsafe cut");return;}
            assert(false,"invalid section projection accepted");
        }
        WrongCut(main,2);WrongCut(side,1);WrongCut(null,2);
        var skew=(double[])side.Clone();skew[3]=.01;WrongCut(skew,2);
        skew[3]=double.NaN;WrongCut(skew,2);
        var title=new ReservedArea{name="title",x=230,y=10,width=180,height=56};
        var a3=new SheetZones(420,297,10,new[]{title});
        var a4=new SheetZones(210,297,10,new[]{new ReservedArea{name="title",x=10,y=10,width=190,height=56}});
        void Verify(ChannelSheet s,bool xy,double w,SheetZones zones){
            double a=66*s.Scale,b=40*s.Scale,t=16*s.Scale;
            assert(s.Main.Y==s.Side.Y && s.Side.X-s.Main.X>(a+t)/2+30,"side and mouth label clearance");
            assert(s.NeedsTop==xy && s.IsoScale>0 && s.IsoScale<=s.Scale,"section view set");
            if(xy)assert(s.Section.Y==s.Side.Y && s.Section.X-s.Side.X>(a+t)/2+23,"XY projection right of side");
            var lower=xy?s.Top:s.Section;
            assert(lower.X==s.Main.X && s.Main.Y-lower.Y>=(b+t)/2+44,"XZ projection below front");
            // Independent rectangles include the model and minimum annotation rails.
            var boxes=new List<Footprint>{
                new Footprint(s.Main+new Point(0,8),a+36,b+48,0),
                new Footprint(s.Side+new Point(0,8),t+28,b+48,0),
                new Footprint(lower,a+36,t+46,0),
                new Footprint(s.Iso,s.IsoScale*82/Math.Sqrt(2),s.IsoScale*162/Math.Sqrt(6),0)
            };
            if(xy)boxes.Add(new Footprint(s.Section,a+20,b+36,0));
            assert(boxes.All(box=>box.Inside(w,297,13)) && zones.Conflict(boxes,3)==null,"title and zone clearance");
            for(int i=0;i<boxes.Count;i++)
                assert(!boxes.Skip(i+1).Any(box=>boxes[i].Conflicts(box,3)),"pairwise annotation clearance");
        }
        foreach(var p in new[]{deep,cross,Read("reversed"),Read("equal")}){
            bool xy=p!=deep;
            var s=ChannelSheet.Choose(p,420,297,a3,true,1);
            assert(s.Scale==2 && s.IsoScale==1,"A3 auto enlargement and full-size ISO");
            Verify(s,xy,420,a3);
            var fixedPlan=ChannelSheet.Choose(p,420,297,a3,false,1);
            assert(fixedPlan.Scale==1,"manual scale");
            Verify(fixedPlan,xy,420,a3);
            var displaced=new SheetZones(420,297,10,new[]{title,
                new ReservedArea{name="stamp",x=s.Iso.X-5,y=s.Iso.Y-5,width=10,height=10}});
            Verify(ChannelSheet.Choose(p,420,297,displaced,true,1),xy,420,displaced);
        }
        var portrait=ChannelSheet.Choose(deep,210,297,a4,true,1);
        assert(portrait.Scale==1,"P05 portrait scale");
        Verify(portrait,false,210,a4);
        void Reject(ChannelProfile p,double w,SheetZones zones,bool auto,double scale,string code){
            try{ChannelSheet.Choose(p,w,297,zones,auto,scale);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code+" ",StringComparison.Ordinal),code);return;}
            assert(false,"invalid channel plan accepted "+code);
        }
        Reject(cross,210,a4,true,1,"C36");
        Reject(cross,420,a3,false,5,"C36");
        Reject(deep,420,new SheetZones(420,297,10,new[]{new ReservedArea{name="occupied",x=0,y=0,width=420,height=297}}),true,1,"C36");
        Reject(Read("xz"),420,a3,true,1,"C35");
        Reject(Read("yz"),420,a3,true,1,"C35");
        Reject(deep,210,a3,true,1,"C34");
        Reject(cross,420,a3,false,double.NaN,"C34");
        Reject(deep,420,a3,false,0,"C34");
    }
}
