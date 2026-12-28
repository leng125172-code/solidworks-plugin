using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using static SWOffline.Layout.BoreGeometry;

internal static class ThreadArcCases {
    internal static void Run(Action<bool,string> assert){
        var fields=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"M12.properties"))
            .Select(line=>line.Split('=')).ToDictionary(pair=>pair[0],pair=>pair[1]);
        var holes=HoleSchedule.Read(k=>fields[k],"TapPlate",4).Select(record=>{
            var p=record.Site.Profile;
            var wall=p.Through?new Spec(Kind.Through,Side.Both,p.Walls[0].A,0,0):
                new Spec(Kind.Blind,Side.Front,p.Walls[0].A,0,p.Depth,p.FullDepth-p.Depth);
            return new BoreGeometry{X=record.Site.X,Y=record.Site.Y,Size=new Spec(wall,record)};
        }).ToArray();
        foreach(bool back in new[]{false,true})
        foreach(double scale in new[]{.5,2.0}){
            string view=back?"Back":"Front";
            double sign=back?-1:1,tx=back ? 0.32 : 0.04,ty=.083;
            var m=new double[]{sign,0,0,0,1,0,0,0,sign,tx,ty,0,scale};
            // Raw sheet coordinates in metres. Two adjacent pieces can belong to one object.
            double[] Arc(double x,double diameter=12,double y=30,int piece=0){
                double cx=tx+sign*x*scale/1000,cy=ty+y*scale/1000,r=diameter*scale/2000;
                return new double[]{0,0,0,0,cx+(piece==2?0:r),cy+(piece==2?r:0),0,
                    cx,cy+(piece==1?r:-r),0,cx,cy,0,0,0,1,1};
            }
            void Check(bool expected,string label,params double[][][] objects){
                bool accepted=true;
                try{WizardTap.CheckArcs(view,holes,m,objects);}
                catch(InvalidDataException e) when(e.Message.StartsWith("H45 ",StringComparison.Ordinal)){
                    accepted=false;
                }
                assert(accepted==expected,view+" thread arcs "+scale+" "+label);
            }
            var coarse=new[]{Arc(20)};
            var fine=new[]{Arc(80)};
            var plain=new[]{Arc(110)};
            var split=new[]{Arc(20,piece:1),Arc(20,piece:2)};
            Check(true,"one visible",fine);
            Check(true,"split and reordered",fine,split);
            if(!back)Check(true,"through and blind",fine,new[]{Arc(50)},coarse);
            Check(false,"same count with plain Ø12",fine,plain);
            Check(false,"duplicate site in separate objects",coarse,new[]{Arc(20)});
            Check(false,"one object spanning different sites",new[]{Arc(20),Arc(80)});
            Check(false,"pilot diameter",new[]{Arc(20,10.2)});
            Check(false,"oversize nominal",new[]{Arc(80,14)});
            Check(false,"wrong ordinate",new[]{Arc(80,y:31)});
            Check(false,"opposite projection",new[]{Arc(-20)});
            var wrongEnd=Arc(20);
            wrongEnd[8]-=.001;
            Check(false,"end radius mismatch",new[]{wrongEnd});
            Check(false,"empty thread object",Array.Empty<double[]>());
            Check(false,"truncated arc",new[]{new double[16]});
            var badCenter=Arc(80);
            badCenter[10]=double.NaN;
            Check(false,"invalid centre",new[]{badCenter});
        }
    }
}
