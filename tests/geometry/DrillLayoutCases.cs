using System;
using System.Linq;
using SWOffline.Layout;

internal static class DrillLayoutCases {
    internal static void Run(Action<bool,string> assert){
        LayeredSections Cut(double y,double tip=2.4)=>new LayeredSections(120,20,y,new[]{
            new BoreGeometry{X=50,Y=y,Size=new BoreGeometry.Spec(BoreGeometry.Kind.Blind,
                BoreGeometry.Side.Front,8,0,12,tip)}
        });
        var empty=Array.Empty<Footprint>();
        var cuts=new[]{Cut(15),Cut(45)};
        var zones=new SheetZones(420,297,10,new[]{
            new ReservedArea{name="title",x=10,y=10,width=400,height=54},
            new ReservedArea{name="table",x=300,y=230,width=110,height=57}
        },true);
        var fixedViews=new[]{new Footprint(new Point(115,165),170,120,0),
            Footprint.Segment(new Point(45,245),new Point(355,255))};
        var plan=DrillLayout.Plan(cuts,20,fixedViews,420,297,zones,7);
        assert(plan!=null && plan.Length==2 && plan.All(p=>p.Scale==1),"two drill sections at full size");
        assert(plan.All(p=>zones.Conflict(new[]{p.Box},7)==null && p.Box.Inside(420,297,7) &&
            fixedViews.All(v=>!v.Conflicts(p.Box,7))) && !plan[0].Box.Conflicts(plan[1].Box,7),
            "clear frame, title, existing annotations and other cuts");
        var vertical=DrillLayout.Plan(new[]{cuts[0]},20,empty,65,200,null,.75).Single();
        assert(!vertical.Horizontal && vertical.Scale==1 && vertical.Box.Inside(vertical.Center,44,156,0),
            "rotate a drill section to use an available column");
        assert(!vertical.Box.Inside(vertical.Center,43,156,0) && !vertical.Box.Inside(vertical.Center,44,155,0),
            "depth and label reserves preserved");
        var small=DrillLayout.Plan(new[]{cuts[0]},20,empty,120,65,null,0);
        assert(small!=null && small.Single().Scale==.5,"half scale where the tip remains visible");
        assert(DrillLayout.Plan(new[]{Cut(15,.8)},20,empty,120,65,null,.75)==null,
            "no unreadably tiny drill points");
        var enlarged=DrillLayout.Plan(new[]{Cut(15,7.6)},20,empty,420,297,zones,.75);
        assert(enlarged!=null && enlarged.Single().Scale==2,"enlarge a thin residual web");
        assert(DrillLayout.Plan(cuts,20,empty,210,297,zones,.75)==null &&
            DrillLayout.Plan(cuts,20,empty,420,297,zones,double.NaN)==null,"invalid sheet settings");
        assert(DrillLayout.Plan(cuts,20,new[]{new Footprint(new Point(210,148.5),420,297,0)},
            420,297,zones,.75)==null,"no incomplete or overlaid drill layout");
    }
}
