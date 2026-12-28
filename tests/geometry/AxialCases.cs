using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Ring = SWOffline.Layout.AxialProfiles.Ring;
using Wall = SWOffline.Layout.AxialProfiles.Wall;
using Shape = SWOffline.Layout.HoleProfile.Shape;
using Kind = SWOffline.Layout.BoreGeometry.Kind;
using Side = SWOffline.Layout.BoreGeometry.Side;

internal static class AxialCases {
    internal static void Run(Action<bool,string> assert){
        // Fixture volume calculated independently from nominal dimensions in
        // examples/holes.py, including the unrounded 118 degree drill tips.
        const double removed=13157.289113056853;
        var source=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"sections.csv")).Skip(1)
            .Select(row=>row.Split(',').Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        Wall[] Walls(int sign)=>source.Select((r,i)=>{
            var a=new Ring(r[0],r[1],17+sign*r[2],r[4]);
            var b=new Ring(r[0],r[1],17+sign*r[3],r[5]);
            return i%2==0?new Wall(a,b):new Wall(b,a);
        }).Reverse().ToArray();

        var normal=AxialProfiles.Classify(17,-3,Walls(-1),removed);
        var reversed=AxialProfiles.Classify(17,37,Walls(1),removed);
        var back=AxialProfiles.Classify(-3,17,Walls(-1),removed);
        var shapes=new[]{Shape.Straight,Shape.Straight,Shape.Straight,Shape.Counterbore,
            Shape.Counterbore,Shape.Countersink,Shape.Stepped,Shape.Taper,Shape.Straight,
            Shape.Straight,Shape.Straight,Shape.ConicalShoulder};
        assert(normal.Length==12 && reversed.Length==12 && back.Length==12,"12 independent axes");
        for(int i=0;i<12;i++){
            var h=normal[i];
            var p=h.Profile;
            assert(h.X==15+30*(i%4) && h.Y==75-30*(i/4) && p.Type==shapes[i],"axis and shape "+i);
            assert(p.Rear==(i==4) && p.Through==(i!=1 && i!=2 && i!=10 && i!=11),"side and depth "+i);
            assert(Math.Abs(h.RemovedVolume-reversed[i].RemovedVolume)<1e-8 &&
                   Math.Abs(h.RemovedVolume-back[i].RemovedVolume)<1e-8 &&
                   reversed[i].Profile.Type==p.Type && reversed[i].Profile.Rear==p.Rear &&
                   back[i].Profile.Type==p.Type,"reverse and translate "+i);
        }
        assert(back[2].Profile.Rear && back[3].Profile.Rear && !back[4].Profile.Rear,"swap board faces");
        assert(Math.Abs(normal[1].RemovedVolume-300*Math.PI)<1e-8,"flat bottom volume");
        assert(Math.Abs(normal[2].RemovedVolume-16*Math.PI*(12+2.403442/3))<1e-8,"tip included in volume");
        assert(normal[10].Profile.Depth==16 && Math.Abs(normal[10].Profile.Remaining-1.446342)<1e-8,
               "thread pilot depth and bottom stock");
        assert(Math.Abs(back[11].Profile.Remaining-3.596558)<1e-8 && back[11].Profile.Depth==14,
               "reverse shoulder and drill tip");

        // The callout writer must not flatten a more complex profile to the
        // nearest legacy Spec. Grouping uses exact equality at 1e-6 mm.
        void Callout(AxialProfiles h,Kind kind,Side face,double pilot,double outer,double depth){
            var bore=BoreGeometry.ForCallout(h);
            var expected=new BoreGeometry.Spec(kind,face,pilot,outer,depth);
            assert(bore.X==h.X && bore.Y==h.Y && bore.Size.Equals(expected),
                $"callout at {h.X},{h.Y} {kind} {face} depth {depth}");
            assert(Math.Abs(bore.Size.RemovedVolume(h.Profile.Thickness)-h.RemovedVolume)<1e-8,
                "callout preserves removed volume");
        }
        void Block(AxialProfiles h){
            try{BoreGeometry.ForCallout(h);}
            catch(InvalidDataException e){
                assert(e.Message.Contains("H25") && e.Message.Contains($"X={h.X}") && e.Message.Contains($"Y={h.Y}"),
                    "complex callout must identify the affected center");
                return;
            }
            assert(false,"complex bore silently mapped to simple callout "+h.Profile.Type);
        }
        foreach(var set in new[]{normal,reversed,back}){
            bool flipped=ReferenceEquals(set,back);
            Callout(set[0],Kind.Through,Side.Both,8,0,0);
            Callout(set[1],Kind.Blind,flipped?Side.Rear:Side.Front,10,0,12);
            Callout(set[3],Kind.Counterbore,flipped?Side.Rear:Side.Front,7,13,5);
            Callout(set[4],Kind.Counterbore,flipped?Side.Front:Side.Rear,7,13,5);
            foreach(var index in new[]{2,5,6,7,10,11})Block(set[index]);
        }
        Ring End(double z,double d)=>new Ring(-7.5,19.25,z,d);
        var entry=new Wall(End(13.7,10.5),End(10.123456,10.5));
        foreach(bool rear in new[]{false,true}){
            AxialProfiles Profile(params Wall[] walls)=>AxialProfiles.Classify(rear?-5:13.7,rear?13.7:-5,walls).Single();
            var face=rear?Side.Rear:Side.Front;
            Callout(Profile(entry),Kind.Blind,face,10.5,0,3.576544);
            Callout(Profile(new Wall(End(-5,4.2),End(10.123456,4.2)),entry),Kind.Counterbore,face,4.2,10.5,3.576544);
            Block(Profile(entry,new Wall(End(10.123456,4.2),End(3,4.2)))); // blind counterbore
            Block(Profile(entry,new Wall(End(10.123456,10.5),End(8,4.2)),new Wall(End(8,4.2),End(-5,4.2))));
        }

        void Reject(string label,Wall[] walls,double? volume=null){
            try{AxialProfiles.Classify(17,-3,walls,volume);}
            catch(InvalidDataException){assert(true,label);return;}
            assert(false,label);
        }
        var all=Walls(-1);
        Reject("empty",Array.Empty<Wall>());
        Reject("duplicate wall",all.Concat(all.Take(1)).ToArray());
        Reject("missing drill tip",all.Where(w=>w.A.Diameter>0 && w.B.Diameter>0).ToArray(),removed);
        Reject("wrong volume",all,removed+1);
        Reject("undefined volume",all,double.NaN);
        Reject("bad center",new[]{new Wall(new Ring(0,1,17,8),new Ring(1,1,-3,8))});
        Reject("outside",new[]{new Wall(new Ring(0,0,18,8),new Ring(0,0,-3,8))});
        Reject("undefined",new[]{new Wall(new Ring(0,0,17,double.NaN),new Ring(0,0,-3,8))});
        Wall cylinder(double x,double start,double end)=>new Wall(new Ring(x,0,start,8),new Ring(x,0,end,8));
        Reject("opposed blind cavities",new[]{cylinder(0,17,14),cylinder(0,-3,1)});
        Reject("tangent",new[]{cylinder(0,17,-3),cylinder(8,17,-3)});
        Reject("intersecting taper",new[]{cylinder(0,17,-3),new Wall(new Ring(9,0,17,12),new Ring(9,0,-3,6))});
        assert(AxialProfiles.Classify(17,-3,new[]{cylinder(0,17,14),cylinder(3,-3,1)}).Length==2,
               "projected overlap without intersection");
    }
}
