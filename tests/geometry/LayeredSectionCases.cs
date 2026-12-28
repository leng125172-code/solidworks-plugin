using System;
using System.Globalization;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class LayeredSectionCases {
    static readonly double[][] rows=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"slot-sections.csv"))
        .Skip(1).Select(r=>r.Split(',').Select(v=>double.Parse(v,CultureInfo.InvariantCulture)).ToArray()).ToArray();
    internal static void Check(LayeredPlate plate,Action<bool,string> assert){
        var cuts=LayeredSections.Read(plate);
        assert(rows.Length==4 && cuts.Length==4,"four different planes, B06 and B09 share one");
        bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
        LayeredSections Match(int index,int[] sites,int[] targets){
            var row=rows[index];
            var cut=cuts.Single(c=>Near(c.Start.X,row[0]) && Near(c.Start.Y,row[1]) &&
                Near(c.End.X,row[2]) && Near(c.End.Y,row[3]));
            assert(Near(row[4],cut.Area),"STEP material area at "+row[0]+" actual "+cut.Area);
            assert(row[5]==cut.Faces,"STEP connected face count");
            assert(cut.Sites.Select(i=>i+1).SequenceEqual(sites),"crossings at "+row[0]+" actual "+string.Join(",",cut.Sites));
            assert(cut.Targets.Select(i=>i+1).SequenceEqual(targets),"correct section assignments");
            return cut;
        }
        var x25=Match(0,new[]{10,7,4,1},new[]{7});
        var x75=Match(1,new[]{10,8,5,2},new[]{2});
        var x125=Match(2,new[]{10,9,6,3},new[]{6,9});
        var inclined=Match(3,new[]{10,5},new[]{5});
        double Width(LayeredSections s,int id){
            var band=s.Voids.Single(b=>b.Site==id-1);
            return band.Right-band.Left;
        }
        assert(Near(Width(x25,4),30),"B04 longitudinal circular ends");
        assert(Near(Width(x75,5),20/Math.Sqrt(3)) && Near(Width(inclined,5),10),"oblique and normal intercepts");
        assert(Near(Width(x125,3),10),"B03 full opening");
        var pair=x25.Voids.Where(b=>b.Site==6).OrderBy(b=>b.Low).ToArray();
        assert(pair.Length==2 && Near(pair[1].Low-pair[0].High,5),"opposed pockets leave actual web");
        var step=x125.Voids.Where(b=>b.Site==8).OrderBy(b=>b.Low).ToArray();
        assert(step.Length==2 && Near(step[1].Low,12) && Near(step[0].High,12),"stepped passage has no web");
    }
}
