using System;
using System.IO;
using SWOffline.Layout;

internal static class ShaftThreadDisplayCases {
    // Sheet coordinates in mm. DisplayData returns metres, including the arc centre.
    static double[] Line(double x,double y,double endX,double endY)=>
        new double[]{0,0,0,0,x/1000,y/1000,0,endX/1000,endY/1000,0};

    static double[] Arc(double x,double y,double radius,bool ccw)=>
        new double[]{0,0,0,0,(x+radius)/1000,y/1000,0,x/1000,(y+(ccw?-radius:radius))/1000,0,
            x/1000,y/1000,0,0,0,1,ccw?1:0};

    internal static void Run(Action<bool,string> assert){
        const double left=41,axis=121,sideX=258,sideY=93,minor=9.85;
        foreach(bool right in new[]{false,true})
        foreach(var (scale,sideScale) in new[]{(.5,2.0),(2.0,.75)}){
            double edge=left+60*scale;
            double start=right?edge:left,end=start+(right?-20:20)*scale;
            double radius=minor*scale/2,top=axis+radius,bottom=axis-radius;
            double sideRadius=minor*sideScale/2;
            var upper=Line(start,top,end,top);
            var lower=Line(end,bottom,start,bottom);
            var lines=new[]{lower,upper};
            var arc=Arc(sideX,sideY,sideRadius,true);
            var arcs=new[]{arc};
            string id=$"external thread right={right} scale={scale} ";
            double Read(double[][] ls,double[][] curves,bool fromRight,double major=12)=>
                ShaftThreadDisplay.Check(fromRight,20,major,left,edge,axis,scale,sideX,sideY,sideScale,ls,curves);
            void Reject(string reason,Func<double> read){
                try{read();}
                catch(InvalidDataException){assert(true,id+reason);return;}
                assert(false,id+"accepted "+reason);
            }
            foreach(bool ccw in new[]{false,true}){
                var curve=Arc(sideX,sideY,sideRadius,ccw);
                assert(Math.Abs(Read(lines,new[]{curve},right)-minor)<1e-7,id+"270 degree arc ccw="+ccw);
                curve[16]=ccw?0:1;
                Reject("quarter arc",()=>Read(lines,new[]{curve},right));
            }
            Reject("opposite end",()=>Read(lines,arcs,!right));
            Reject("diameter at major",()=>Read(lines,arcs,right,minor));
            Reject("diameter above major",()=>Read(lines,arcs,right,9));
            Reject("missing line",()=>Read(new[]{upper},arcs,right));
            Reject("duplicate upper",()=>Read(new[]{upper,upper},arcs,right));
            Reject("third line",()=>Read(new[]{lower,upper,upper},arcs,right));
            Reject("short thread",()=>Read(new[]{lower,Line(start,top,(start+end)/2,top)},arcs,right));
            Reject("offset start",()=>Read(new[]{lower,Line(start+1,top,end+1,top)},arcs,right));
            Reject("sloping line",()=>Read(new[]{lower,Line(start,top,end,top+.5)},arcs,right));
            Reject("asymmetric radii",()=>Read(new[]{lower,Line(start,top+.5,end,top+.5)},arcs,right));
            Reject("line data truncated",()=>Read(new[]{lower,new double[9]},arcs,right));
            Reject("nonfinite line",()=>Read(new[]{lower,Line(start,top,double.NaN,top)},arcs,right));
            Reject("missing arc",()=>Read(lines,Array.Empty<double[]>(),right));
            Reject("two arcs",()=>Read(lines,new[]{arc,arc},right));
            Reject("arc data truncated",()=>Read(lines,new[]{new double[16]},right));
            Reject("off-centre arc",()=>Read(lines,new[]{Arc(sideX+1,sideY,sideRadius,true)},right));
            Reject("other minor diameter",()=>Read(lines,new[]{Arc(sideX,sideY,sideRadius+.5,true)},right));
            foreach(var (index,value) in new[]{(8,sideY/1000),(10,double.NaN),(15,0.0),(16,2.0)}){
                var invalid=(double[])arc.Clone();
                invalid[index]=value;
                Reject("invalid arc field "+index,()=>Read(lines,new[]{invalid},right));
            }
        }
    }
}
