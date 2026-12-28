using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;
using Ring=SWOffline.Layout.AxialProfiles.Ring;
using Wall=SWOffline.Layout.AxialProfiles.Wall;

internal static class SinkCases {
    internal static void Run(Action<bool,string> assert){
        const string upper="<MOD-DIAM> <hw-thruholedia> <hw-thru>";
        const string lower="<HOLE-SINK><MOD-DIAM> <hw-csdia> X <hw-csang>";
        assert(SinkDefinitions(upper,lower),"linked countersink");
        assert(!SinkDefinitions(upper,lower.Replace("<hw-csang>","90°")) &&
            !SinkDefinitions(upper.Replace("<hw-thruholedia>","7"),lower) &&
            !SinkDefinitions(upper,lower.Replace("SINK","SPOT")),"literal or counterbore rejected");
        void Block(Action action,string code){
            try{action();assert(false,"expected "+code);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith(code),code+" actual "+ex.Message);}
        }
        const string row="H06|45|45|20|front|through|7|20|plain|0|0|0||D6|0|14|90";
        HoleDesign.Record Read(string s)=>HoleSchedule.Read(k=>k=="SWP_Holes"?"3|M|R|1":s,"M",1).Single();
        foreach(string suffix in new[]{"0|14","0|7|90","0|14|0","0|14|180","0|14|1","118|14|90","0|0|90"})
            Block(()=>Read(row.Replace("0|14|90",suffix)),"H20");
        Block(()=>Read(row.Replace("through|7|20","blind|7|12")),"H20");
        Block(()=>Read(row.Replace("plain|0|0|0|","pin|7|0|0|H7")),"H20");
        assert(Read(row.Replace("0|14|90","0|0|0")).Site.Profile.Type==HoleProfile.Shape.Straight,"legacy through");
        foreach(bool rear in new[]{false,true}){
            string alternate=(rear?row.Replace("front","back"):row).Replace("|90","|82");
            var angled=Read(alternate);
            double axial=Math.Round(3.5/Math.Tan(41*Math.PI/180),6);
            HoleProfile Measure(double depth)=>new HoleProfile(20,rear?
                new[]{new HoleProfile.Section(0,20-depth,7,7),new HoleProfile.Section(20-depth,20,7,14)}:
                new[]{new HoleProfile.Section(0,depth,14,7),new HoleProfile.Section(depth,20,7,7)});
            HoleDesign.Site[][] Group(double depth)=>HoleDesign.Group(
                new[]{new HoleDesign.Site("H06",45,45,Measure(depth))},new[]{angled},"M","R");
            assert(Group(axial).Length==1,"rounded transition for 82 degree sink");
            Block(()=>Group(axial+.000002),"H20");
            var r=Read(rear?row.Replace("front","back"):row);
            Ring At(double z,double d)=>new Ring(45,45,rear?20-z:z,d);
            var walls=new[]{new Wall(At(20,14),At(16.5,7)),new Wall(At(16.5,7),At(0,7))};
            var h=AxialProfiles.Classify(20,0,walls).Single();
            var actual=new HoleDesign.Site("H06",45,45,h.Profile);
            void Match(HoleDesign.Record rec)=>HoleDesign.Group(new[]{actual},new[]{rec},"M","R");
            Match(r);
            Block(()=>Match(Read(rear?row:row.Replace("front","back"))),"H20");
            Block(()=>Match(Read((rear?row.Replace("front","back"):row).Replace("|90","|82"))),"H20");
            var b=ForCallout(h,true);
            assert(b.Size.Type==Kind.Countersink && b.Size.Depth==3.5 && b.Size.HasMouth &&
                b.Size.NeedsSection && Math.Abs(b.Size.RemovedVolume(20)-h.RemovedVolume)<1e-7,"sink section volume");
            Block(()=>Expected(b.Size,1),"H20");
            b.Size=new Spec(b.Size,r);
            assert(Expected(b.Size,2)=="2X<MOD-DIAM>7贯穿"+(rear?"反面":"")+"<HOLE-SINK><MOD-DIAM>14X90°","H06 display");
            foreach(bool right in new[]{false,true}){
                b.X=right?75:45;
                var cut=LayeredSections.DrillCuts(120,90,20,new[]{b},false).Single();
                assert(cut.Faces==2 && Math.Abs(cut.Area-(2400-7*20-7*3.5/2))<1e-8,"H06 area");
                Point P(double x,double y)=>new Point(x,rear?20-y:y);
                Point[] Loop(int sign){
                    var end=sign<0?0:120;
                    return new[]{P(end,0),P(b.X+sign*3.5,0),P(b.X+sign*3.5,16.5),P(b.X+sign*7,20),P(end,20)};
                }
                var loops=new[]{Loop(-1),Loop(1)};
                var faces=loops.Select(l=>new Face(Math.Abs(l[0].X-l[1].X)*20-3.5*3.5/2,new[]{l})).ToArray();
                LayeredHatchCheck.Check(cut,20,faces);
                var edges=loops.SelectMany(l=>l.Select((p,i)=>new[]{l[(i+1)%l.Length],p})).ToArray();
                var target=new AxialWitness(cut,0,20,edges);
                assert(target.Sink && target.Stock==(rear?0:20) && target.At(P(b.X+(right?3.5:-3.5),16.5)),"correct shoulder and stock");
                Block(()=>new AxialWitness(cut,0,20,edges.Where((e,i)=>i!=target.StockRim).ToArray()),"H35");
                var tap=new BoreGeometry{X=15,Y=45,Size=new Spec(Kind.Blind,Side.Front,8,0,12,2.4)};
                var mixed=LayeredSections.DrillCuts(120,90,20,new[]{tap,b},false).Single();
                assert(mixed.Faces==2 && mixed.Targets.Length==2,"H06 with blind drill");
                tap.Y+=5;
                Block(()=>LayeredSections.DrillCuts(120,90,20,new[]{tap,b},false),"H32");
                assert(DrillLayout.Plan(new[]{cut},20,Array.Empty<Footprint>(),420,297,null,.75)!=null,"H06 readable plan");
            }
        }
    }
}
