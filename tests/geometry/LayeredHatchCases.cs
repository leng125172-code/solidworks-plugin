using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;
using Face=SWOffline.Layout.LayeredHatchCheck.Face;

internal static class LayeredHatchCases {
    // Independent reference: ordered vertices of the STEP common with each
    // vertical cutting plane after removeSplitter, in the local t,Z frame.
    static Face Material(double area,params double[] xy){
        var points=Enumerable.Range(0,xy.Length/2).Select(i=>new Point(xy[2*i],xy[2*i+1])).ToArray();
        return new Face(area,new[]{points});
    }

    internal static void Run(Action<bool,string> assert,LayeredPlate baseline){
        var cuts=LayeredSections.Read(baseline);
        LayeredSections At(double x)=>cuts.Single(c=>Math.Abs(c.Start.X-x)<1e-6);
        var x25=At(25);var x75=At(75);var x125=At(125);var angled=At(132.735026919);
        var last=Material(240,160,16,145,16,145,0,160,0);
        var a=new[]{
            Material(1117.049582772,14,16,0,16,0,0,55,0,55,6,65,6,65,0,85,0,85,16,
                65,16,65,11,55,11,55,16,26,16,30.618802154,8,9.381197846,8),
            Material(320,135,16,115,16,115,0,135,0),last};
        var b=new[]{
            Material(651.049582772,14,16,0,16,0,0,49,0,49,16,26,16,30.618802154,8,9.381197846,8),
            Material(1283.170962314,94.226497308,16,71,16,71,0,160,0,160,16,145,16,145,10,
                135,10,135,16,105.773502692,16,105.773502692,9,94.226497308,9)};
        var c=new[]{
            Material(747.049582772,14,16,0,16,0,0,56,0,56,12,52,12,52,16,
                26,16,30.618802154,8,9.381197846,8),
            Material(1070,135,16,68,16,68,12,64,12,64,0,95,0,95,5,105,5,105,0,135,0),last};
        var d=new[]{
            Material(2732.5154599,16.165807537,16,0,16,0,0,184.752086141,0,184.752086141,16,
                120.470053838,16,120.470053838,9,110.470053838,9,110.470053838,16,
                30.022213998,16,35.355547331,8,10.832474204,8)};
        void Accept(LayeredSections cut,Face[] faces){
            LayeredHatchCheck.Check(cut,16,faces);
            // Simulate different face order, loop start, winding and split edges.
            var alternate=faces.Reverse().Select(f=>{
                var v=f.Loops[0];
                var loop=v.Skip(1).Reverse().Concat(new[]{(v[0]+v[1])*.5,v[0]}).ToArray();
                return new Face(f.Area,new[]{loop});
            }).ToArray();
            LayeredHatchCheck.Check(cut,16,alternate);
            assert(faces.Length==cut.Faces,"native section loops and reverse traversal");
        }
        Accept(x25,a);Accept(x75,b);Accept(x125,c);Accept(angled,d);

        void Reject(string reason,LayeredSections cut,Face[] faces,double thickness=16){
            try{LayeredHatchCheck.Check(cut,thickness,faces);}
            catch(InvalidDataException e){
                assert(e.Message.StartsWith("G65 ",StringComparison.Ordinal),reason);return;
            }
            assert(false,"accepted incorrect hatch "+reason);
        }
        Reject("missing face",x25,a.Take(2).ToArray());
        Reject("duplicate face",x25,new[]{a[0],last,last});
        Reject("wrong section",x25,c);
        Reject("incorrect thickness",x75,b,17);
        Reject("missing contours",angled,new[]{new Face(d[0].Area,null)});
        Reject("nonfinite area",angled,new[]{new Face(double.NaN,d[0].Loops)});
        Reject("exchanged areas",x25,new[]{a[0],new Face(240,a[1].Loops),new Face(320,last.Loops)});
        Reject("translated island",x25,new[]{a[0],Material(320,134,16,114,16,114,0,134,0),last});
        Reject("outside plate",x25,new[]{a[0],a[1],Material(240,161,16,146,16,146,0,161,0)});
        Reject("bow tie",x25,new[]{a[0],Material(320,135,16,115,0,115,16,135,0),last});
        Reject("folded edge",x25,new[]{a[0],Material(320,135,16,120,16,125,16,115,16,115,0,135,0),last});
        Reject("repeated closure",x25,new[]{a[0],Material(320,135,16,115,16,115,0,135,0,135,16),last});
        var outer=Material(336,136,16,115,16,115,0,136,0);
        var hole=Material(16,116,4,120,4,120,8,116,8);
        Reject("same net area with spurious hole",x25,new[]{a[0],new Face(320,new[]{outer.Loops[0],hole.Loops[0]}),last});
        Face Shift(Face original,int from,int to,double dx,double dz){
            var loop=original.Loops[0].Select((p,i)=>i>=from && i<=to?p+new Point(dx,dz):p).ToArray();
            return new Face(original.Area,new[]{loop});
        }
        // Keep every individual face area and count unchanged.
        Reject("off-centre dovetail floor",x75,new[]{Shift(b[0],6,7,.5,0),b[1]});
        Reject("displaced oblique pocket",angled,new[]{Shift(d[0],5,8,-2,0)});
        Reject("shifted web",x25,new[]{Shift(Shift(a[0],4,5,0,1),10,11,0,1),a[1],last});
        Reject("wrong shoulder, same area",x125,new[]{Material(747.049582772,14,16,0,16,0,0,
            56,0,56,14,48,14,48,16,26,16,30.618802154,8,9.381197846,8),c[1],last});
    }
}
