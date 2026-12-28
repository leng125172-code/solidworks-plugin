using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class UndercutCases {
    internal static void Run(Action<bool,string> assert){
        var data=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"undercut-sections.csv"))
            .Skip(1).Select(line=>line.Split(',')).ToArray();
        double Num(string[] row,int i)=>double.Parse(row[i],CultureInfo.InvariantCulture);
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        foreach(var name in new[]{"tee","dovetail"}){
            bool tee=name=="tee";
            var rows=data.Where(r=>r[0]==name).ToArray();
            Point[] End(string index)=>rows.Where(r=>r[1]==index).OrderBy(r=>Num(r,2))
                .Select(r=>new Point(Num(r,4),Num(r,5))).ToArray();
            var left=End("0");var right=End("1");
            double x0=rows.Min(r=>Num(r,3)),x1=rows.Max(r=>Num(r,3)),volume=rows.Select(r=>Num(r,6)).Distinct().Single();
            assert(left.Length==(tee?12:8) && right.Length==left.Length && x0==0 && x1==66,name+" STEP ends");
            void Section(UndercutProfile p,Point[] first,Point[] last,double stockVolume){
                var cut=LayeredSections.Undercut(p);
                double thickness=p.Z1-p.Z0,area=stockVolume/(p.X1-p.X0);
                assert(Near(cut.Start.X,(p.X1-p.X0)/2) && Near(cut.End.X,cut.Start.X) &&
                    Near(cut.Start.Y,0) && Near(cut.End.Y,p.Y1-p.Y0) && Near(cut.Length,p.Y1-p.Y0) &&
                    cut.Faces==1 && cut.Voids.Length==(tee?2:1) && cut.Targets.Length==0 && Near(cut.Area,area),
                    name+" material area and local mid-X trace");
                var origin=new Point(p.Y0,p.Z0);
                void Check(Point[] loop,double measured)=>LayeredHatchCheck.Check(cut,thickness,
                    new[]{new LayeredHatchCheck.Face(measured,new[]{loop.Select(q=>q-origin).ToArray()})});
                Check(first,area);
                Check(last,area);
                void RejectCut(Point[] loop,double measured,string reason){
                    try{Check(loop,measured);}
                    catch(InvalidDataException e){assert(e.Message.StartsWith("G65 ",StringComparison.Ordinal),name+" "+reason);return;}
                    throw new Exception(name+" accepted "+reason);
                }
                // Translation of only the groove leaves removed area unchanged.
                RejectCut(first.Select(q=>q.X>p.Y0 && q.X<p.Y1?new Point(q.X+.25,q.Y):q).ToArray(),
                    area,"same-area displaced groove");
                RejectCut(last,area+1,"incorrect hatch area");
            }
            Section(new UndercutProfile(x0,x1,left,right,volume),left,right,volume);
            void Validate(UndercutProfile p,double dx=0,double dy=0,double dz=0,double offset=0){
                assert(p.Tee==tee && Near(p.X0,x0+dx) && Near(p.X1,x1+dx) &&
                    Near(p.Y0,-20+dy) && Near(p.Y1,20+dy) && Near(p.Z0,dz) && Near(p.Z1,16+dz),
                    name+" body bounds");
                assert(Near(p.Center,dy+offset) && Near(p.Opening,tee?10:12) &&
                    Near(p.Bottom,tee?20:12+16/Math.Sqrt(3)),name+" mouth, centre and floor");
                assert(Near(p.Depth,tee?11:8) && Near(p.NeckDepth,tee?6:0) && Near(p.Angle,tee?0:60),
                    name+" cut depths and floor angle");
            }
            void Reject(string reason,Point[] a,Point[] b,double? v=null,double? end=null){
                try{_ = new UndercutProfile(x0,end??x1,a,b,v??volume);}
                catch(InvalidDataException e){
                    assert(e.Message.StartsWith("G42 ",StringComparison.Ordinal),name+" "+reason);return;
                }
                assert(false,name+" accepted "+reason);
            }
            // CAD can enumerate either end in either winding and from any corner.
            Point[] Cycle(Point[] loop,int n)=>loop.Skip(n).Concat(loop.Take(n)).ToArray();
            for(int i=0;i<left.Length;i++){
                var a=Cycle(left,i);var b=Cycle(right,right.Length-i);
                Validate(new UndercutProfile(x0,x1,a,b,volume));
                Validate(new UndercutProfile(x0,x1,a.Reverse().ToArray(),b,volume));
                Validate(new UndercutProfile(x0,x1,a,b.Reverse().ToArray(),volume));
            }
            Point[] Moved(Point[] loop)=>loop.Select(p=>new Point(p.X+32.25+(Math.Abs(p.X)<20?3.5:0),p.Y-10.5)).ToArray();
            var shifted=new UndercutProfile(x0-83,x1-83,Moved(left),Moved(right),volume);
            Validate(shifted,-83,32.25,-10.5,3.5);
            Section(shifted,Moved(left),Moved(right),volume);
            // Vary the stock length, neck and flank angle independently of the atlas dimensions.
            Point[] Resized(Point[] loop)=>loop.Select(p=>new Point(
                Math.Abs(p.X)>=20?p.X:Math.Sign(p.X)*(Math.Abs(p.X)<10?4:11),
                p.Y==0 || p.Y==16?p.Y:tee && p.Y==10?13:9)).ToArray();
            var resized=new UndercutProfile(-6,44,Resized(left),Resized(right),50*(640-(tee?112:105)));
            Section(resized,Resized(left),Resized(right),50*(640-(tee?112:105)));
            assert(resized.Tee==tee && Near(resized.Depth,7) && Near(resized.NeckDepth,tee?3:0) &&
                Near(resized.Opening,8) && Near(resized.Bottom,22) && Near(resized.Angle,tee?0:45),
                name+" changed dimensions");
            Reject("invalid length",left,right,end:x0);
            Reject("nonfinite bound",left,right,end:double.PositiveInfinity);
            Reject("nonfinite volume",left,right,double.NaN);
            Reject("interior material removed",left,right,volume-2);
            Reject("different ends",left,Moved(right));
            Reject("missing end",null,right);
            Reject("missing point",left.Skip(1).ToArray(),right);
            void Both(string reason,Point[] loop,double? v=null)=>Reject(reason,loop,loop.Reverse().ToArray(),v);
            Both("bottom entry",left.Select(p=>new Point(p.X,16-p.Y)).ToArray());
            Both("noncyclic contour",left.OrderBy(p=>p.X).ThenBy(p=>p.Y).ToArray());
            Both("duplicate closure",left.Append(left[0]).ToArray());
            Both("zero edge",left.Skip(1).Append(left[1]).ToArray());
            // A shifted floor preserves area and volume but makes the two undercuts unequal.
            Both("asymmetric lower cut",left.Select(p=>Math.Abs(p.X)>=10 && Math.Abs(p.X)<20?
                new Point(p.X+1,p.Y):p).ToArray());
            Both("floor beyond side wall",left.Select(p=>Math.Abs(p.X)<20?new Point(p.X+12,p.Y):p).ToArray());
            // An ordinary groove of the same depth has no undercut.
            var plain=new[]{new Point(-20,0),new Point(20,0),new Point(20,16),new Point(5,16),
                new Point(5,8),new Point(-5,8),new Point(-5,16),new Point(-20,16)};
            Both("straight groove",plain,66*560);
        }
    }
}
