using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class StepWitnessCases {
    internal static void Run(Action<bool,string> assert){
        void Block(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        string Verify(string selected,bool reverse=false){
            var order=selected.ToList();
            return StepWitness.SelectionIssue("B",2,()=>order.Count,
                i=>order[i-1]=='B'?"B":null,i=>order.RemoveAt(i-1),
                i=>order[i-1]=='W'?"A":"B",i=>order[i-1]==(reverse?"21":"12")[i-1]);
        }
        assert(Verify("1B2")==null && Verify("B21",true)==null,"H38 ordered witnesses after parent removal");
        assert(Verify("21")=="entity-1" && Verify("11")=="entity-2" && Verify("12",true)=="entity-1",
            "H38 wrong or duplicate witness");
        assert(Verify("1W")=="view-2" && Verify("1")=="count-1" && Verify("123")=="extra-3",
            "H38 distinct view and count diagnostics");
        assert(StepWitness.EdgePicks(false).Single()==(false,.5),"H39/H40 keep original reference order");
        var attempts=StepWitness.EdgePicks(true).ToArray();
        assert(attempts.Length==6 && attempts.First()==(false,.5) && attempts[1]==(true,.5) &&
            attempts.Distinct().Count()==6,"H38 bounded sheet retries");
        foreach(bool back in new[]{false,true})foreach(bool right in new[]{false,true}){
            double x=right?75:45;
            Ring At(double depth,double d)=>new Ring(x,45,back?depth:20-depth,d);
            var walls=new[]{new Wall(At(0,15),At(4,15)),new Wall(At(4,10),At(10,10)),new Wall(At(10,6),At(20,6))};
            var actual=AxialProfiles.Classify(20,0,walls.Reverse()).Single();
            var b=ForCallout(actual,true);
            var r=HoleSchedule.Read(k=>k=="SWP_Holes"?"4|A|R1|1":
                $"H07|{x}|45|20|{(back?"back":"front")}|through|6|20|plain|0|0|0||D7|0|0|0|15@4/10@10","A",1).Single();
            HoleDesign.Group(new[]{new HoleDesign.Site("H07",x,45,actual.Profile)},new[]{r},"A","R1");
            b.Size=new Spec(b.Size,r);
            assert(b.Size.Type==Kind.Stepped && b.Size.NeedsSection && b.Size.HasMouth && b.Size.SectionMarks==5 &&
                b.Size.HasDiameter(10) && !b.Size.HasDiameter(11) && b.Size.Face==(back?Side.Rear:Side.Front),"middle rim and orientation");
            assert(Math.Abs(b.Size.RemovedVolume(20)-actual.RemovedVolume)<1e-7,"all three stages retain volume");
            assert(b.TipReview().Contains("Ø15 深 4（余 16），Ø10 深 10（余 10），Ø6 贯穿"),"cumulative shoulder review");
            Block(()=>Expected(b.Size,1),"H37");
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{b},false).Single();
            assert(cut.Area==2220 && cut.Faces==2 && StepWitness.Count(cut)==5,"H07 area and marks");
            Point P(double x0,double depth)=>new Point(x0,back?depth:20-depth);
            Point[] Loop(int s){
                double border=s<0?0:120;
                return new[]{P(border,0),P(x+s*7.5,0),P(x+s*7.5,4),P(x+s*5,4),P(x+s*5,10),
                    P(x+s*3,10),P(x+s*3,20),P(border,20)};
            }
            var loops=new[]{Loop(-1),Loop(1)};
            var faces=loops.Select(l=>new Face(20*Math.Abs(l[0].X-x)-90,new[]{l})).ToArray();
            LayeredHatchCheck.Check(cut,20,faces);
            var edges=loops.SelectMany(l=>l.Select((p,i)=>new[]{l[(i+1)%l.Length],p})).Reverse().ToArray();
            var marks=StepWitness.Read(cut,0,20,edges);
            foreach(var mark in marks)foreach(bool second in new[]{false,true}){
                var ends=edges[second?mark.Second:mark.First];
                var pick=mark.PickPoint(ends,second,false,20,out bool vertex);
                assert(!vertex && !ends.Contains(pick) && pick.Equals((ends[0]+ends[1])*.5),"H07 line selection");
                foreach(var attempt in attempts){
                    var point=StepWitness.Interior(ends,attempt.Fraction);
                    var segment=ends[1]-ends[0];
                    var offset=point-ends[0];
                    assert(segment.X*offset.Y==segment.Y*offset.X && offset.Dot(segment)>0 &&
                        offset.Dot(segment)<segment.Dot(segment),"H07 retries remain inside exact edge");
                }
            }
            assert(marks.Where(m=>m.Diameter).Select(m=>m.Value).SequenceEqual(new[]{15d,10,6}) &&
                marks.Single(m=>m.Through).Value==6,"through only on smallest diameter");
            var depths=marks.Where(m=>!m.Diameter).ToArray();
            assert(depths[0].First==depths[1].First && depths[0].Second!=depths[1].Second &&
                depths[0].Value==4 && depths[1].Value==10 && edges[depths[0].First][0].Y==(back?0:20),"one real datum");
            int middle=marks.Single(m=>m.Diameter && m.Index==1).First;
            Block(()=>StepWitness.Read(cut,0,20,edges.Where((e,i)=>i!=middle).ToArray()),"H37");
            Block(()=>StepWitness.Read(cut,0,20,edges.Append(edges[middle]).ToArray()),"H37");
            var target=DrillLayout.Plan(new[]{cut},20,Array.Empty<Footprint>(),420,297,null,.75).Single();
            assert(target.Scale==1 && target.Box.Inside(target.Center,180,80,0) &&
                !target.Box.Inside(target.Center,179,80,0),"section reserves H07 dimension rails");
        }
        foreach(bool horizontal in new[]{true,false}){
            var start=new Point(90,120);
            double midpoint=horizontal?start.X:start.Y;
            Footprint Label(Point p,double span)=>new Footprint(p,span,4,horizontal?0:Math.PI/2);
            bool Fits(params Footprint[] labels)=>StepWitness.ClearDiameter(labels,horizontal,midpoint,6,.75);
            assert(!Fits() && !Fits(Label(start,14)) && !Fits(Label(start,4.6)) &&
                Fits(Label(start,4.4)),"through text must clear both lines and configured margin");
            var choices=StepWitness.OuterPositions(start,horizontal,6);
            assert(choices.Length==6 && choices.All(p=>Fits(Label(p,15))) &&
                choices.All(p=>horizontal?p.Y==start.Y:p.X==start.X),"outside candidates stay on native dimension line");
            assert(!Fits(Label(choices[0],3),Label(choices[1],3)),"split fragments cannot straddle extension lines");
            assert(!Fits(Label(start,3),Label(choices[1],3)),"suffix not checked in isolation");
        }
        assert(StepWitness.DiameterText(new[]{"<MOD-DIAM>","6","贯穿"},.006,true),"linked through display");
        foreach(var text in new[]{"6贯穿","<MOD-DIAM>6","<MOD-DIAM>60贯穿","<MOD-DIAM>6贯穿贯穿"})
            assert(!StepWitness.DiameterText(new[]{text},.006,true),"incorrect step text "+text);
        assert(!StepWitness.DiameterText(new[]{"<MOD-DIAM>1","0"},.010,false),"split diameter");
    }
}
