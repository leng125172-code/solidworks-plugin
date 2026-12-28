using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // G02/G03. The caller verifies straight, planar walls running the full X span.
    // Each end loop is cyclic, with Point.X = model Y and Point.Y = model Z in mm.
    internal sealed class UndercutProfile {
        internal readonly bool Tee;
        internal readonly double X0,X1,Y0,Y1,Z0,Z1,Center,Opening,Bottom,Depth,NeckDepth,Angle;
        const double Epsilon=1e-6;
        static bool Near(double a,double b)=>Math.Abs(a-b)<=Epsilon;
        static void Require(bool ok,string message){
            if(!ok)throw new InvalidDataException("G42 "+message);
        }

        // Start at the bottom left corner and follow the left stock wall upward.
        // Keeping connectivity rejects crossed edges even when the vertex set matches.
        static Point[] Order(Point[] loop){
            Require(loop!=null && (loop.Length==8 || loop.Length==12),"端面轮廓不完整或包含额外结构。");
            double l=loop.Min(p=>p.X),r=loop.Max(p=>p.X),b=loop.Min(p=>p.Y),t=loop.Max(p=>p.Y);
            int n=loop.Length;
            bool Corner(Point p)=>Near(p.X,l) && Near(p.Y,b);
            int start=Array.FindIndex(loop,Corner);
            Require(start>=0 && loop.Count(Corner)==1,"无法定位端面左下角。");
            int step=Near(loop[(start+1)%n].X,l)?1:-1;
            var a=Enumerable.Range(0,n).Select(i=>loop[(start+step*i+n)%n]).ToArray();
            Require(Near(a[1].X,l) && Near(a[1].Y,t) && Near(a[n-2].X,r) && Near(a[n-2].Y,t) &&
                Near(a[n-1].X,r) && Near(a[n-1].Y,b) && Near(a[2].Y,t) && Near(a[n-3].Y,t),
                "仅支持从板件正 Z 面开口的矩形板通长槽。");
            int f=n/2-1;
            var left=a[f];var right=a[f+1];
            double run=a[2].X-left.X;
            Require(left.X-l>Epsilon && r-right.X>Epsilon && a[n-3].X-a[2].X>Epsilon &&
                run>Epsilon && right.X-a[n-3].X>Epsilon && Near(run,right.X-a[n-3].X) &&
                Near(left.Y,right.Y) && left.Y-b>Epsilon && t-left.Y>Epsilon,
                "请核对槽口、底宽、两侧对称性及余厚。");
            if(n==12){
                Require(Near(a[3].X,a[2].X) && Near(a[4].X,left.X) &&
                    Near(a[7].X,right.X) && Near(a[8].X,a[9].X) &&
                    Near(a[3].Y,a[4].Y) && Near(a[3].Y,a[7].Y) && Near(a[3].Y,a[8].Y) &&
                    t-a[3].Y>Epsilon && a[3].Y-left.Y>Epsilon,"T 形槽颈部或台肩不一致。");
            }
            return a;
        }

        internal UndercutProfile(double x0,double x1,Point[] left,Point[] right,double volume){
            Require(Point.Finite(x0) && Point.Finite(x1) && x1-x0>Epsilon &&
                Point.Finite(volume) && volume>0,"端面位置或实体体积无效。");
            var a=Order(left);var b=Order(right);
            int n=a.Length,f=n/2-1;
            Require(n==b.Length && a.Zip(b,(p,q)=>Near(p.X,q.X) && Near(p.Y,q.Y)).All(same=>same),
                "两端槽形或位置不同，不能按通长槽标注。");
            X0=x0;X1=x1;Y0=a[0].X;Y1=a[n-1].X;Z0=a[0].Y;Z1=a[1].Y;
            Tee=n==12;
            Opening=a[n-3].X-a[2].X;
            Center=a[2].X+Opening/2;
            Bottom=a[f+1].X-a[f].X;
            Depth=Z1-a[f].Y;
            NeckDepth=Tee?Z1-a[3].Y:0;
            Angle=Tee?0:Math.Atan2(Depth,(Bottom-Opening)/2)*180/Math.PI;
            double area=Tee?Opening*NeckDepth+Bottom*(Depth-NeckDepth):Depth*(Opening+Bottom)/2;
            double expected=((Y1-Y0)*(Z1-Z0)-area)*(X1-X0);
            Require(Point.Finite(expected) && expected>0 && area>0 && (Tee || (Angle>0 && Angle<90)) &&
                Math.Abs(volume-expected)<=Math.Min(.005,expected*1e-7),
                "实体体积与通长槽截面不一致，请核对中间截面及其他切除。");
        }
    }
}
