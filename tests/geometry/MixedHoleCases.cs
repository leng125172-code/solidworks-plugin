using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using SWOffline.Profiles;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class MixedHoleCases {
    internal static void Run(Action<bool,string> assert){
        string FilePath(string name)=>Path.Combine(AppContext.BaseDirectory,name);
        var properties=File.ReadLines(FilePath("H13.properties")).Select(l=>l.Split('=')).ToDictionary(a=>a[0],a=>a[1]);
        var records=HoleSchedule.Read(k=>properties[k],"Plate",12);
        var walls=File.ReadLines(FilePath("sections.csv")).Skip(1)
            .Select(row=>row.Split(',').Select(n=>double.Parse(n,CultureInfo.InvariantCulture)).ToArray())
            .Select(a=>new Wall(new Ring(a[0],a[1],20-a[2],a[4]),new Ring(a[0],a[1],20-a[3],a[5])));
        var axes=AxialProfiles.Classify(20,0,walls.Reverse());
        var sites=new List<HoleDesign.Site>();
        var bores=records.Select(r=>{
            var axis=axes.Single(a=>a.X==r.Site.X && a.Y==r.Site.Y);
            sites.Add(new HoleDesign.Site(r.Site.Id,axis.X,axis.Y,axis.Profile));
            var b=ForCallout(axis,true);
            b.Size=new Spec(b.Size,r);
            return b;
        }).ToArray();
        assert(axes.Length==12 && HoleDesign.Group(sites.ToArray(),records.Reverse().ToArray(),"Plate","R1").Length==12,"H13 semantic groups");
        var notes=BoreGeometry.NoteGroups(bores).Select(g=>Expected(g.Key,g.Count())).ToArray();
        assert(notes.Length==9 && notes.Distinct().Count()==9 && notes.Count(n=>n.Contains("H7"))==1 &&
            notes.Count(n=>n.Contains("M10"))==2 && notes.Count(n=>n.Contains("反面"))==1,"H13 distinct notes");
        assert(notes.Contains("<MOD-DIAM>8贯穿") && notes.Contains("<MOD-DIAM>8贯穿销孔配合H7") &&
            notes.Contains("<MOD-DIAM>7贯穿反面<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>5") &&
            notes.Contains("<MOD-DIAM>7贯穿<HOLE-SPOT><MOD-DIAM>13<HOLE-DEPTH>5"),"H13 separate face and fit");
        var seed=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(
            FilePath("../../../../../offline/templates.json")).profiles.First(a=>a.name=="GB-A3");
        var zones=CornerProfile.Create(seed,"H13").Zones();
        var plan=SheetPlan.WithCuts(120,90,20,420,297,zones,true,1,bores,.75);
        assert(plan!=null,"H13 preplan on A3");
        assert(plan.Scale>=.5 && plan.IsoScale*320/Math.Sqrt(6)>=30,"H13 minimum view extent");
        assert(SheetPlan.WithCuts(120,90,20,420,297,zones,false,2,bores,.75)==null,"H13 fixed ratio not silently reduced");
        bool packed=false;
        foreach(bool vertical in new[]{false,true}){
            var cuts=LayeredSections.DrillCuts(120,90,20,bores,vertical);
            assert(cuts.Length==3 && cuts.Sum(c=>c.Targets.Length)==6 && cuts.Sum(StepWitness.Count)==17 &&
                bores.Sum(b=>b.Size.SectionMarks)==17,"H13 6 sectioned holes, 17 marks");
            assert(cuts.All(c=>c.Crossings.Length==(vertical?3:4)),"H13 all intersecting walls");
            // Reopening can reorder views and reverse the recorded line endpoints.
            Point Project(Point p)=>new Point(42+.75*p.X,58+.75*p.Y);
            var lines=new[]{2,0,1}.Select(i=>{
                var a=Project(cuts[i].End);var b=Project(cuts[i].Start);
                return new[]{a.X*.001,a.Y*.001,0d,b.X*.001,b.Y*.001,0d};
            }).ToArray();
            var labels=new[]{"K","B","P"};
            int[] Match(double[][] traces,string[] names)=>LayeredCutCheck.MatchDrills(cuts,Project,traces,names);
            assert(Match(lines,labels)?.SequenceEqual(new[]{1,2,0})==true,"H13 existing cuts matched by projection");
            assert(Match(lines.Take(2).ToArray(),labels.Take(2).ToArray())==null,"H13 missing section");
            assert(Match(new[]{lines[0],lines[1],lines[1]},labels)==null,"H13 duplicate cut plane");
            assert(Match(lines,new[]{"K"," k ","P"})==null,"H13 repeated section label");
            assert(Match(lines,new[]{"K"," ","P"})==null,"H13 missing section label");
            var skew=lines.Select(row=>row.ToArray()).ToArray();
            skew[0][vertical?0:1]+=.0001;
            assert(Match(skew,labels)==null,"H13 section end displaced by 0.1 mm");
            if(!vertical)assert(cuts.Select(StepWitness.Count).SequenceEqual(new[]{8,8,1}),"H13 row marks");
            foreach(var cut in cuts){
                var rails=cut.Targets.SelectMany(id=>Enumerable.Range(0,DrillLayout.DepthCount(cut,id))
                    .Select(slot=>DrillLayout.Rail(cut,id,slot,1))).OrderBy(v=>v).ToArray();
                assert(rails.All(v=>v<0 || v>cut.Length) &&
                    rails.Zip(rails.Skip(1),(a,b)=>b-a).All(diff=>diff>=6),"H13 separate depth rails");
            }
            if(!vertical){
                var other=LayeredSections.DrillCuts(120,90,20,bores.Reverse().ToArray(),false)[0];
                assert(DrillLayout.Rail(cuts[0],11,0,1)==126 && DrillLayout.Rail(cuts[0],10,0,1)==144 &&
                    DrillLayout.Rail(other,0,0,1)==126 && DrillLayout.Rail(other,1,0,1)==144,"H13 rail order by actual position");
            }
            assert(cuts.All(c=>DrillLayout.Printable(c,20,1) && !DrillLayout.Printable(c,20,.1) &&
                !DrillLayout.Printable(c,20,double.NaN)),"H13 reopened section readability");
            var sheet=DrillLayout.Plan(cuts,20,Array.Empty<Footprint>(),420,297,null,.75);
            double k=plan.Scale;
            var occupied=new[]{new Footprint(new Point(plan.X-5,plan.Y-7),120*k+104,90*k+80,0),
                new Footprint(new Point(plan.SideX,plan.Y+12),Math.Max(30,20*k+10),90*k+32,0),
                new Footprint(new Point(plan.IsoX,plan.IsoY),140/Math.Sqrt(2)*plan.IsoScale,320/Math.Sqrt(6)*plan.IsoScale,0)};
            var fit=DrillLayout.Plan(cuts,20,occupied,420,297,zones,.75);
            if(fit!=null){
                assert(fit.All(layout=>layout.Scale==1),"H13 preserve actual section size");
                packed=true;
                var used=occupied.Concat(fit.Select(p=>p.Box)).ToArray();
                assert(used.Length==6 && used.All(p=>zones.Conflict(new[]{p},2)==null) &&
                    used.Select((p,i)=>used.Skip(i+1).All(other=>!p.Conflicts(other,5))).All(v=>v),"H13 four zones and six views");
            }
            assert(sheet!=null && sheet.All(p=>p.Scale>=1),"H13 readable on blank A3");
        }
        assert(packed,"H13 simultaneous packing");
    }
}
