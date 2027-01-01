using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using SWOffline.Profiles;

internal static class CornerCases {
    internal static void Run(Action<bool,string> assert){
        var choices=CornerProfile.PropertyChoices();
        assert(choices.SequenceEqual(new[]{"图号/规格","名称","材料","设计者","日期","数量",
            "项目","零件等级","固定资产编号","ERP代码","Description"}),"property choices preserve names and casing");
        choices[0]="custom";
        assert(CornerProfile.PropertyChoices()[0]=="图号/规格","property suggestions are isolated");
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var set=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed);
        foreach(var source in set.profiles){
            var p=CornerProfile.Create(source,"new");
            assert(p.fourCorners && p.fields.Count==2 && p.reserved.Count==4,"four corners");
            assert(p.formatSha256==null,"legacy profile unpinned");
            var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".slddrt");
            try{
                File.WriteAllBytes(file,new byte[]{1,2,3});
                var pinned=p.Copy("locked");
                pinned.formatSha256=DrawingProfile.FormatDigest(file);
                pinned.CheckFormat(file);
                var codec=new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DrawingProfile));
                using(var stream=new MemoryStream()){
                    codec.WriteObject(stream,pinned);
                    stream.Position=0;
                    var loaded=(DrawingProfile)codec.ReadObject(stream);
                    assert(loaded.formatSha256==pinned.formatSha256 && loaded.formatSha256.Length==64,"pin survives reopen");
                    File.WriteAllBytes(file,new byte[]{3,2,1});
                    loaded.CheckEditable();
                    try{loaded.CheckFormat(file);throw new Exception("same-length replacement accepted");}
                    catch(InvalidDataException ex){assert(ex.Message.Contains("锁定版本"),"replacement rejected");}
                    var unlocked=loaded.Copy("unlocked");
                    unlocked.formatSha256=null;
                    unlocked.CheckFormat(file);
                    assert(loaded.formatSha256!=null && p.formatSha256==null,"pin copy isolated");
                }
            }finally{File.Delete(file);}
            var free=new[]{new Footprint(new Point(110,160),9,4,0)};
            var lineZones=p.Zones();
            foreach(var area in p.reserved){
                var mark=new Footprint(new Point(area.x+5,area.y+5),3,3,0);
                assert(p.Zones().Conflict(new[]{mark},.75)==area.name,"reserved "+area.name);
                var line=Footprint.Segment(new Point(area.x+3,area.y+3),new Point(area.x+9,area.y+9));
                assert(lineZones.AnnotationConflict(free,new[]{line},.75,out var hit)==area.name && hit,"leader "+area.name);
                assert(lineZones.AnnotationConflict(new[]{mark},new[]{line},.75,out hit)==area.name && !hit,"text priority");
            }
            var stamp=new SheetZones(210,297,10,new[]{new ReservedArea{name="seal",x=80,y=145,width=10,height=10}},true);
            string Crossing(double y){
                var segment=Footprint.Segment(new Point(60,y),new Point(110,y));
                return stamp.AnnotationConflict(free,new[]{segment},.75,out _);
            }
            assert(Crossing(150)=="seal" && Crossing(155.75)=="seal" && Crossing(155.76)==null,"both ends outside, exact gap and clear");
            assert(stamp.AnnotationConflict(free,new[]{Footprint.Segment(new Point(100,100),new Point(8,150))},.75,out var border)=="图框边距" && border,"line into margin");
            bool portrait=p.widthMm<p.heightMm;
            var zones=p.Zones();
            void Plate(double w,double h,double t,double least){
                var plan=SheetPlan.Choose(w,h,t,p.widthMm,p.heightMm,zones,true,1);
                assert(plan.Scale>=least && Math.Max(w,h)*plan.Scale>=55,"readable primary view");
                var main=new Footprint(new Point(plan.X-(portrait?0:5),plan.Y-7),
                    w*plan.Scale+(portrait?72:104),h*plan.Scale+80,0);
                var side=new Footprint(new Point(plan.SideX,plan.Y+12),Math.Max(30,t*plan.Scale+10),h*plan.Scale+32,0);
                double a=(w+t)/Math.Sqrt(2)*plan.IsoScale,b=(w+t+2*h)/Math.Sqrt(6)*plan.IsoScale;
                var iso=new Footprint(new Point(plan.IsoX,plan.IsoY),a,b,0);
                assert(zones.Conflict(new[]{main,side},2)==null && zones.Conflict(new[]{iso},5)==null,"clear all four areas");
                assert(main.Gap(side)>3 && main.Gap(iso)>5 && side.Gap(iso)>5 && Math.Max(a,b)>=30-1e-8,"readable separated views");
                var pinned=SheetPlan.Choose(w,h,t,p.widthMm,p.heightMm,zones,false,plan.Scale);
                assert(pinned.Scale==plan.Scale,"respect explicit scale");
            }
            Plate(80,50,8,portrait?1:1.5);
            Plate(150,200,12,portrait?.3:.5);
            Plate(150,160,16,portrait?.375:.5);
            Plate(120,75,10,portrait?2d/3:1);
            Plate(150,100,12,portrait?.5:.75);
            var blocked=p.Copy("stamp");
            blocked.reserved.Add(new ReservedArea{name="stamp",x=10,y=10,width=p.widthMm-20,height=p.heightMm-20});
            try{
                SheetPlan.Choose(80,50,8,p.widthMm,p.heightMm,blocked.Zones(),true,1);
                throw new Exception("covered layout accepted");
            }catch(InvalidDataException e){assert(e.Message.StartsWith("P02"),"blocked four corners");}
            var copy=p.Copy("copy");
            copy.fields[0].property=copy.fields[1].property="Code";
            copy.CheckEditable();
            assert(p.fields[0].property=="图号" && !source.fourCorners && source.fields.Count==0,"profile isolation");
            var custom=copy.Copy("edit");
            custom.fields.Insert(0,new Mapping{target="图名",property="ManualName"});
            custom.fields.Reverse();
            assert(custom.fields.Count==3 && custom.fields[0].property=="Code" && custom.fields[1].property=="Code",
                "opening or copying an old profile does not replace existing attributes");
            var indexes=CornerProfile.UseNumberSpec(custom);
            custom.CheckEditable();
            assert(indexes.SequenceEqual(new[]{1,0}) && custom.fields.Count==3 && custom.fields[2].property=="ManualName" &&
                custom.fields[0].property=="图号/规格" && custom.fields[1].property=="图号/规格" &&
                copy.fields[0].property=="Code" && p.fields[0].property=="图号","explicit number action changes only the two position rows");
            using(var stream=new MemoryStream()){
                var codec=new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(DrawingProfile));
                codec.WriteObject(stream,custom);
                stream.Position=0;
                var restored=(DrawingProfile)codec.ReadObject(stream);
                restored.CheckEditable();
                assert(restored.fields.Select(f=>f.property).SequenceEqual(new[]{"图号/规格","图号/规格","ManualName"}),
                    "number action and manual entry round-trip without new mandatory fields");
            }
            void RefuseNumberChange(DrawingProfile bad){
                var old=bad.fields.Select(f=>f.property).ToArray();
                try{CornerProfile.UseNumberSpec(bad);}
                catch(InvalidDataException){
                    assert(bad.fields.Select(f=>f.property).SequenceEqual(old),"invalid pair keeps previously mapped attributes");
                    return;
                }
                throw new Exception("invalid number positions accepted");
            }
            RefuseNumberChange(source);
            var missingPosition=copy.Copy("missing");
            missingPosition.fields[0].numberPosition="";
            RefuseNumberChange(missingPosition);
            missingPosition.fields[0].numberPosition="底部";
            RefuseNumberChange(missingPosition);
            void Reject(Action<DrawingProfile> modify){
                var bad=p.Copy("bad");
                modify(bad);
                try{bad.CheckEditable();}catch(InvalidDataException){assert(true,"reject");return;}
                throw new Exception("invalid corner profile accepted");
            }
            Reject(b=>b.reserved.RemoveAt(1));
            Reject(b=>b.reserved[2].x=b.reserved[0].x);
            Reject(b=>b.fields[0].property="other");
            Reject(b=>b.fields[1].numberPosition="左上");
            Reject(b=>b.fields[0].cell=new TitleCell{x=12,y=12,width=30,height=4});
            void Cells(DrawingProfile b,double x){
                b.fields[1].cell=new TitleCell{x=20,y=20,width=45,height=10};
                b.fields.Add(new Mapping{target="图名",property="名称",
                    cell=new TitleCell{x=x,y=20,width=30,height=10}});
            }
            var adjacent=p.Copy("adjacent");
            Cells(adjacent,65);
            adjacent.CheckEditable();
            Reject(b=>Cells(b,64.99));
            Reject(b=>Cells(b,22));
            Reject(b=>b.fields.Clear());
        }
        double[] Sheet(double n,double d)=>new[]{0d,0,n,d,0,.420,.297,0};
        assert(SheetPlan.ScaleMatches(Sheet(2,3),2d/3) && !SheetPlan.ScaleMatches(Sheet(1,2),1) &&
            !SheetPlan.ScaleMatches(Sheet(1,0),1) && !SheetPlan.ScaleMatches(Sheet(double.NaN,1),1) &&
            !SheetPlan.ScaleMatches(null,1) && !SheetPlan.ScaleMatches(new double[7],1),"R169 stale title scale");
        assert(SheetPlan.Ratio(2d/3)=="2:3" && SheetPlan.Ratio(.3)=="3:10" && SheetPlan.Ratio(.375)=="3:8","exact drawing ratios");
        assert(CornerProfile.CorrectAngle("左上",-Math.PI) && CornerProfile.CorrectAngle("底部",0)
            && !CornerProfile.CorrectAngle("左上",0) && !CornerProfile.CorrectAngle("底部",Math.PI),"opposing number angles");
    }
}
