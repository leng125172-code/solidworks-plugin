using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static int FinishMarkCount(string id)=>id=="innerround"?6:id=="outerround"?4:5;
        static string FinishTitle(string id)=>id=="innerround"?"内圆角":id=="outerround"?"外圆角":
            id=="angley" || id=="anglez"?"距离角度倒角":"双距离倒角";
        static bool FinishDatum(string id,string message){
            string detail=id=="eqbevel"?"Y 向 3，Z 向 3":id=="difbevel"?"Y 向 6，Z 向 3":
                id=="innerround"?"R5":id=="outerround"?"R6":
                id=="angley"?"Y 边起量 6，夹角 26.565051°":"Z 边起量 3，夹角 63.434949°";
            return message.Contains(FinishTitle(id)+"，"+detail+"，沿 X 全长，单位 mm。") &&
                message.Contains("版本 R3。确认基准和剖切方向。");
        }
        static IBody2 FinishStock(IModelDoc2 part)=>
            (IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
        static LayeredSheet FinishSheet(IModelDoc2 part,DrawingProfile profile){
            var p=EdgeFinishReader.Read(FinishStock(part));
            return AxialLayout.Choose(null,null,profile.widthMm,profile.heightMm,profile.Zones(),
                profile.autoScale,profile.scaleNumerator/profile.scaleDenominator,finish:p).Sheet;
        }
        // Existing drawing owns exactly one width across the top end rails.
        // Let the installed menu add the section, its dimensions and any missing views.
        static bool FinishEnds(IView main,IModelDoc2 part){
            var stock=FinishStock(part);
            var p=EdgeFinishReader.Read(stock);
            var rim=new LayeredRims(main,LayeredReader.Bounds(stock,-1),p.Height);
            IEdge End(double x)=>rim.Straight(new Edge(new Point(x,p.Inner?p.Shoulder:p.Run),new Point(x,p.Width)));
            return main.SelectEntity(End(0),false) && main.SelectEntity(End(p.Length),true);
        }
    }
}
