using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class SlotFragmentCases {
    internal static void Run(Action<bool,string> assert){
        double[][] Read(string file)=>File.ReadLines(Path.Combine(AppContext.BaseDirectory,file)).Skip(1)
            .Select(s=>s.Split(',').Select(v=>double.Parse(v,CultureInfo.InvariantCulture)).ToArray()).ToArray();
        Point At(double[] row,int i)=>new Point(row[i],row[i+1]);
        Edge Reverse(Edge e)=>new Edge(e.B,e.A,e.Center,0,e.Mid);
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        // Independent sections through the stock subtraction give the expected
        // whole arcs. Equal radii alone cannot distinguish opposite slot ends.
        var expected=Read("slot-walls.csv").Where(r=>r[0]<=10 && r[11]>0).Select(r=>(
            Low:r[1],High:r[2],Arc:new Edge(At(r,3),At(r,5),At(r,9),r[11],At(r,7)))).ToList();
        var walls=Read("slot-fragments.csv").GroupBy(r=>r[0]).ToArray();
        assert(walls.Length==23 && expected.Count==walls.Length,"B01-B10 complete round wall inventory");
        assert(walls.Any(w=>w.GroupBy(r=>r[1]).Any(g=>g.Count()>1)),"STEP fixture contains a split rim");
        foreach(var wall in walls){
            var levels=wall.GroupBy(r=>r[1]).OrderBy(g=>g.Key).ToArray();
            assert(levels.Length==2,"two rims per wall");
            Edge Rim(double[][] rows){
                var pieces=rows.Select(r=>new Edge(At(r,2),At(r,4),At(r,8),0,At(r,6))).ToArray();
                var joined=SlotFragments.Join(pieces);
                assert(Near(joined.Sweep,Math.PI/2) || Near(joined.Sweep,Math.PI),"quarter or half arc");
                assert(joined.Same(SlotFragments.Join(pieces.Reverse().Select(Reverse).ToArray())),
                    "STEP rim invariant under reversed traversal");
                return joined;
            }
            var lower=Rim(levels[0].ToArray());
            var upper=Rim(levels[1].ToArray());
            assert(lower.Same(upper),"same physical arc at both levels");
            var delta=lower.A-lower.Center;
            double area=Math.Sqrt(delta.Dot(delta))*lower.Sweep*(levels[1].Key-levels[0].Key);
            assert(wall.All(row=>Math.Abs(row[10]-area)<=Math.Max(1e-5,area*1e-7)),
                "reconstructed cylinder area matches measured wall");
            assert(expected.RemoveAll(e=>Near(e.Low,levels[0].Key) && Near(e.High,levels[1].Key) &&
                e.Arc.Same(lower))==1,"unique whole arc at matching section limits");
        }
        assert(expected.Count==0,"all measured section arcs accounted for");

        // Nonuniform seams straddling 360 degrees. Neither path order nor the
        // direction of each fragment may control which side of a slot is kept.
        var center=new Point(17,-6);
        Point AtAngle(double degrees){
            double t=degrees*Math.PI/180;
            return center+new Point(4*Math.Cos(t),4*Math.Sin(t));
        }
        Edge Arc(double a,double b)=>new Edge(AtAngle(a),AtAngle(b),center,0,AtAngle((a+b)/2));
        var first=Arc(295,331);var middle=Arc(331,402);var last=Arc(402,475);
        var full=new Edge(first.A,last.B,center,Math.PI,AtAngle(385));
        var pieces3=new[]{first,middle,last};
        for(int i=0;i<3;i++)for(int j=0;j<3;j++){
            if(i==j)continue;
            for(int mask=0;mask<8;mask++){
                var chain=new[]{i,j,3-i-j}.Select((n,k)=>(mask&(1<<k))==0?pieces3[n]:Reverse(pieces3[n])).ToArray();
                assert(full.Same(SlotFragments.Join(chain)),"mixed orientation and order across circle seam");
            }
        }
        var quarter=new Edge(first.A,AtAngle(385),center,Math.PI/2,AtAngle(340));
        assert(quarter.Same(SlotFragments.Join(new[]{Reverse(Arc(331,385)),first})),"split quarter circle");
        void Reject(string reason,params Edge[] data){
            try{SlotFragments.Join(data);}
            catch(InvalidDataException e){
                assert(e.Message.StartsWith("G53 ",StringComparison.Ordinal),reason);return;
            }
            assert(false,"accepted invalid fragments "+reason);
        }
        Reject("missing",null);
        Reject("empty");
        Reject("missing middle",first,last);
        Reject("missing tail",first,middle);
        Reject("duplicated",first,middle,last,middle);
        Reject("reverse duplicate",first,Reverse(first),middle,last);
        Reject("overlapping arcs",Arc(295,400),Arc(380,475));
        Reject("connected backtracking",Arc(0,100),Arc(100,80),Arc(80,180));
        Reject("too long",first,middle,last,Arc(475,495));
        Reject("full circle",Arc(0,90),Arc(90,180),Arc(180,270),Arc(270,360));
        Reject("major arc",Arc(20,290));
        Reject("zero span",Arc(20,20));
        Reject("wrong center",first,new Edge(middle.A,middle.B,center+new Point(.1,0),0,middle.Mid),last);
        Reject("wrong radius",first,new Edge(middle.A,middle.B,center,0,center),last);
        Reject("misplaced midpoint",first,new Edge(middle.A,middle.B,center,0,AtAngle(333)),last);
        Reject("off-circle endpoint",first,middle,new Edge(last.A,last.B+new Point(.1,0),center,0,last.Mid));
    }
}
