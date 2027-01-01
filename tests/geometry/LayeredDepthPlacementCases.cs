using System;
using System.Collections.Generic;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Layer=SWOffline.Layout.SlotProfile.Layer;

internal static class LayeredDepthPlacementCases {
    internal static void Run(Action<bool,string> assert,LayeredPlate baseline){
        var cuts=LayeredSections.Read(baseline);
        double[] Options(int number,string role,double scale)=>LayeredDepthPlacement.Plan(
            cuts.Single(s=>s.Targets.Contains(number-1)),number-1,role,scale);
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        var roles=new Dictionary<int,string[]>{
            {2,new[]{"front","web"}},{5,new[]{"front","web"}},{6,new[]{"rear","web"}},
            {7,new[]{"front","rear","web"}},{9,new[]{"shoulder"}}
        };
        foreach(double scale in new[]{.5,1d,2d}){
            foreach(var cut in cuts){
                var chosen=new List<double>();
                foreach(int site in cut.Targets){
                    var mouth=cut.Voids.Where(v=>v.Site==site).ToArray();
                    double left=mouth.Min(v=>v.Left)*scale,right=mouth.Max(v=>v.Right)*scale;
                    foreach(var role in roles[site+1]){
                        var options=Options(site+1,role,scale);
                        string label="B"+(site+1)+" "+role;
                        assert(options.Length>0 && options.Distinct().Count()==options.Length,label+" unique alternatives");
                        assert(options.All(c=>Point.Finite(c) && c>=-3 && c<=cut.Length*scale+3 &&
                            Math.Min(Math.Abs(c-left),Math.Abs(c-right))<=30.000001),label+" short leaders");
                        assert(options.All(c=>cut.Voids.All(v=>c<=Math.Min(v.Left,v.TopLeft)*scale-2.999999 ||
                            c>=Math.Max(v.Right,v.TopRight)*scale+2.999999)),label+" clear of all projected voids");
                        var first=options[0];
                        assert(chosen.All(o=>Math.Abs(first-o)>=5.999999),label+" separate on shared section");
                        chosen.Add(first);
                    }
                }
            }
            assert(Near(Options(2,"front",scale)[0],135*scale-3),"front dimension moves with mouth");
            assert(Near(Options(2,"web",scale)[0],145*scale+3),"front reference opposite column");
            assert(Near(Options(6,"rear",scale)[0],105*scale+3),"rear dimension moves with mouth");
            assert(Near(Options(6,"web",scale)[0],95*scale-3),"rear reference opposite column");
            assert(Near(Options(9,"shoulder",scale)[0],52*scale-3),"step uses wider upper mouth");
            double station=100/Math.Sin(Math.PI/3);
            assert(Near(Options(5,"front",scale)[0],(station-5)*scale-3),"oblique station measured along cut");
            assert(Near(Options(7,"front",scale)[0],55*scale-3) &&
                Near(Options(7,"rear",scale)[0],65*scale+3) && Near(Options(7,"web",scale)[0],55*scale-9),
                "opposed front, rear and web at fixed paper offsets");
        }
        assert(cuts.All(c=>LayeredDepthPlacement.Fits(c,.5)),"A3 depth positions fit");
        assert(!LayeredDepthPlacement.Fits(cuts.Single(c=>c.Targets.Contains(6)),.25),"reject too narrow B07 web column before CAD");
        foreach(var cut in cuts){
            var u=(cut.End-cut.Start)*(1/cut.Length);
            foreach(bool horizontal in new[]{true,false}){
                foreach(double sign in new[]{-1d,1d}){
                    // Local X,Y,Z translated by (12,-31,7) mm. Both possible
                    // quarter turns must retain the paper offset and face.
                    var origin=new[]{.012,-.031,.007};
                    double[] m=horizontal?
                        new[]{sign*u.X,0,-u.Y,sign*u.Y,0,u.X,0,-sign,0,.2,.1,0,.5}:
                        new[]{0,sign*u.X,-u.Y,0,sign*u.Y,u.X,sign,0,0,.2,.1,0,.5};
                    var axis=new LayeredDepthAxis(cut,m,origin,.5,horizontal);
                    var point=axis.Paper(19,11);
                    var edge=new[]{new Point(41,11),new Point(35,11)};
                    var pick=axis.EdgeMidpoint(edge);
                    assert(Near(pick.X,point.X) && Near(pick.Y,point.Y),
                        "section edge midpoint scales model station once, either projection and sign");
                    double t=((12+cut.Start.X)*u.X+(-31+cut.Start.Y)*u.Y)*.5+19;
                    assert(axis.HorizontalDimension!=horizontal &&
                        Near(point.X,200+sign*(horizontal?t:9)) && Near(point.Y,100+sign*(horizontal?-9:t)),
                        "view rotation, nonzero model origin and absolute paper offset");
                }
            }
        }
        var p=new Point(55,11);var q=new Point(65,11);
        assert(LayeredDepthMarks.SameEdge(q,p,new[]{p,q}),"reversed end points remain linked");
        assert(!LayeredDepthMarks.SameEdge(new Point(55,6),new Point(65,6),new[]{p,q}),"other face rejected");
        assert(!LayeredDepthMarks.SameEdge(new Point(56,11),q,new[]{p,q}),"same level alone insufficient");
        var shared=cuts.Single(c=>c.Targets.Contains(5));
        assert(LayeredDepthPlacement.Plan(shared,2,"front",1).Length==0,"incidental open cut has no depth");
        assert(LayeredDepthPlacement.Plan(shared,8,"web",1).Length==0,"through step has no web");
        assert(Options(2,"rear",1).Length==0 && Options(2,"unknown",1).Length==0,"wrong role blocked");
        foreach(double invalid in new[]{0,-1,double.NaN,double.PositiveInfinity})
            assert(Options(5,"front",invalid).Length==0,"invalid paper scale");

        // A T-shaped pocket has a wider foot. Both shoulders and the bottom
        // must remain clear even when the neck alone would leave more room.
        LayeredSections Tee(double center){
            Layer Band(double halfWidth,double low,double high){
                var points=new[]{new Point(10,center-halfWidth),new Point(70,center-halfWidth),
                    new Point(70,center+halfWidth),new Point(10,center+halfWidth)};
                return new Layer(low,high,points.Select((p,i)=>new Edge(p,points[(i+1)%4])).ToArray(),80);
            }
            var layers=new[]{Band(10,5,10),Band(5,10,16)};
            double volume=60*(20*5+10*6);
            return LayeredSections.Read(new LayeredPlate(80,80,16,80*80*16-volume,
                new[]{new LayeredPlate.Void(volume,layers)})).Single();
        }
        var tee=Tee(40);
        double[] Columns(LayeredSections s,string role)=>LayeredDepthPlacement.Plan(s,0,role,.5);
        var columns=new[]{"front","neck","web"}.Select(r=>Columns(tee,r).First()).OrderBy(v=>v).ToArray();
        assert(columns.All(c=>c<=12 || c>=28) && columns[1]-columns[0]>=6 && columns[2]-columns[1]>=6,
            "T pocket column separation and floor clearance");
        assert(Columns(Tee(11),"front").Any(v=>v<0),"left extension available at stock edge");
        assert(Columns(Tee(69),"neck").Any(v=>v>40),"right extension available at stock edge");
    }
}
