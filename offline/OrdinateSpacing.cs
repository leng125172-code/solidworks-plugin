using System;

namespace SWOffline.Layout {
    // Input is in dimension order. Keep the datum fixed and minimise the sum
    // of squared displacements subject to spacing and the far sheet boundary.
    internal static class OrdinateSpacing {
        public static double[] Solve(double[] anchors,double pitch,double limit,bool reversed=false){
            if(anchors==null || anchors.Length==0 || !Point.Finite(pitch) || pitch<=0 ||
               !Point.Finite(limit) || Array.Exists(anchors,a=>!Point.Finite(a)))
                throw new ArgumentException("Invalid ordinate geometry");
            if(reversed){
                var result=Solve(Array.ConvertAll(anchors,x=>-x),pitch,-limit);
                return result==null?null:Array.ConvertAll(result,x=>-x);
            }
            int n=anchors.Length;
            double ceiling=limit-(n-1)*pitch;
            if(ceiling<anchors[0])return null;
            // Subtract the cumulative pitch to reduce to bounded isotonic regression.
            var means=new double[n];
            var counts=new int[n];
            int blocks=0;
            for(int i=1;i<n;i++){
                means[blocks]=anchors[i]-pitch*i;
                counts[blocks++]=1;
                while(blocks>1 && means[blocks-2]>means[blocks-1]){
                    int b=--blocks;
                    int total=counts[b]+counts[b-1];
                    means[b-1]=(means[b]*counts[b]+means[b-1]*counts[b-1])/total;
                    counts[b-1]=total;
                }
            }
            var positions=new double[n];
            positions[0]=anchors[0];
            int k=1;
            for(int b=0;b<blocks;b++){
                double value=Math.Max(anchors[0],Math.Min(ceiling,means[b]));
                for(int j=0;j<counts[b];j++,k++)positions[k]=value+pitch*k;
            }
            return positions;
        }
    }
}
