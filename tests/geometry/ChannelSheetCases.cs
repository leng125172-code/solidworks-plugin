using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.ChannelProfile;
using Face=SWOffline.Layout.ChannelSection.Face;

internal static class ChannelSheetCases {
    static void CheckFaces(Action<bool,string> assert,string id,ChannelProfile p){
        // Independent STEP section measurements, not faces generated from p.Regions.
        var rows=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"channel-sections.csv"))
            .Skip(1).Select(s=>s.Split(',')).Where(r=>r[0]==id).Reverse().ToArray();
        double Number(string[] row,int i)=>double.Parse(row[i],CultureInfo.InvariantCulture);
        XYZ[] Corners(string[] row){
            var u="XYZ".IndexOf(row[1][0]);var v="XYZ".IndexOf(row[1][1]);
            XYZ Corner(int i,int j){
                double Coord(int axis)=>p.Min[axis]+Number(row,axis==u?i:axis==v?j:2);
                return new XYZ(Coord(0),Coord(1),Coord(2));
            }
            // Intentionally unordered diagonal pairs.
            return new[]{Corner(3,4),Corner(5,6),Corner(3,6),Corner(5,4)};
        }
        var faces=rows.Select(r=>new Face(Corners(r),Number(r,7))).ToArray();
        void Check(string label,Face[] observed,bool valid=false){
            try{ChannelSection.Check(p,observed);}
            catch(InvalidDataException e){
                assert(!valid && e.Message.StartsWith("C46 ",StringComparison.Ordinal),id+" "+label);return;
            }
            assert(valid,id+" "+label);
        }
        Check("section faces",faces,true);
        Check("missing face",faces.Skip(1).ToArray());
        Check("duplicate replacing equal-area face",faces.Skip(1).Append(faces[1]).ToArray());
        var points=Corners(rows[0]);var area=Number(rows[0],7);
        void Bad(string label,XYZ[] vertices,double measured){
            var changed=(Face[])faces.Clone();changed[0]=new Face(vertices,measured);
            Check(label,changed);
        }
        XYZ Shift(XYZ pt,int axis,double offset)=>new XYZ(pt.X+(axis==0?offset:0),
            pt.Y+(axis==1?offset:0),pt.Z+(axis==2?offset:0));
        XYZ[] Replace(XYZ first)=>points.Skip(1).Append(first).ToArray();
        Bad("off plane",points.Select(pt=>Shift(pt,p.SectionNormal,.1)).ToArray(),area);
        Bad("in-plane offset",points.Select(pt=>Shift(pt,p.U,.1)).ToArray(),area);
        Bad("nonplanar",Replace(Shift(points[0],p.SectionNormal,.1)),area);
        Bad("wrong corner within same bounds",Replace(Shift(points[0],p.V,.1)),area);
        Bad("duplicate corner",Replace(points[1]),area);
        Bad("nonfinite coordinate",Replace(Shift(points[0],p.U,double.NaN)),area);
        Bad("wrong area",points,area+1);
        Bad("nonfinite area",points,double.NaN);
        Bad("missing corner",points.Skip(1).ToArray(),area);
    }

    static void CheckSectionReadback(Action<bool,string> assert){
        // GetSectionLineInfo2 reports metres, unlike the expected sheet coordinates in mm.
        double[] Line(params double[] segments)=>new double[]{1,0,segments.Length/7}
            .Concat(segments).Concat(new double[25]).ToArray();
        double[] Change(double[] data,int index,double value){
            var changed=(double[])data.Clone();changed[index]=value;return changed;
        }
        void Check(string name,double[] data,bool valid=false,bool vertical=false,
                   double at=210,double low=120,double high=252){
            try{ChannelSheet.CheckCutLine(data,vertical,at,low,high);}
            catch(InvalidDataException e){
                assert(!valid && e.Message.StartsWith("C45 ",StringComparison.Ordinal),name);return;
            }
            assert(valid,name);
        }
        var front=Line(0,.115,.210,0,.257,.210,0);
        var side=Line(0,.202,.255,0,.202,.245,0, 0,.202,.175,0,.202,.165,0);
        // R192, 3:1. The main sketch origin is at (119.1,201.9) mm.
        var local=Line(0,0,-.021666666666667,0,0,.021666666666667,0);
        var inv=new[]{1d,0,0,0,1,0,0,0,1,.1191,.2019,0,3};
        var sheet=ChannelSheet.ProjectCutLine(local,inv);
        Check("P01 raw sketch wrongly treated as sheet",local,false,true,119.1,141.9,261.9);
        Check("P01 parent sketch to sheet",sheet,true,true,119.1,141.9,261.9);
        Check("P01 offset in local coordinates",ChannelSheet.ProjectCutLine(Change(local,4,.000001),inv),
            false,true,119.1,141.9,261.9);
        Check("P01 projected twice",ChannelSheet.ProjectCutLine(sheet,inv),false,true,119.1,141.9,261.9);
        assert(local[4]==0 && sheet[2]==1 && Math.Abs(sheet[5]-.1369)<1e-9,"untouched native record");
        var split=Line(0,-.06,0,0,-.05,0,0,0,.05,0,0,.06,0,0);
        Check("split shifted horizontal",ChannelSheet.ProjectCutLine(split,inv),true,false,201.9,-50,290);
        Check("split shifted horizontal short",ChannelSheet.ProjectCutLine(split,inv),false,false,201.9,-62,290);
        Check("P05 horizontal",front,true);
        Check("P05 submicron rounding",Change(front,5,.2100009),true);
        Check("P06 reverse split vertical",side,true,true,202,170,250);
        Check("P06 second segment skew",Change(side,14,.2020011),false,true,202,170,250);
        Check("P06 second segment collapsed",Change(side,15,.175),false,true,202,170,250);
        Check("P05 off axis",Line(0,.115,.211,0,.257,.211,0));
        Check("P05 short at start",Change(front,4,.121));
        Check("P05 short at end",Change(front,7,.251));
        Check("P05 zero length",Change(front,7,.115));
        Check("axis swapped",front,vertical:true);
        Check("nonfinite datum",front,at:double.NaN);
        Check("nonfinite bound",front,low:double.NegativeInfinity);
        Check("inverted bounds",front,low:253);
        Check("missing",null);
        Check("empty",Array.Empty<double>());
        Check("no segments",Line());
        Check("two cuts",Change(front,0,2));
        Check("fractional segment count",Change(front,2,1.5));
        Check("wrong segment count",Change(front,2,2));
        Check("overflow segment count",Change(front,2,double.MaxValue));
        Check("nonfinite endpoint",Change(front,8,double.NaN));
        Check("nonfinite annotation",Change(front,front.Length-1,double.PositiveInfinity));
        Check("tail truncated",front.Take(front.Length-1).ToArray());
        Check("surplus data",front.Concat(new[]{0d}).ToArray());
    }

    internal static void Run(Action<bool,string> assert){
        CheckSectionReadback(assert);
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
        CheckFaces(assert,"deep",deep);
        CheckFaces(assert,"cross",cross);
        foreach(var id in new[]{"reversed","equal","xz","yz"})CheckFaces(assert,id,Read(id));
        var main=new double[]{1,0,0,0,1,0,0,0,1,.12,.21,0,2};
        var side=new double[]{0,0,1,0,1,0,-1,0,0,.218,.21,0,2};
        assert(ChannelSheet.CutCoordinate(deep,main,2)==210,"deep section datum");
        assert(ChannelSheet.CutCoordinate(cross,side,2)==202,"side reversed depth");
        assert(ChannelSheet.CutCoordinate(Read("reversed"),side,2)==241.5,"translated reverse section");
        var sideText=ChannelSheet.LocationText(cross,cross.Channels[0].High,side,2);
        assert(sideText.X==210 && sideText.Y==190,"centre 8H / 20V on reversed side dimensions");
        var topProjection=new double[]{1,0,0,0,0,1,0,-1,0,.120,.210,0,2};
        var topText=ChannelSheet.LocationText(cross,cross.Channels[1].High,topProjection,2);
        assert(topText.X==153 && topText.Y==202,"centre 33H / 8V on top dimensions");
        var offsetText=ChannelSheet.LocationText(cross,new Mouth(0,new XYZ(66,4,6),4),side,2);
        assert(offsetText.X==212 && offsetText.Y==194,"noncentral side mouth");
        try{
            ChannelSheet.LocationText(cross,cross.Channels[0].High,topProjection,2);
            assert(false,"reject unrelated end view");
        }catch(InvalidDataException e){assert(e.Message.StartsWith("C42 "),"invalid channel end view");}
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
