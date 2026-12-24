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
Console.WriteLine($"PASS {checks} geometry checks");
