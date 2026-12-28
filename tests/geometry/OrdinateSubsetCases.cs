using System;
using System.Linq;
using SWOffline.Layout;

internal static class OrdinateSubsetCases {
    internal static void Run(Action<bool,string> assert){
        const double t=1e-8;
        var all=new[]{0d,.006,.020,.0325,.048,.075,.107,.130,.135,.150};
        var zero=new[]{0d};
        void Check(double[] expected,double[] current,params int[] missing){
            var before=expected.ToArray();
            var existing=current.ToArray();
            var result=OrdinateSubset.Missing(expected,current);
            assert(result!=null && result.SequenceEqual(missing),"missing indices retain datum offset");
            assert(expected.SequenceEqual(before) && current.SequenceEqual(existing),"preserve input order");
        }
        void Reject(double[] expected,double[] current,string name){
            assert(OrdinateSubset.Missing(expected,current)==null,name);
        }

        Check(zero,zero);
        Check(all,all);
        Check(all,zero,1,2,3,4,5,6,7,8,9);
        Check(all,new[]{0d,.020,.0325,.107,.135},1,4,5,7,9);
        Check(all,new[]{0d,.006,.150},2,3,4,5,6,7,8);
        Check(all,new[]{0d,.006-.9*t,.048+.9*t,.150-.5*t},2,3,5,6,7,8);
        Check(all,new[]{-.5*t,.006,.020,.0325,.048,.075,.107,.130,.135,.150});
        Check(new[]{0d,t},zero,1);
        Check(new[]{0d,t},new[]{0d,t});
        // Use powers of two times t so subtraction at the boundary is exact.
        Check(new[]{0d,2*t},new[]{0d,1.01*t});
        Reject(new[]{0d,2*t},new[]{0d,t},"exact tolerance is not a match");
        Reject(new[]{0d,t},new[]{0d,2*t},"exact tolerance in the other direction");
        Reject(all,new[]{t},"datum at tolerance");
        Reject(all,new[]{-t},"negative datum at tolerance");
        Reject(new[]{-.9*t,t},new[]{.9*t},"shifted datum cannot map to first positive ordinate");
        Reject(all,new[]{0d,.005},"foreign value before first ordinate");
        Reject(all,new[]{0d,.020,.047},"foreign value between ordinates");
        Reject(all,new[]{0d,.151},"foreign value beyond last ordinate");
        Reject(zero,new[]{0d,.010},"too many existing ordinates");
        Reject(new[]{0d,2*t,3.5*t},new[]{0d,2.75*t},"two possible expected indices");
        Reject(new[]{0d,2*t,3.5*t},new[]{0d,2*t,2.75*t},"ambiguous with previous match");
        Reject(new[]{0d,3*t,8*t},new[]{0d,2.25*t,3.75*t},"two ordinates claim one index");
        foreach(var invalid in new double[][]{
            null,Array.Empty<double>(),new[]{.006},new[]{0d,0d},new[]{0d,-.006},
            new[]{0d,.006,.006},new[]{0d,.006,.006+.5*t},new[]{0d,.020,.006},
            new[]{0d,.5*t},new[]{double.NaN},new[]{double.PositiveInfinity},
            new[]{0d,double.NaN},new[]{0d,double.PositiveInfinity},new[]{0d,double.NegativeInfinity}
        }){
            Reject(invalid,zero,"invalid expected set even when only datum exists");
            Reject(all,invalid,"invalid existing set");
        }
    }
}
