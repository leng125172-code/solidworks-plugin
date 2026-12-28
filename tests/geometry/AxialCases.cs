using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Ring = SWOffline.Layout.AxialProfiles.Ring;
using Wall = SWOffline.Layout.AxialProfiles.Wall;
using Shape = SWOffline.Layout.HoleProfile.Shape;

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
