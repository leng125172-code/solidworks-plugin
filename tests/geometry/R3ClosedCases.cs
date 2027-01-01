using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class R3ClosedCases {
    internal static void Run(Action<bool,string> assert){
        // TC-SLOT-03. The same off-centre cavity cut from opposite faces has
        // the same removed volume. Check the physical depth witnesses as well.
        Edge Arc(int x,int y,int sx,int sy){
            var c=new Point(x,y);
            var u=new Point(3*sx,0);var v=new Point(0,3*sy);
            return new Edge(c+u,c+v,c,Math.PI/2,c+(u+v)*(1/Math.Sqrt(2)));
        }
        var tl=Arc(20,45,-1,1);var tr=Arc(50,45,1,1);
        var bl=Arc(20,29,-1,-1);var br=Arc(50,29,1,-1);
        var rim=new[]{tl,new Edge(bl.A,tl.A),br,new Edge(tr.B,tl.B),
                       bl,new Edge(tr.A,br.A),tr,new Edge(bl.B,br.B)};
        // Split the upper-left corner in each projection. Each cylindrical
        // wall arrives with a verified sweep, in arbitrary order and winding.
        Edge Piece(Point center,double start,double end){
            Point At(double degrees){
                double angle=degrees*Math.PI/180;
                return center+new Point(Math.Cos(angle),Math.Sin(angle))*3;
            }
            return SlotFragments.JoinTrimmed(new[]{
                new Edge(At(start),At(end),center,0,At((start+end)/2))});
        }
        var left=Piece(tl.Center,180,150);
        var right=Piece(tr.Center,0,30);
        var leftLong=Piece(tl.Center,90,150);
        var rest=new[]{Piece(tr.Center,90,30),rim[1],br,rim[3],bl,rim[5],leftLong,rim[7]};
        var split=rest.Append(left).Append(right).ToArray();
        var joined=WindowCorners.JoinWalls(split);
        var single=WindowCorners.JoinWalls(rim.Skip(1).Append(leftLong).Append(left).ToArray());
        foreach(var contour in new[]{WindowCorners.JoinWalls(rim),single,joined})
            assert(contour.Length==8 && rim.All(e=>contour.Count(e.Same)==1),
                "R3 zero, one or two split corners recover all quarter arcs and straight edges");
        void Reject(Edge[] walls,string reason){
            try{WindowCorners.JoinWalls(walls);}
            catch(InvalidDataException e) when(e.Message.StartsWith("W14 ",StringComparison.Ordinal) ||
                                               e.Message.StartsWith("G53 ",StringComparison.Ordinal)){
                assert(true,reason);return;
            }
            assert(false,reason);
        }
        var withoutLeft=rest.Append(right).ToArray();
        Reject(withoutLeft,"R3 missing wall fragment");
        Reject(split.Append(left).ToArray(),"R3 duplicated wall fragment");
        Reject(withoutLeft.Append(Piece(tl.Center,180,510)).ToArray(),"R3 complementary arc with identical endpoints");
        Reject(withoutLeft.Append(Piece(tl.Center+new Point(.1,0),180,150)).ToArray(),"R3 displaced cylinder");
        Reject(split.Append(rim[1]).ToArray(),"R3 duplicated straight wall");
        LayeredPlate Plate(bool rear,Edge[] boundary){
            var layer=new SlotProfile.Layer(rear?0:10,rear?6:16,boundary,90,70);
            double volume=6*(36*22-9*(4-Math.PI));
            return new LayeredPlate(90,70,16,90*70*16-volume,
                new[]{new LayeredPlate.Void(volume,new[]{layer})});
        }
        assert(!Plate(false,rim).Matches(Plate(true,rim)),"R3 opposite entry invalidates review");
        foreach(bool rear in new[]{false,true}){
            var plate=Plate(rear,joined);
            assert(plate.Matches(Plate(rear,rim)),"R3 split walls preserve the reviewed cavity");
            assert(new LayeredReview(plate.Sites.Single()).Location=="左下边 17 / 26",
                "R3 review uses the physical lower-left datum on either face");
            var r=LayeredRadius.Read(plate).Single();
            assert(plate.NeedsBack==rear && r.Back==rear && !r.Through && !r.Individual &&
                r.Corners.Length==4 && r.Corners[0].Same(rear?tr:tl) &&
                r.Matches("4-R3") && !r.Matches("4-R3贯穿"),"R3 group anchored on visible upper left arc");
            var loc=LayeredLocations.Read(plate);
            assert(loc.All(m=>m.Back==rear) && loc.Select(m=>m.Value).SequenceEqual(new[]{17d,26}),
                "R3 rear view mirrors only the projection, not the datum");
            var spans=LayeredWidths.Read(plate).OrderBy(m=>m.Axis).ToArray();
            assert(spans.All(m=>m.Back==rear && !m.Reference && !m.ThroughLabel) &&
                spans.Select(m=>m.Axis).SequenceEqual("XY") &&
                spans.Select(m=>m.Value).SequenceEqual(new[]{36d,22}),"R3 blind spans on the entry face");
            foreach(double paper in new[]{420d,210d}){
                var zones=new SheetZones(paper,297,10,new[]{new ReservedArea{
                    name="title",x=paper==210?10:230,y=10,width=paper==210?190:180,height=56}});
                var plan=LayeredSheet.Choose(90,70,16,rear,paper,297,zones,true,1);
                foreach(var layout in new[]{plan,LayeredSheet.Choose(90,70,16,rear,paper,297,zones,true,
                    plan.Scale,plan.Main,plan.Side,plan.Iso,plan.IsoScale)}){
                    var sections=LayeredCutLayout.Plan(plate,layout,paper,297,zones);
                    assert(sections!=null && sections.Length==1 && zones.Conflict(new[]{sections[0].Box},3)==null &&
                        sections[0].Box.Inside(paper,297,10),"R3 single section fits "+paper+" rear="+rear);
                }
            }
            var cut=LayeredSections.Read(plate).Single();
            assert(cut.Faces==1 && Math.Abs(cut.Area-(70*16-22*6))<1e-6,"R3 section leaves a continuous web");
            // Section lies at X=35, with Y measured along the cut and Z from the rear.
            Point[] Line(double a,double b,double z)=>new[]{new Point(a,z),new Point(b,z)};
            var edges=new[]{Line(70,0,rear?16:0),Line(48,26,rear?6:10),
                            Line(0,26,rear?0:16),Line(70,48,rear?0:16)};
            var marks=LayeredDepthMarks.Read(plate,cut,edges);
            var depth=marks.Single(m=>!m.Reference);
            var web=marks.Single(m=>m.Reference);
            assert(depth.Role==(rear?"rear":"front") && depth.Value==6 && depth.First==2 && depth.Second==1 &&
                web.Role=="web" && web.Value==10 && web.First==(rear?1:0) && web.Second==(rear?0:1),
                "R3 depth and reference web use distinct stock faces and the same floor");
            foreach(var wrong in new[]{edges.Where((_,i)=>i!=1).ToArray(),edges.Append(edges[1]).ToArray()}){
                try{LayeredDepthMarks.Read(plate,cut,wrong);}
                catch(InvalidDataException e) when(e.Message.StartsWith("G66 ",StringComparison.Ordinal)){
                    assert(true,"R3 missing or duplicated floor rejected");continue;
                }
                assert(false,"R3 ambiguous floor accepted");
            }
        }
    }
}
