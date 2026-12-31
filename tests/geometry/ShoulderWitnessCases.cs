using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class ShoulderWitnessCases {
    internal static void Run(Action<bool,string> assert){
        void Selection(string sequence,int expected,bool valid,int removed=0,bool stuck=false){
            // E and V are the intended edge and vertex. A/B are parent views,
            // X is an unrelated edge and W a vertex from the wrong section.
            var list=sequence.ToList();
            int changes=0;
            bool result=StepWitness.CheckSelection("A",expected,()=>list.Count,
                i=>"AB".Contains(list[i-1])?list[i-1].ToString():null,
                i=>{changes++;assert(i==removed,"only remove expected parent");if(!stuck)list.RemoveAt(i-1);},
                i=>list[i-1]=='W'?"B":"A",
                i=>i==1?list[i-1]=='E':"VW".Contains(list[i-1]));
            assert(result==valid && changes==(removed==0?0:1),"section selection "+sequence);
        }
        Selection("E",1,true);
        Selection("AE",1,true,1);
        Selection("EV",2,true);
        Selection("AEV",2,true,1);
        Selection("EAV",2,true,2);
        Selection("EVA",2,true,3);
        Selection("AEV",2,false,1,true);
        Selection("EBV",2,false);
        Selection("EW",2,false);
        Selection("EXV",2,false);
        Selection("E",2,false);
        Selection("AAV",2,false);
        Selection("EAVX",2,false);
        Selection("VE",2,false);
        Selection("AXV",2,false,1);
        void Block(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        foreach(bool back in new[]{false,true})foreach(bool vertical in new[]{false,true}){
            const double apex=16.403442;
            Ring At(double depth,double d)=>new Ring(105,15,back?depth:20-depth,d);
            var walls=new[]{new Wall(At(0,14),At(4,14)),new Wall(At(4,14),At(7,8)),
                new Wall(At(7,8),At(14,8)),new Wall(At(14,8),At(apex,0))};
            var actual=AxialProfiles.Classify(20,0,walls.Reverse()).Single();
            Block(()=>ForCallout(actual),"H25");
            var b=ForCallout(actual,true);
            var r=HoleSchedule.Read(k=>k=="SWP_Holes"?"6|Plate|R1|1":
                $"H12|105|15|20|{(back?"back":"front")}|blind|8|14|plain|0|0|0||D12|118|0|0|-|-|14@4@90","Plate",1).Single();
            HoleDesign.Group(new[]{new HoleDesign.Site("H12",105,15,actual.Profile)},new[]{r},"Plate","R1");
            b.Size=new Spec(b.Size,r);
            assert(b.Size.Type==Kind.Shoulder && b.Size.HasMouth && b.Size.SectionMarks==7 &&
                b.Size.HasDiameter(14) && b.Size.HasDiameter(8) && b.Size.Face==(back?Side.Rear:Side.Front),"H12 both rims");
            assert(Math.Abs(b.Size.RemovedVolume(20)-actual.RemovedVolume)<1e-7,"H12 four spans volume");
            assert(b.TipReview().Contains("Ø14 深 4，锥肩 90° 至深 7，Ø8 深 14，钻尖 118°，总深 16.403442，余厚 3.596558"),"H12 review");
            Block(()=>Expected(b.Size,1),"H40");
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{b},vertical).Single();
            assert(StepWitness.Count(cut)==7 && !StepWitness.IsStep(cut,0) && StepWitness.IsShoulder(cut,0),"H12 mark count");
            double x=vertical?15:105;
            Point P(double a,double depth)=>new Point(a,back?depth:20-depth);
            var loop=new[]{P(0,0),P(x-7,0),P(x-7,4),P(x-4,7),P(x-4,14),P(x,apex),P(x+4,14),
                P(x+4,7),P(x+7,4),P(x+7,0),P(cut.Length,0),P(cut.Length,20),P(0,20)};
            var edges=loop.Select((p,i)=>new[]{loop[(i+1)%loop.Length],p}).Reverse().ToArray();
            var marks=StepWitness.Read(cut,0,20,edges);
            foreach(var mark in marks)foreach(bool second in new[]{false,true}){
                var ends=edges[second?mark.Second:mark.First];
                var pick=mark.PickPoint(ends,second,false,20,out bool vertex);
                bool depth=second && !mark.Angular && !mark.Diameter;
                assert(vertex==depth,"H12 only depth terminates at a vertex");
                if(depth){
                    double dx=(vertical?-1:1)*(mark.Index==0?7:4);
                    assert(pick.Equals(P(x+dx,mark.Index==0?4:14)),"H12 land vs pilot vertex");
                    Block(()=>mark.PickPoint(new[]{pick,pick},true,false,20,out _),"H40");
                    Block(()=>mark.PickPoint(edges[mark.First],true,false,20,out _),"H40");
                }else assert(pick.Equals((ends[0]+ends[1])*.5) && !ends.Contains(pick),"H12 actual edge interior");
                assert(mark.PickPoint(ends.Reverse().ToArray(),second,false,20,out _).Equals(pick),"H12 invariant to edge order");
            }
            assert(marks.Where(m=>m.Diameter).Select(m=>m.Value).SequenceEqual(new[]{14d,8}),"two bore diameters");
            var depths=marks.Where(m=>m.DepthVertex.HasValue).ToArray();
            assert(depths.Length==2 && depths[0].First==depths[1].First && depths[0].Value==4 && depths[1].Value==14 &&
                depths.All(m=>edges[m.First].All(p=>p.Y==(back?0:20)) && edges[m.Second].Contains(m.DepthVertex.Value)),"both depth origins");
            var angles=marks.Where(m=>m.Angular).ToArray();
            assert(angles.Length==2 && angles[0].Value==90 && Math.Abs(angles[1].Value-118)<.0001 &&
                !edges[angles[0].First].Contains(P(x,apex)) && edges[angles[1].First].Contains(P(x,apex)),"separate angles");
            var tip=new AxialWitness(cut,0,20,edges);
            assert(!tip.Sink && tip.At(P(x,apex)) && Math.Abs(Math.Abs(tip.Stock-tip.Vertex.Y)-3.596558)<1e-8,"apex only");
            Block(()=>StepWitness.Read(cut,0,20,edges.Concat(edges).ToArray()),"H40");
            edges[angles[0].First]=edges[angles[1].First];
            Block(()=>StepWitness.Read(cut,0,20,edges),"H40");
        }
        assert(StepWitness.AngleText(new[]{"118","°"},117.99999) && StepWitness.AngleText(new[]{"90,00<MOD-DEG>"},90) &&
            !StepWitness.AngleText(new[]{"11","8°"},118) && !StepWitness.AngleText(new[]{"118°"},90) &&
            !StepWitness.AngleText(new[]{"90"},90),"angular display integrity");
    }
}
