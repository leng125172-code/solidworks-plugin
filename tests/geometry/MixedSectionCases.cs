using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class MixedSectionCases {
    internal static void Run(Action<bool,string> assert){
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        // The vertical section through the pocket is X=50, t=Y.
        var a=new Point(30,10);var b=new Point(70,10);
        var c=new Point(70,30);var d=new Point(30,30);
        var rim=new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)};
        var pocket=new LayeredPlate.Void(8000,new[]{new SlotProfile.Layer(6,16,rim,100)});
        BoreGeometry Hole(double x,Side side=Side.Both,double y=60)=>new BoreGeometry{
            X=x,Y=y,Size=side==Side.Both?new BoreGeometry.Spec(Kind.Through,Side.Both,10,0,0):
                new BoreGeometry.Spec(Kind.Counterbore,side,10,20,5)};
        LayeredSections Section(params BoreGeometry[] holes){
            var volume=100*120*16-8000-holes.Sum(h=>h.Size.RemovedVolume(16));
            var plate=new LayeredPlate(100,120,16,volume,new[]{pocket},holes);
            var cuts=LayeredSections.Read(plate);
            for(int i=0;i<plate.Bores.Length;i++){
                var h=plate.Bores[i];
                var assigned=cuts.Where(cut=>cut.Targets.Contains(~i)).ToArray();
                if(h.Size.Type==Kind.Through){
                    assert(assigned.Length==0,"plain bore needs no target");continue;
                }
                var axis=assigned.Single();
                var v=axis.End-axis.Start;
                assert(Near((h.X-axis.Start.X)*v.Y,(h.Y-axis.Start.Y)*v.X) &&
                    axis.Voids.Count(band=>band.Site==~i)==2,"unique bore target on axis");
            }
            return cuts.Single(section=>section.Targets.Contains(0));
        }
        const double baseline=120*16-20*10;
        var simple=Section(Hole(53));
        var wall=simple.Voids.Single(v=>v.Site<0);
        assert(Near(wall.Left,56) && Near(wall.Right,64) && Near(simple.Area,baseline-8*16) &&
            simple.Faces==2 && simple.Targets.SequenceEqual(new[]{0}) && simple.Sites.SequenceEqual(new[]{0}) &&
            simple.Crossings.SequenceEqual(new[]{0,-1}),"mixed offset chord leaves two separate faces");
        Face Material(double area,params Point[] points)=>new Face(area,new[]{points});
        LayeredHatchCheck.Check(simple,16,new[]{
            Material(56*16-200,new Point(0,0),new Point(56,0),new Point(56,16),new Point(30,16),
                new Point(30,6),new Point(10,6),new Point(10,16),new Point(0,16)),
            Material(56*16,new Point(64,0),new Point(120,0),new Point(120,16),new Point(64,16))});
        foreach(var side in new[]{Side.Front,Side.Rear}){
            bool rear=side==Side.Rear;
            var cut=Section(Hole(50,side));
            assert(cut.Targets.SequenceEqual(new[]{0,~0}),"share blind pocket and bore plane");
            var outer=cut.Voids.Single(v=>v.Site<0 && Near(v.Left,50));
            var pilot=cut.Voids.Single(v=>v.Site<0 && Near(v.Left,55));
            assert(Near(outer.Low,rear?0:11) && Near(outer.High,rear?5:16) &&
                Near(pilot.Low,rear?5:0) && Near(pilot.High,rear?16:11) && cut.Faces==2 &&
                Near(cut.Area,baseline-10*11-20*5),"mixed counterbore orientation and shoulder");
            var off=Section(Hole(56,side));
            assert(off.Targets.SequenceEqual(new[]{0}),"offset chord is not a depth target");
            var partial=off.Voids.Single(v=>v.Site<0);
            assert(off.Faces==1 && Near(partial.Left,52) && Near(partial.Right,68) &&
                Near(partial.Low,outer.Low) && Near(off.Area,baseline-16*5),"outer chord without pilot");
            var miss=Section(Hole(61,side));
            assert(miss.Faces==1 && miss.Crossings.Length==1 && Near(miss.Area,baseline),"cut misses entire bore");
            foreach(double x in new[]{55d,60d}){
                try{Section(Hole(x,side));throw new Exception("accepted tangent cut");}
                catch(InvalidDataException ex){assert(ex.Message.StartsWith("G62 "), "pilot or outer tangency rejected");}
            }
        }
        var multiple=Section(Hole(53),Hole(50,Side.Rear,100));
        assert(multiple.Faces==3 && multiple.Crossings.Length==3 &&
            Near(multiple.Area,baseline-8*16-10*11-20*5),"separate pilots split independent islands");
    }
}
