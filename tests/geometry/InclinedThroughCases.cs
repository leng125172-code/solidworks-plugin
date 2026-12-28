using System;
using System.Linq;
using System.IO;
using SWOffline.Profiles;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Kind=SWOffline.Layout.SlotProfile.Kind;

internal static class InclinedThroughCases {
    const double Height=80,Thickness=12,Pitch=16,Radius=3;
    static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
    static LayeredPlate Make(double[] degrees,Kind kind,bool reverse,BoreGeometry[] bores=null,double extra=0){
        double width=40*degrees.Length;
        var cuts=degrees.Select((angle,i)=>{
            double rad=angle*Math.PI/180;
            var u=new Point(Math.Cos(rad),Math.Sin(rad));
            var n=new Point(-u.Y,u.X)*Radius;
            var center=new Point(20+40*i,40);
            var a=center-u*(Pitch/2);
            var b=center+u*(Pitch/2);
            var edges=new Edge[]{
                new(a-n,b-n),new(b-n,b+n,b,Math.PI,b+u*Radius),
                new(b+n,a+n),new(a+n,a-n,a,Math.PI,a-u*Radius)};
            if(reverse)edges=edges.Reverse().Select(e=>new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid)).ToArray();
            var layer=new SlotProfile.Layer(kind==Kind.FrontBlind?7:0,kind==Kind.RearBlind?5:Thickness,edges,width);
            return new Cut((Pitch*2*Radius+Math.PI*Radius*Radius)*(kind==Kind.Through?Thickness:5),new[]{layer});
        }).ToArray();
        if(reverse)Array.Reverse(cuts);
        return new LayeredPlate(width,Height,Thickness,width*Height*Thickness-cuts.Sum(c=>c.Volume)-extra,cuts,bores??Array.Empty<BoreGeometry>());
    }

    internal static void Run(Action<bool,string> assert){
        foreach(var direction in new[]{new Point(12,0),new Point(0,-5),new Point(12,5),new Point(-12,5)}){
            var entry=new WindowEntrances();
            var vectors=new[]{direction,direction*(-1)};
            entry.ObserveRails(vectors,1);
            assert(!entry.NeedsLayers,"open rim alone does not identify a closed slot");
            entry.ObserveRails(vectors,3);
            assert(entry.NeedsLayers==(direction.X*direction.Y!=0),"inclined split arcs vs axis aligned route");
        }
        MixedBores(assert);
        var seed=Path.Combine(AppContext.BaseDirectory,"../../../../../offline/templates.json");
        var templates=new ProfileStore(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).Load(seed);
        foreach(var angles in new[]{new[]{30d},new[]{-60d},new[]{0d,90,45},
                                    new[]{0d,90,-30,30,0},new[]{-45d,90,45,0,-30,60,0}})
        foreach(bool reverse in new[]{false,true}){
            var plate=Make(angles,Kind.Through,reverse);
            if(!reverse)foreach(var source in templates.profiles){
                var profile=CornerProfile.Create(source,"inclined");
                var zones=profile.Zones();
                double w=profile.widthMm,h=profile.heightMm;
                var sheet=LayeredSheet.Choose(plate.Width,Height,Thickness,false,w,h,zones,true,1);
                assert(Math.Max(plate.Width,Height)*sheet.Scale>=55 && Math.Max((plate.Width+Thickness)/Math.Sqrt(2),
                    (plate.Width+Thickness+2*Height)/Math.Sqrt(6))*sheet.IsoScale>=30,"readable main and isometric view");
                var pinned=LayeredSheet.Choose(plate.Width,Height,Thickness,false,w,h,zones,true,
                    sheet.Scale,sheet.Main,sheet.Side,sheet.Iso,sheet.IsoScale);
                var sections=LayeredCutLayout.Plan(plate,pinned,w,h,zones);
                assert(LayeredCutCheck.Required(plate,sections).Length==0 && pinned.RearScale==0 &&
                    pinned.Scale==sheet.Scale && pinned.Main.Equals(sheet.Main) &&
                    pinned.Side.Equals(sheet.Side) && pinned.Iso.Equals(sheet.Iso),"preserve through-only views");
                var boxes=new[]{
                    new Footprint(sheet.Main,plate.Width*sheet.Scale+46,Height*sheet.Scale+48,0),
                    new Footprint(sheet.Side,Thickness*sheet.Scale+22,Height*sheet.Scale+42,0),
                    new Footprint(sheet.Iso,(plate.Width+Thickness)/Math.Sqrt(2)*sheet.IsoScale+6,
                        (plate.Width+Thickness+2*Height)/Math.Sqrt(6)*sheet.IsoScale+6,0)};
                assert(zones.Conflict(boxes,3)==null && boxes.All(b=>b.Inside(w,h,3)),
                    "inclined layout clears template");
            }
            var spans=LayeredLengths.Read(plate);
            var widths=LayeredWidths.Read(plate);
            var locations=LayeredLocations.Read(plate);
            assert(plate.Matches(Make(angles,Kind.Through,!reverse)),"order independent mixed slots");
            assert(plate.Sites.Length==angles.Length && plate.Sites.All(s=>s.Type==Kind.Through) &&
                !plate.NeedsBack && LayeredDepths.Read(plate).Length==0,"no blind depth for through slot");
            assert(spans.Length==angles.Length && widths.Length==angles.Length &&
                locations.Length==angles.Length*2,"one span, width and coordinate pair per slot");
            for(int i=0;i<angles.Length;i++){
                var span=spans.Single(s=>s.Site==i);
                var width=widths.Single(s=>s.Site==i);
                double x=20+40*i;
                char axis=angles[i]==0?'X':angles[i]==90?'Y':'A';
                assert(!width.Back && width.Axis==((axis=='A')?'A':axis=='X'?'Y':'X') &&
                    width.ThroughLabel && !width.Reference && Near(width.Value,6) && Near(width.Anchor.X,x),
                    "through label attached to local rail pair");
                assert(width.LabelMatches(new[]{"6.00"," 贯穿"},false) &&
                    !width.LabelMatches(new[]{"6"},false) && !width.LabelMatches(new[]{"6 贯穿"},true) &&
                    !width.LabelMatches(new[]{"8 贯穿"},false),"through width requires correct suffix and value");
                assert(!span.Back && !span.Open && span.Axis==axis && Near(span.Value,16) && Near(span.Total,22) &&
                    Near(span.Anchor.X,x) && Near(span.Anchor.Y,40),"slot pitch and total independent of slope");
                if(axis=='A'){
                    var angle=new LayeredAngles(plate,span,width);
                    assert(Near(angle.Degrees,Math.Abs(angles[i])) &&
                        Near(span.Angle,(angles[i]+180)%180) &&
                        Math.Sign(span.Second.Center.Y-span.First.Center.Y)==Math.Sign(angles[i]),
                        "inclined rail acute angle and signed centre slope");
                }
                var locX=locations.Single(l=>l.Site==i && l.Axis==0);
                var locY=locations.Single(l=>l.Site==i && l.Axis==1);
                assert(!locX.Back && !locY.Back && locX.SlotCenter==(axis=='A') && locY.SlotCenter==(axis=='A') &&
                    Near(locX.Value,axis=='X'?x-8:x) && Near(locY.Value,axis=='Y'?32:40),
                    "inclined midpoint vs axial first end");
            }
        }
        foreach(var kind in new[]{Kind.FrontBlind,Kind.RearBlind}){
            var angles=new[]{-30d};
            var blind=Make(angles,kind,true);
            var width=LayeredWidths.Read(blind).Single();
            assert(width.LabelMatches(new[]{"6,00"},false) && !width.LabelMatches(new[]{"6 贯穿"},false) &&
                !width.LabelMatches(new[]{"6","贯穿"},false),"reject stale through on blind slot");
            var depth=LayeredDepths.Read(blind).Single();
            bool rear=kind==Kind.RearBlind;
            assert(!blind.Matches(Make(angles,Kind.Through,false)) && !width.ThroughLabel && width.Back==rear &&
                blind.NeedsBack==rear && depth.Type==kind && Near(depth.Web,7) &&
                Near(depth.FrontDepth,rear?0:5) && Near(depth.RearDepth,rear?5:0),
                "same inclined footprint with retained web must not carry through suffix");
        }
    }
    static void MixedBores(Action<bool,string> assert){
        // Axis-aligned slots with a blind floor and a rear counterbore, no window.
        var axes=new[]{0d,90d};
        var blind=new BoreGeometry{X=20,Y=15,Size=new BoreGeometry.Spec(
            BoreGeometry.Kind.Blind,BoreGeometry.Side.Front,8,0,6)};
        var rear=new BoreGeometry{X=60,Y=15,Size=new BoreGeometry.Spec(
            BoreGeometry.Kind.Counterbore,BoreGeometry.Side.Rear,6,12,4)};
        double removed=Math.PI*(16*6+9*8+36*4);
        var pair=Make(axes,Kind.Through,false,new[]{rear,blind},removed);
        assert(pair.NeedsBack && pair.Bores.Length==2 && pair.Sites.Length==2 &&
            LayeredLocations.Read(pair).Length==4 && LayeredWidths.Read(pair).Length==2 &&
            LayeredLengths.Read(pair).Length==2,"axis slots keep independent annotations with rear recess");
        assert(pair.Matches(Make(axes,Kind.Through,true,new[]{blind,rear},removed)),
            "mixed slot and bore ordering independent");
        var front=new BoreGeometry{X=60,Y=15,Size=new BoreGeometry.Spec(
            BoreGeometry.Kind.Counterbore,BoreGeometry.Side.Front,6,12,4)};
        var flipped=Make(axes,Kind.Through,false,new[]{blind,front},removed);
        assert(!flipped.NeedsBack && !pair.Matches(flipped),"opposite machining side changes the draft");
        void RejectPair(BoreGeometry[] holes,double volume){
            try{Make(axes,Kind.Through,false,holes,volume);}
            catch(InvalidDataException){return;}
            throw new Exception("accepted stale or intersecting slot and bore plate");
        }
        RejectPair(new[]{blind},removed);
        RejectPair(new[]{blind,rear},removed+1);
        RejectPair(new[]{blind,new BoreGeometry{X=60,Y=40,Size=rear.Size}},removed);
    }
}
