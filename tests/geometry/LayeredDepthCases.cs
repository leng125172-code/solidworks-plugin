using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Cut=SWOffline.Layout.LayeredPlate.Void;
using Edge=SWOffline.Layout.WindowContour.Edge;
using Layer=SWOffline.Layout.SlotProfile.Layer;
using Kind=SWOffline.Layout.SlotProfile.Kind;

internal static class LayeredDepthCases {
    internal static void Run(Action<bool,string> assert,LayeredPlate baseline){
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        var cuts=LayeredDepths.Read(baseline);
        assert(cuts.Select(d=>d.Site).SequenceEqual(new[]{1,4,5,6,8,9}),"only six non-through sites");
        LayeredDepths Check(int number,Kind kind,double angle,double front,double rear,double web){
            var d=cuts.Single(x=>x.Site==number-1);
            var label="B"+number;
            assert(d.Type==kind && Near(d.Angle,angle),label+" section orientation");
            assert(Near(d.FrontDepth,front) && Near(d.RearDepth,rear) && Near(d.Web,web),
                label+" front, rear and web");
            var c=baseline.Sites[d.Site].Layers.First().Center;
            var delta=d.End-d.Start;
            bool Rim(Point pt)=>pt.X>=-1e-6 && pt.X<=150.000001 && pt.Y>=-1e-6 && pt.Y<=160.000001 &&
                (Near(pt.X,0) || Near(pt.X,150) || Near(pt.Y,0) || Near(pt.Y,160));
            assert(Rim(d.Start) && Rim(d.End) && (c-d.Start).Dot(c-d.End)<0 &&
                Near(delta.X*(c.Y-d.Start.Y),delta.Y*(c.X-d.Start.X)),label+" clipped cut through site");
            assert(Near(Math.Atan2(delta.Y,delta.X)*180/Math.PI,angle),label+" actual cut angle");
            return d;
        }
        void Band(LayeredDepths d,int index,double low,double high,double a,double b){
            var s=d.Layers[index];
            assert(Near(s.Low,low) && Near(s.High,high) && Near(s.LowWidth,a) && Near(s.HighWidth,b),
                "B"+(d.Site+1)+" wall limits "+index);
        }
        Band(Check(2,Kind.FrontBlind,90,6,0,10),0,10,16,10,10);
        var angled=Check(5,Kind.FrontBlind,120,7,0,9);
        assert(Near(angled.Start.X,75+100/Math.Sqrt(3)) && Near(angled.End.X,75-60/Math.Sqrt(3)),
            "B05 30 degree slot, transverse cut at 120 degrees");
        Band(angled,0,9,16,10,10);
        Band(Check(6,Kind.RearBlind,90,0,5,11),0,0,5,10,10);
        var opposed=Check(7,Kind.Opposed,90,5,6,5);
        Band(opposed,0,0,6,10,10);Band(opposed,1,11,16,10,10);
        var stepped=Check(9,Kind.Stepped,90,4,12,0);
        assert(stepped.ShoulderDepth==4,"B09 front shoulder");
        Band(stepped,0,0,12,8,8);Band(stepped,1,12,16,16,16);
        var dove=Check(10,Kind.Dovetail,90,8,0,8);
        assert(Near(dove.FlankAngle,60) && dove.Layers.Length==1,"B10 sloping walls not discrete steps");
        Band(dove,0,8,16,12+16/Math.Sqrt(3),12);

        LayeredDepths Single(params Layer[] layers){
            double volume=layers.Sum(l=>l.Area*(l.High-l.Low));
            var plate=new LayeredPlate(150,160,16,150*160*16-volume,new[]{new Cut(volume,layers)});
            return LayeredDepths.Read(plate).Single();
        }
        Layer Box(double low,double high,double w,double h){
            var a=new Point(75-w/2,80-h/2);var b=new Point(75+w/2,80-h/2);
            var c=new Point(75+w/2,80+h/2);var d=new Point(75-w/2,80+h/2);
            return new Layer(low,high,new[]{new Edge(a,b),new Edge(b,c),new Edge(c,d),new Edge(d,a)},150);
        }
        var tee=Single(Box(10,16,66,10),Box(5,10,66,20));
        assert(tee.Type==Kind.Tee && tee.FrontDepth==11 && tee.ShoulderDepth==6 && tee.Web==5,
            "tee neck measured from top face");
        Band(tee,0,5,10,20,20);Band(tee,1,10,16,10,10);
        var tall=Single(Box(0,5,10,24));
        assert(tall.Angle==0 && tall.RearDepth==5 && tall.Start.X==0 && tall.End.X==150,
            "vertical rear blind window");
        Band(tall,0,0,5,10,10);
        var rounded=Single(new Layer(10,16,baseline.Sites[7].Layers[0].Boundary,150));
        Band(rounded,0,10,16,22,22);
        var vertical=Single(new Layer(6,16,baseline.Sites[3].Layers[0].Boundary,150));
        assert(vertical.Angle==0 && vertical.Start.X==0 && vertical.End.X==150,"vertical blind slot");
        Band(vertical,0,6,16,8,8);

        void Reject(string label,LayeredPlate plate){
            try{LayeredDepths.Read(plate);}
            catch(InvalidDataException ex){assert(ex.Message.StartsWith("G60 ",StringComparison.Ordinal),label);return;}
            assert(false,"accepted "+label);
        }
        Reject("missing plate",null);
        foreach(var d in cuts){
            foreach(var layer in baseline.Sites[d.Site].Layers){
                var original=layer.Boundary[0];
                try{
                    layer.Boundary[0]=layer.Boundary[1];
                    Reject("duplicate rim B"+(d.Site+1),baseline);
                }finally{layer.Boundary[0]=original;}
            }
            var list=baseline.Sites[d.Site].Layers;
            if(list.Length<2)continue;
            try{Array.Reverse(list);Reject("reversed layer stack B"+(d.Site+1),baseline);}
            finally{Array.Reverse(list);}
        }
        assert(LayeredDepths.Read(baseline).Length==6,"depth fixture restored");
    }
}
