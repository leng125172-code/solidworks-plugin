using System;
using SWOffline.Layout;

int checks=0;
void Assert(bool ok,string name){
    if(!ok)throw new Exception(name);
    checks++;
}
var box=new Footprint(new Point(0,0),10,2,0);
var edge=Footprint.Segment(new Point(-20,1),new Point(20,1));
Assert(box.Conflicts(edge,0),"tangent");
Assert(box.Conflicts(Footprint.Segment(new Point(0,5),new Point(0,-5)),0),"crossing");
Assert(box.Conflicts(new Footprint(new Point(0,0),1,1,0),0),"contained");
Assert(!box.Conflicts(new Footprint(new Point(7,3),2,2,0),1.4),"diagonal clearance");
Assert(box.Conflicts(new Footprint(new Point(7,3),2,2,0),Math.Sqrt(2)),"exact clearance");
Assert(!box.Conflicts(new Footprint(new Point(0,6.01),10,2,Math.PI/2),0),"vertical gap");
Assert(box.Conflicts(new Footprint(new Point(0,5.99),10,2,Math.PI/2),0),"vertical overlap");
for(int i=0;i<360;i++){
    double a=i*Math.PI/180;
    var u=new Point(Math.Cos(a),Math.Sin(a));
    var v=new Point(-u.Y,u.X);
    var p=new Point(152,101);
    var first=new Footprint(p,18,3,a);
    var next=new Footprint(p+v*4,18,3,a);
    Assert(Math.Abs(first.Gap(next)-1)<1e-8,"rotation");
    Assert(!next.Conflicts(first,.99),"near miss");
    Assert(first.Conflicts(next,1),"clearance");
    Assert(first.Conflicts(Footprint.Segment(p-u*50,p+u*50),0),"line");
    Assert(!first.Conflicts(Footprint.Segment(p+v*2,p+v*2),.49),"point");
}
var label=new Footprint(new Point(15,6),10,2,Math.PI/2);
Assert(label.Inside(20,12,1),"inside sheet");
Assert(!label.Inside(20,12,1.01),"outside margin");
Assert(!label.Inside(14,12,0),"outside sheet");
var crowded=new double[]{0,10,12.5,15,17.5,20,22.5};
var spaced=OrdinateSpacing.Solve(crowded,4.5,45);
Assert(spaced[0]==0 && spaced[1]==5 && spaced[6]==27.5,"minimal row displacement");
Assert(OrdinateSpacing.Solve(crowded,4.5,26.99)==null,"no room");
Assert(OrdinateSpacing.Solve(new double[]{5,6,7},4,13)[2]==13,"exact fit");
var rng=new Random(1224);
for(int i=0;i<200;i++){
    var a=new double[12];
    for(int k=1;k<a.Length;k++)a[k]=a[k-1]+rng.NextDouble()*10;
    var r=OrdinateSpacing.Solve(a,4.5,52);
    var again=OrdinateSpacing.Solve(r,4.5,52);
    Assert(r[0]==a[0] && r[11]<=52,"fixed origin and bounds");
    for(int k=1;k<r.Length;k++){
        Assert(r[k]-r[k-1]>=4.5-1e-9,"order and clearance");
        Assert(Math.Abs(r[k]-again[k])<1e-9,"no drift");
    }
}
Console.WriteLine($"PASS {checks} geometry checks");
