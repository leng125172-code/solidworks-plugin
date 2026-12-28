using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Edge=SWOffline.Layout.WindowContour.Edge;

internal static class InlineSlotCases {
    // End centres at 0 and span along the local axis.
    static Edge[] Slot(bool vertical,double along,double across,double radius=3,double span=16){
        Point P(double u,double v)=>vertical?new Point(across+v,along+u):new Point(along+u,across+v);
        return new Edge[]{
            new(P(0,-radius),P(span,-radius)),
            new(P(span,-radius),P(span,radius),P(span,0),Math.PI,P(span+radius,0)),
            new(P(span,radius),P(0,radius)),
            new(P(0,radius),P(0,-radius),P(0,0),Math.PI,P(-radius,0))};
    }

    internal static void Run(Action<bool,string> assert){
        void Separate(params Edge[][] cuts){
            // Interleave adjacent cuts and rotate the enumeration so the first edge
            // may refer to either rail or either semicircle of any cut.
            int n=cuts.Length;
            var all=Enumerable.Range(0,4).SelectMany(i=>cuts.Select(c=>c[i])).ToArray();
            for(int shift=0;shift<all.Length;shift++){
                var input=all.Skip(shift).Concat(all.Take(shift)).ToArray();
                var loops=WindowContour.Split(input);
                assert(loops.Length==n && loops.SelectMany(g=>g).OrderBy(i=>i).SequenceEqual(Enumerable.Range(0,input.Length)),
                       "all slot references consumed exactly once");
                foreach(var ids in loops){
                    int source=(ids[0]+shift)%n;
                    assert(ids.Length==4 && ids.All(i=>(i+shift)%n==source) &&
                           ids.Count(i=>input[i].Sweep==0)==2,"two rails and both ends from same slot");
                }
            }
        }
        void Reject(Edge[] a,Edge[] b){
            try{WindowContour.Split(a.Concat(b).ToArray());}
            catch(InvalidDataException){assert(true,"touching cuts rejected");return;}
            assert(false,"touching or intersecting cuts accepted");
        }
        foreach(bool vertical in new[]{false,true}){
            var first=Slot(vertical,0,0);
            Separate(first,Slot(vertical,27,0));
            foreach(double scale in new[]{.5,1,2,3}){
                foreach(int count in new[]{2,4,5,7}){
                    var row=Enumerable.Range(0,count).Select(i=>new WindowContour(Slot(vertical,27*i,0))).ToArray();
                    var reverse=row.Reverse().ToArray();
                    for(int i=0;i<count;i++){
                        var offsets=row[i].WidthOffsets(row,scale,-41,55,.75);
                        assert(offsets.SequenceEqual(row[i].WidthOffsets(reverse,scale,-41,55,.75)),"order independent rails");
                        if(i==0)assert(offsets.Length==5 && offsets.All(x=>x<=-41),"left or bottom outward");
                        else if(i==count-1)assert(offsets.Length==5 && offsets.All(x=>x>=55),"right or top outward");
                        else if(scale<3)assert(offsets.Length==0,"narrow gap must stop middle width");
                        else assert(offsets.SequenceEqual(new[]{-40.5,40.5}),"middle candidates in tip clearances");
                    }
                }
            }
            var parallel=new[]{new WindowContour(first),new WindowContour(Slot(vertical,0,20))};
            assert(parallel.All(c=>c.WidthOffsets(parallel,1,-41,55,.75).First()==(vertical?55:-41)),
                   "ordinary parallel layout unchanged");
            Separate(first,Slot(vertical,27,0,4,19));
            foreach(int count in new[]{4,5,7}){
                Separate(Enumerable.Range(0,count).Select(i=>Slot(vertical,0,12*i)).ToArray());
                Separate(Enumerable.Range(0,count).Select(i=>Slot(vertical,27*i,0)).ToArray());
            }
            foreach(double pitch in new[]{21,22})Reject(first,Slot(vertical,pitch,0));
            foreach(double pitch in new[]{5,6})Reject(first,Slot(vertical,2,pitch));
            Reject(first,Slot(!vertical,-8,8));
        }
        Separate(Slot(false,0,0),Slot(true,0,35),Slot(false,0,14),Slot(true,0,47));
    }
}
