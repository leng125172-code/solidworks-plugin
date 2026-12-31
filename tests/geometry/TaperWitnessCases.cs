using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class TaperWitnessCases {
    internal static void Run(Action<bool,string> assert){
        void Block(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException e){assert(e.Message.StartsWith(code),code+" actual "+e.Message);}
        }
        foreach(bool rear in new[]{false,true}){
            Ring At(double z,double d)=>new Ring(105,45,rear?z:20-z,d);
            var actual=AxialProfiles.Classify(20,0,new[]{new Wall(At(20,8),At(0,10))}).Single();
            Block(()=>ForCallout(actual),"H25");
            var b=ForCallout(actual,true);
            HoleDesign.Record Row(bool back)=>HoleSchedule.Read(k=>k=="SWP_Holes"?"5|A|R1|1":
                $"H08|105|45|20|{(back?"back":"front")}|through|8|20|plain|0|0|0||D8|0|0|0|-|10@10","A",1).Single();
            var site=new HoleDesign.Site("H08",105,45,actual.Profile);
            Block(()=>HoleDesign.Group(new[]{site},new[]{Row(!rear)},"A","R1"),"H20");
            HoleDesign.Group(new[]{site},new[]{Row(rear)},"A","R1");
            b.Size=new Spec(b.Size,Row(rear));
            assert(b.Size.Type==Kind.Taper && b.Size.NeedsSection && b.Size.HasMouth && b.Size.SectionMarks==2 &&
                b.Size.HasDiameter(10) && b.Size.HasDiameter(8) && b.Size.Face==(rear?Side.Rear:Side.Front),"H08 both rims");
            assert(Math.Abs(b.Size.RemovedVolume(20)-actual.RemovedVolume)<1e-7,"H08 frustum");
            assert(b.TipReview().Contains("大端 Ø10，小端 Ø8，锥度 1:10"),"H08 review");
            Block(()=>Expected(b.Size,1),"H39");
            var cut=LayeredSections.DrillCuts(120,90,20,new[]{b},false).Single();
            assert(StepWitness.Count(cut)==2 && StepWitness.IsTaper(cut,0),"H08 mark count");
            Point P(int sign,bool small)=>new Point(105+sign*(small?4:5),rear!=small?0:20);
            var edges=new[]{new[]{P(1,true),P(1,false)},new[]{P(-1,false),P(-1,true)}};
            var marks=StepWitness.Read(cut,0,20,edges);
            foreach(var m in marks){
                assert(m.First==1 && m.Second==0 && !m.Through && m.Diameter && m.Value==(m.Index==0?10:8),"H08 endpoint diameters");
                foreach(int side in new[]{-1,1}){
                    var p=P(side,m.Index==1);
                    var pair=edges[side==1?m.Second:m.First];
                    var target=m.PickPoint(pair,side==1,true,20,out bool vertex);
                    assert(vertex && target.Equals(p),"H08 paper selection uses the specified opening");
                    Block(()=>m.PickPoint(pair,side!=1,true,20,out _),"H39");
                    assert(m.EndVertex(p,side,20) && !m.EndVertex(new Point(p.X,20-p.Y),side,20) &&
                        !m.EndVertex(p,-side,20) && !m.EndVertex(P(side,m.Index!=1),side,20),"H08 same rim only");
                }
            }
            Block(()=>StepWitness.Read(cut,0,20,edges.Concat(edges).ToArray()),"H39");
            edges[0][1]=P(-1,false);
            Block(()=>StepWitness.Read(cut,0,20,edges),"H39");
        }
    }
}
