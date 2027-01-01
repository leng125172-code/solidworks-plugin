using System;
using System.IO;
using SWOffline.Layout;

internal static class LayeredCutCheckCases {
    internal static void Run(Action<bool,string> assert,LayeredPlate plate){
        void Reject(Action action,string label){
            try{action();throw new Exception("accepted "+label);}
            catch(InvalidDataException e){assert(e.Message.StartsWith("G64 "),label);}
        }
        var inverse=new double[]{1,0,0,0,1,0,0,0,1,.1291,.2069,0,1};
        var raw=new double[]{-.065,-.03,0,-.05865,-.03,0,.065,-.03,0,.05865,-.03,0};
        var converted=LayeredCutCheck.SheetLine(raw,inverse);
        LayeredCutCheck.Line(converted,new Point(69.1,176.9),new Point(189.1,176.9));
        Reject(()=>LayeredCutCheck.Line(converted,new Point(69.1,206.9),new Point(189.1,206.9)),"H13 wrong row");
        Reject(()=>LayeredCutCheck.SheetLine(raw,new double[12]),"missing inverse scale");
        inverse[12]=.5;
        LayeredCutCheck.Line(LayeredCutCheck.SheetLine(raw,inverse),new Point(99.1,191.9),new Point(159.1,191.9));
        // A vertical pocket cut in an offset parent view. The raw sketch,
        // a neighbouring cut and a twice-transformed line must all fail.
        var pocket=new[]{-.010,-.040,0,-.010,-.033,0,-.010,.040,0,-.010,.033,0};
        foreach(var k in new[]{.5,1.0,2.0}){
            var parent=new[]{1d,0,0,0,1,0,0,0,1,.137,.182,0,k};
            var sheet=LayeredCutCheck.SheetLine(pocket,parent);
            var low=new Point(137-10*k,182-35*k);
            var high=new Point(137-10*k,182+35*k);
            LayeredCutCheck.Line(sheet,low,high);
            Reject(()=>LayeredCutCheck.Line(pocket,low,high),"R3 raw sketch in sheet coordinates");
            Reject(()=>LayeredCutCheck.Line(LayeredCutCheck.SheetLine(sheet,parent),low,high),"R3 double transform");
            var delta=new Point(k,0);
            Reject(()=>LayeredCutCheck.Line(sheet,low+delta,high+delta),"R3 adjacent vertical section");
        }
        foreach(var cut in LayeredSections.Read(plate)){
            var u=(cut.End-cut.Start)*(1/cut.Length);
            var normal=new Point(-u.Y,u.X);
            var offset=new Point(40,50);
            var a=offset+cut.Start*.5;var b=offset+cut.End*.5;
            double[] Data(Point p,Point q)=>new[]{p.X*.001,p.Y*.001,0,q.X*.001,q.Y*.001,0};
            LayeredCutCheck.Line(Data(b+u*5,a-u*5),a,b);
            LayeredCutCheck.Line(new[]{a.X*.001,a.Y*.001,0,(a.X+u.X)*.001,(a.Y+u.Y)*.001,0,
                b.X*.001,b.Y*.001,0,(b.X-u.X)*.001,(b.Y-u.Y)*.001,0},a,b);
            Reject(()=>LayeredCutCheck.Line(Data(a+u,b),a,b),"missing start");
            Reject(()=>LayeredCutCheck.Line(Data(a,b+normal*.01),a,b),"skew trace");
            Reject(()=>LayeredCutCheck.Line(Data(a+normal,b+normal),a,b),"wrong parallel line");
            Reject(()=>LayeredCutCheck.Line(Data(a,a),a,b),"collapsed trace");
            Reject(()=>LayeredCutCheck.Line(new double[5],a,b),"truncated trace");
            var xyz=new[]{.012,-.043,-.010};
            double[] P(Point p)=>new[]{xyz[0]+.001*p.X,xyz[1]+.001*p.Y,xyz[2]+.007};
            var projected=LayeredCutCheck.Local(cut,P(cut.End),xyz);
            assert(Math.Abs(projected.X-cut.Length)<1e-7 && Math.Abs(projected.Y-7)<1e-7,"translated hatch point");
            Reject(()=>LayeredCutCheck.Local(cut,P(cut.Start+normal*.01),xyz),"hatch on wrong plane");
            var m=new[]{u.X,0,normal.X,u.Y,0,normal.Y,0,-1,0,.2,.15,0,.5};
            LayeredCutCheck.Orientation(cut,m,true,.5);
            Reject(()=>LayeredCutCheck.Orientation(cut,m,false,.5),"quarter turn");
            Reject(()=>LayeredCutCheck.Orientation(cut,m,true,1),"changed scale");
            m[2]=m[5]=0;
            Reject(()=>LayeredCutCheck.Orientation(cut,m,true,.5),"wrong section normal");
        }
    }
}
