using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class EdgeFinishCases {
    internal static void Run(Action<bool,string> assert){
        double[] Tip(double x,double y,double dx,double dy)=>new[]{x,y,0,dx,dy,0};
        var ax=Tip(0,0,1,0);var ay=Tip(0,0,0,1);
        assert(EdgeFinishProfile.ArrowAxis(ax,Tip(.009,0,-1,0))=='Z',"equal bevel horizontal");
        assert(EdgeFinishProfile.ArrowAxis(Tip(0,.009,0,-1),ay)=='Y',"equal bevel vertical");
        foreach(var bad in new[]{null,new double[3],ax,Tip(.009,.009,1,0),Tip(0,.009,1,0),
            Tip(.009,0,0,1),Tip(.009,0,0,0),Tip(double.NaN,0,1,0)})
            assert(EdgeFinishProfile.ArrowAxis(ax,bad)=='?',"ambiguous bevel direction");
        bool Text(bool radial,params string[] text)=>NominalText.EdgeFinish(text,.003,radial);
        assert(Text(false,"3") && Text(false,"3,00") && Text(true,"R3") && Text(true,"R","3.00"),"edge literal");
        assert(!Text(false,"3贯穿") && !Text(false,"3","贯穿") && !Text(false,"(3)") &&
            !Text(false,"R3") && !Text(true,"R3",".00") && !Text(true,"R","3贯穿") &&
            !Text(true,"R") && !Text(true,"R4"),"reject misleading edge dimension");
        void Reject(Action action,string name){
            try{action();}
            catch(InvalidDataException){assert(true,name);return;}
            assert(false,name);
        }
        Edge[] Outline(params Point[] pts)=>Enumerable.Range(0,pts.Length)
            .Select(i=>new Edge(pts[i],pts[(i+1)%pts.Length])).ToArray();

        // Measured X=33 sections of examples/grooves/{equal,unequal,outside,inside}.step.
        // YZ coordinates relative to the lower left stock corner (Y=-20, Z=0).
        const string legs="V1|A|R3|LEGS|+Z|66,40,16,6,3,0,0";
        const string angleY="V1|A|R3|ANGLE_Y|+Z|66,40,16,6,26.565051177,0,0";
        const string angleZ="V1|A|R3|ANGLE_Z|+Z|66,40,16,3,63.434948823,0,0";
        const string outside="V1|A|R3|OUTER|+Z|66,40,16,6,6,0,0";
        const string inside="V1|A|R3|INNER|+Z|66,40,16,5,5,20,12";
        const double outerVolume=41730.10603623233,innerVolume=58434.093030394215;
        var equal=new EdgeFinishProfile("CHAMFER",66,40,16,3,3,0,0,41943);
        var unequal=new EdgeFinishProfile("CHAMFER",66,40,16,6,3,0,0,41646);
        var outer=new EdgeFinishProfile("OUTER",66,40,16,6,6,0,0,outerVolume);
        var inner=new EdgeFinishProfile("INNER",66,40,16,5,5,20,12,innerVolume);
        var eq=Outline(new(0,0),new(40,0),new(40,16),new(3,16),new(0,13));
        var ne=Outline(new(0,0),new(40,0),new(40,16),new(6,16),new(0,13));
        var convex=Outline(new(0,0),new(40,0),new(40,16),new(6,16),new(0,10));
        convex[3]=new Edge(new(6,16),new(0,10),new(6,10),Math.PI/2,new(1.7573593128807161,14.242640687119286));
        var concave=Outline(new(0,0),new(40,0),new(40,28),new(20,28),new(20,21),new(15,16),new(0,16));
        concave[4]=new Edge(new(20,21),new(15,16),new(15,21),Math.PI/2,new(18.535533905932738,17.464466094067262));
        foreach(var e in new[]{convex[3],concave[4]}){
            double r=Math.Abs(e.A.X-e.B.X);
            double D(Point p,Point target)=>(p-target).Dot(p-target);
            double Hit(Point p)=>Math.Sqrt(D(p,e.Mid));
            var opposite=e.Center-(e.Mid-e.Center);
            foreach(bool reverse in new[]{false,true}){
                var a=reverse?e.B:e.A;
                var b=reverse?e.A:e.B;
                Edge Read(Func<Point,double> distance)=>EdgeFinishProfile.Fillet(a,b,e.Center,r,distance);
                assert(Read(Hit).Same(e),"trimmed YZ corner independent of edge direction");
                Reject(()=>Read(q=>Math.Sqrt(D(q,opposite))),"major arc with same endpoints");
                Reject(()=>Read(q=>0),"untrimmed carrier circle");
                Reject(()=>Read(q=>1),"neither witness on edge");
                Reject(()=>Read(q=>double.NaN),"invalid closest point");
            }
        }
        foreach(var e in new[]{convex[3],concave[4],eq[3],ne[3]}){
            var pick=EdgeFinishProfile.Pick(e);
            var reverse=EdgeFinishProfile.Pick(new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid));
            double D(Point pt)=>(pt-e.Center).Dot(pt-e.Center);
            assert((pick-reverse).Dot(pick-reverse)<1e-12,"section pick survives reversed endpoints");
            if(e.Sweep==0)assert(Math.Abs((pick-e.A).Dot(pick-e.A)-(pick-e.B).Dot(pick-e.B))<1e-12,
                "chamfer picked inside the span");
            else assert(Math.Abs(D(pick)-D(e.A))<1e-9 && D(pick)>D((e.A+e.B)*.5),
                "section fillet pick is on the arc rather than chord");
        }
        void Check(EdgeFinishProfile p,string record,double area,Edge[] edges){
            p.Bind("A",record);
            foreach(var bad in new[]{null,"",record.Replace("V1","V2"),record.Replace("R3",""),record.Replace("R3","-"),
                record.Replace("+Z","-Z"),record.Replace("R3","R\n3"),record.Replace("66,40","40,66"),
                record.Replace("40,16","40,17"),record+",1",record.Substring(0,record.LastIndexOf(','))})
                Reject(()=>p.Bind("A",bad),"invalid edge treatment record");
            Reject(()=>p.Bind("B",record),"wrong edge treatment configuration");
            for(int i=0;i<edges.Length;i++){
                var shuffled=edges.Skip(i).Concat(edges.Take(i)).Reverse().Select((e,j)=>
                    j%2==0?new Edge(e.B,e.A,e.Center,e.Sweep,e.Mid):e).ToArray();
                var indices=p.Match(area,shuffled);
                assert(indices.Length==edges.Length && indices.Distinct().Count()==edges.Length &&
                    indices.Select((j,k)=>shuffled[j].Same(edges[k])).All(v=>v),"ordered YZ edge references");
            }
            Reject(()=>p.Match(area+.1,edges),"section area mismatch");
            Reject(()=>p.Match(double.NaN,edges),"missing section area");
            Reject(()=>p.Match(area,edges.Skip(1).ToArray()),"missing base");
            var altered=edges.ToArray();
            altered[0]=altered[1];
            Reject(()=>p.Match(area,altered),"duplicate edge");
            foreach(var e in edges.Where(item=>item.Sweep>0)){
                foreach(var replacement in new[]{
                    new Edge(e.A,e.B),new Edge(e.A,e.B,e.Center,3*Math.PI/2,e.Center-(e.Mid-e.Center)),
                    new Edge(e.A,e.B,e.Center,e.Sweep,e.Center-(e.Mid-e.Center)),
                    new Edge(e.A,e.B,e.Center+new Point(1,0),e.Sweep,e.Mid)}){
                    var changed=edges.Select(item=>item.Same(e)?replacement:item).ToArray();
                    Reject(()=>p.Match(area,changed),"incorrect radius centre, sweep, midpoint or chord");
                }
            }
        }
        Check(equal,legs.Replace("16,6,3","16,3,3"),635.5,eq);
        Check(unequal,legs,631,ne);
        Check(outer,outside,632.2743338823082,convex);
        Check(inner,inside,885.3650459150637,concave);
        Reject(()=>unequal.AngleOffset(1),"no angle mode selected");
        unequal.Bind("A",angleY);
        assert(unequal.ReferenceIndex==2 && Math.Abs(unequal.Degrees-26.565051177)<1e-6 &&
            StepWitness.AngleText(new[]{"26.5651°"},unequal.Degrees) &&
            !StepWitness.AngleText(new[]{"63.4349°"},unequal.Degrees),"Y distance and reference");
        foreach(double k in new[]{5d/6,1,1.5,2}){
            var q=unequal.AngleOffset(k);
            assert(q.X>6*k && q.Y>16*k && (q.Y-16*k)*2<q.X-6*k,"Y acute sector");
        }
        unequal.Bind("A",angleZ);
        assert(unequal.ReferenceIndex==4 && Math.Abs(unequal.Degrees-63.434948823)<1e-6 &&
            StepWitness.AngleText(new[]{"63.4349°"},unequal.Degrees) &&
            !StepWitness.AngleText(new[]{"63°"},unequal.Degrees),"Z distance and reference");
        foreach(double k in new[]{5d/6,1,1.5,2}){
            var q=unequal.AngleOffset(k);
            assert(q.X<0 && q.Y<13*k && (13*k-q.Y)*2>-q.X,"Z acute sector");
        }
        foreach(var bad in new[]{angleY.Replace("ANGLE_Y","ANGLE_Z"),angleZ.Replace("ANGLE_Z","ANGLE_Y"),
            angleY.Replace("26.565051177","63.434948823"),angleZ.Replace("63.434948823","26.565051177"),
            angleY.Replace("26.565051177","26"),angleY.Replace("26.565051177","90"),
            angleZ.Replace("63.434948823","0"),legs.Replace("16,6,3","16,3,6"),legs.Replace("LEGS","OUTER")})
            Reject(()=>unequal.Bind("A",bad),"unverified angle, reversed legs or wrong mode");
        Reject(()=>outer.Bind("A",outside.Replace("OUTER","LEGS")),"round as chamfer");
        Reject(()=>inner.Bind("A",inside.Replace("20,12","20,28")),"total height as lift");
        var swapped=Outline(new(0,0),new(40,0),new(40,16),new(3,16),new(0,10));
        Reject(()=>unequal.Match(631,swapped),"same-area reversed legs");
        Reject(()=>new EdgeFinishProfile("CHAMFER",66,40,16,6,3,0,0,41645),"wrong volume");
        Reject(()=>new EdgeFinishProfile("OUTER",66,40,16,6,6,0,0,double.NaN),"missing volume");
        Reject(()=>new EdgeFinishProfile("OUTER",66,40,16,6,5,0,0,outerVolume),"noncircular corner");
        Reject(()=>new EdgeFinishProfile("INNER",66,40,16,5,5,20,0,innerVolume),"no shoulder lift");
        Reject(()=>new EdgeFinishProfile("CHAMFER",66,40,16,6,16,0,0,39072),"vanishing side wall");
        Reject(()=>new EdgeFinishProfile("OTHER",66,40,16,6,3,0,0,41646),"unknown treatment");
    }
}
