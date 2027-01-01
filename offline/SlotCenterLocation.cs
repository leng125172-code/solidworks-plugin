using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // 2021 SP5.1 reports unscaled offsets from IView.Position in metres.
    // The annotation position can be the arc endpoint, not its centre.
    internal static class SlotCenterLocation {
        internal enum Match { Unreadable, Other, Single, Grouped }
        internal static Match Find(bool grouped,int count,Func<int,double[]> position,
                                   double[] view,double scale,Point targetMm,double toleranceMm){
            if(count<0 || grouped && count==0 || position==null ||
                view==null || view.Length<2 || !Point.Finite(view[0]) || !Point.Finite(view[1]) ||
                !Point.Finite(scale) || scale<=0 ||
                !Point.Finite(toleranceMm) || toleranceMm<=0)return Match.Unreadable;
            int n=Math.Max(1,count);
            for(int i=0;i<n;i++){
                var p=position(i);
                if(p==null || p.Length<3 || !Point.Finite(p[0]) || !Point.Finite(p[1]) || !Point.Finite(p[2]))
                    return Match.Unreadable;
                double x=(view[0]+p[0]*scale)*1000,y=(view[1]+p[1]*scale)*1000;
                if(!Point.Finite(x) || !Point.Finite(y))return Match.Unreadable;
                // Even swCenterMark_Single can return IsGrouped with one member.
                if(Math.Abs(x-targetMm.X)<toleranceMm && Math.Abs(y-targetMm.Y)<toleranceMm)
                    return n!=1?Match.Grouped:Match.Single;
            }
            return Match.Other;
        }

        // Independently require four rays meeting on the sheet. The extra
        // extension lines across a large arc do not start at the cross.
        internal static bool Cross(double[][] lines,Point center,double tolerance){
            if(lines==null || !Point.Finite(tolerance) || tolerance<=0)return false;
            var rays=new List<Point>();
            bool At(Point p)=>Math.Abs(p.X)<tolerance && Math.Abs(p.Y)<tolerance;
            foreach(var l in lines){
                if(l==null || l.Length!=10 || !l.All(Point.Finite))return false;
                var a=new Point(l[4]*1000,l[5]*1000)-center;
                var b=new Point(l[7]*1000,l[8]*1000)-center;
                if(!At(a) && !At(b))continue;
                var d=At(a)?b:a;
                var length=Math.Sqrt(d.Dot(d));
                if(length<=tolerance || !Point.Finite(length) || Math.Abs(l[6]-l[9])*1000>=tolerance)return false;
                rays.Add(d*(1/length));
            }
            if(rays.Count!=4)return false;
            var u=rays[0];var v=new Point(-u.Y,u.X);
            return new[]{u,u*(-1),v,v*(-1)}.All(dir=>rays.Count(r=>(r-dir).Dot(r-dir)<1e-12)==1);
        }
    }
}
