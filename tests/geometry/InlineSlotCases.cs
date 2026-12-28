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
            var single=new WindowContour(first);
            var moves=single.WidthOffsets(new[]{single},1,-41,55,.75);
            assert(moves.Length==10 && moves[0]==(vertical?55:-41) &&
                moves[5]==(vertical?-41:55),"only change side after original rail exhausted");
            var mixed=new[]{single,new WindowContour(Slot(!vertical,0,50))};
            assert(moves.SequenceEqual(single.WidthOffsets(mixed,1,-41,55,.75)),"mixed with unique direction");
            Point At(double offset)=>vertical?new Point(100,100+offset):new Point(100+offset,100);
            var obstacle=new Footprint(At(vertical?66:-52),32,32,0);
            bool Fits(SlotSpace space,double d)=>space.Fits(
                new[]{new Footprint(At(d),12,3,vertical?0:Math.PI/2)},
                new[]{Footprint.Segment(At(0),At(d))});
            var oneSide=new SlotSpace(210,210,.75,null,new[]{obstacle});
            assert(moves.First(d=>Fits(oneSide,d))==moves[5],"neighbor forces opposite side");
            var blocked=new SlotSpace(210,210,.75,null,new[]{obstacle,
                new Footprint(At(vertical?-52:66),32,32,0)});
            assert(!moves.Any(d=>Fits(blocked,d)),"both rails occupied");
            var forbidden=At(vertical?25:-20);
            var zones=new SheetZones(210,210,5,new[]{new ReservedArea{
                name="fixed",x=forbidden.X-2,y=forbidden.Y-2,width=4,height=4}});
            var framed=new SlotSpace(210,210,.75,zones,Array.Empty<Footprint>());
            assert(moves.First(d=>Fits(framed,d))==moves[5],"witness through protected area");
            var neighbor=new SlotSpace(210,210,.75,null,new[]{new Footprint(forbidden,4,4,0)});
            assert(!Fits(neighbor,moves[0]),"witness through neighbor");
            assert(!Fits(new SlotSpace(420,297,.75,zones,Array.Empty<Footprint>()),moves[5]),"wrong sheet");
            assert(!Fits(framed,115),"outside frame");
            assert(!framed.Fits(new[]{obstacle},Array.Empty<Footprint>()),"missing width lines");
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
            assert(parallel.All(c=>c.WidthOffsets(parallel,1,-41,55,.75).Length==5 && c.WidthOffsets(parallel,1,-41,55,.75).First()==(vertical?55:-41)),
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
