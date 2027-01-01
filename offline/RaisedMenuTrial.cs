using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static int RaisedMarkCount(string id)=>id=="raisedstep"?5:id=="raisedrib"?6:id=="raisedboss"?7:
            throw new InvalidDataException("raisedMarkCount");
        static string RaisedTitle(string id)=>id=="raisedstep"?"台阶":id=="raisedrib"?"加强筋":id=="raisedboss"?"圆柱凸台":
            throw new InvalidDataException("raisedTitle");
        static bool RaisedDatum(string id,string message){
            string detail=id=="raisedboss"?"直径 24，凸起高 12":id=="raisedstep"?"宽 20，凸起高 12":"宽 4，凸起高 14";
            return message.Contains(RaisedTitle(id)+"，基板 66 × 40 × 16 mm，"+detail+" mm。") &&
                message.Contains("设计版本 R3。确认左下为基准，正面凸起，X = 33 mm 横剖。复核后另存。");
        }
        static IBody2 RaisedStock(IModelDoc2 part)=>
            (IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
        static LayeredSheet RaisedSheet(IModelDoc2 part,DrawingProfile profile){
            var p=RaisedReader.Read(RaisedStock(part));
            if(p==null || p.Low)throw new InvalidDataException("raisedInputProfile");
            return AxialLayout.Choose(null,null,profile.widthMm,profile.heightMm,profile.Zones(),
                profile.autoScale,profile.scaleNumerator/profile.scaleDenominator,raised:p).Sheet;
        }
        // Preserve one existing 66 mm dimension across the lower land. The
        // installed command supplies the cross-section and all other dimensions.
        static bool RaisedEnds(IView main,IModelDoc2 part){
            var stock=RaisedStock(part);
            var p=RaisedReader.Read(stock);
            if(p==null || p.Low)return false;
            var rim=new LayeredRims(main,LayeredReader.Bounds(stock,-1),p.Thickness);
            IEdge End(double x)=>rim.Straight(new Edge(new Point(x,0),new Point(x,p.Boss?p.Width:p.Start)));
            return main.SelectEntity(End(0),false) && main.SelectEntity(End(p.Length),true);
        }
    }
}
