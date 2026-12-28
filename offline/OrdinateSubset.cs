using System;
using System.Collections.Generic;

namespace SWOffline.Layout {
    // Sorted ordinate values in metres, including the datum at index zero.
    internal static class OrdinateSubset {
        const double Tol=1e-8;
        static bool Near(double a,double b)=>Math.Abs(a-b)<Tol;
        static bool Valid(double[] values){
            if(values==null || values.Length==0 || !Near(values[0],0))return false;
            for(int i=1;i<values.Length;i++){
                double value=values[i];
                if(!Point.Finite(value) || value<=0 || Near(value,0) ||
                    value<=values[i-1] || Near(value,values[i-1]))return false;
            }
            return true;
        }

        // null requires review. Only a unique subset may be extended.
        internal static int[] Missing(double[] expected,double[] current){
            if(!Valid(expected) || !Valid(current) || current.Length>expected.Length ||
                !Near(expected[0],current[0]))return null;
            var missing=new List<int>(expected.Length-current.Length);
            int next=0;
            foreach(double value in current){
                while(next<expected.Length && expected[next]<value && !Near(expected[next],value))
                    missing.Add(next++);
                if(next==expected.Length || !Near(expected[next],value))return null;
                // A previous match is still a candidate when tolerance bands overlap.
                if((next>0 && Near(expected[next-1],value)) ||
                    (next+1<expected.Length && Near(expected[next+1],value)))return null;
                next++;
            }
            while(next<expected.Length)missing.Add(next++);
            return missing.ToArray();
        }
    }
}
