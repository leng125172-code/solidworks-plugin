using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        bool ArcSlotIssue(int pid,IntPtr frame,IntPtr warning,string root,string folder,string source){
            const string message="G53 槽端圆弧不连续、方向不一致或存在重复。";
            var fixtures=Path.Combine(root,"fixtures");
            return facts.TryGetValue("fixtureId",out var id) &&
                System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-f0-9]{32}\z") &&
                folder==Path.Combine(fixtures,id) &&
                new[]{root,fixtures}.All(dir=>(File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0) &&
                Bm02SourceOnly(folder,source,false) && facts.TryGetValue("partHash",out var digest) &&
                LayeredHash(source)==digest && CompoundWindows(pid,frame,warning,true) &&
                Bm02IssuePrompt(warning,text=>text==message);
        }

        // Only after a confirmed rejection. Record numeric trim geometry on
        // temporary copies of the synthetic solid. Never alter the result.
        void TraceArcSlotTrim(IModelDoc2 part){
            try{
                var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false)).Single();
                var lo=LayeredReader.Bounds(body,-1);var hi=LayeredReader.Bounds(body,1);
                var modeler=(IModeler)app.GetModeler();
                var stock=modeler.CreateBodyFromBox3(new[]{(lo[0]+hi[0])/2,(lo[1]+hi[1])/2,lo[2],
                    0d,0d,1d,hi[0]-lo[0],hi[1]-lo[1],hi[2]-lo[2]});
                var tool=body.Copy() as IBody2;
                if(stock==null || tool==null || ReferenceEquals(tool,body) || !stock.IsTemporaryBody() ||
                    !tool.IsTemporaryBody() || stock.Check2()!=0 || tool.Check2()!=0)return;
                int error=0;
                var result=stock.Operations2((int)swBodyOperationType_e.SWBODYCUT,tool,out error) as object[];
                if(error!=0 || result==null || result.Length!=1 || !(result[0] is IBody2 cut) || !cut.IsTemporaryBody())return;
                int index=0;
                foreach(IEdge edge in (object[])cut.GetEdges()){
                    var curve=(ICurve)edge.GetCurve();
                    if(!curve.IsCircle())continue;
                    var p=edge.GetCurveParams3();
                    var a=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                    var b=(double[])((IVertex)edge.GetEndVertex()).GetPoint();
                    var c=(double[])curve.CircleParams;
                    double u=(p.UMinValue+p.UMaxValue)/2;
                    var m=(double[])curve.Evaluate2(u,0);
                    var bounded=(double[])edge.Evaluate2(u,0);
                    var closest=(double[])edge.GetClosestPointOn(bounded[0],bounded[1],bounded[2]);
                    var data=a.Take(3).Concat(b.Take(3)).Concat(c.Take(7)).Concat(m.Take(3))
                        .Concat(bounded.Take(3)).Concat(closest.Take(3)).Concat(new[]{p.UMinValue,p.UMaxValue});
                    facts["arcslotTrim"+index++]=String.Join(",",data.Select(n=>n.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                }
            }catch(Exception ex){facts["arcslotTraceError"]=ex.GetType().Name;}
        }
    }
}
