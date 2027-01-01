using System;

namespace SWOffline.Layout {
    // IAnnotation.GetPosition does not cover center marks. Read the mark
    // coordinates in metres. Scan grouped sets too, so a coincident member
    // cannot be overlooked and replaced with another center mark.
    internal static class SlotCenterLocation {
        internal enum Match { Unreadable, Other, Single, Grouped }
        internal static Match Find(bool grouped,int count,Func<int,double[]> position,
                                   Point targetMm,double toleranceMm){
            if(count<0 || grouped && count==0 || position==null ||
                !Point.Finite(toleranceMm) || toleranceMm<=0)return Match.Unreadable;
            int n=Math.Max(1,count);
            for(int i=0;i<n;i++){
                var p=position(i);
                if(p==null || p.Length<3 || !Point.Finite(p[0]) || !Point.Finite(p[1]) || !Point.Finite(p[2]))
                    return Match.Unreadable;
                if(Math.Abs(p[0]*1000-targetMm.X)<toleranceMm && Math.Abs(p[1]*1000-targetMm.Y)<toleranceMm)
                    return grouped || n!=1?Match.Grouped:Match.Single;
            }
            return Match.Other;
        }
    }
}
