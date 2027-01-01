using System;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SWOffline.Profiles;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // R197: inspect only the two pinned files while the UI thread owns the dialog.
        // Defer all COM calls until Return has dismissed the recognized product prompt.
        bool ExistingBevelIssue(int pid,IntPtr frame,IntPtr dialog,string root,string folder,string source){
            var fixtures=Path.Combine(root,"fixtures");
            return facts.TryGetValue("entryPoint",out var entry) && entry=="SLDDRW" &&
                facts.TryGetValue("difbevelDatumPrompt",out var datum) && datum=="verified" &&
                facts.TryGetValue("difbevelRetained",out var guard) && guard=="unconfirmed-datum" &&
                facts.TryGetValue("difbevelGeometry",out var geo) && geo=="verified" &&
                !facts.ContainsKey("difbevelSavePrompt") &&
                facts.TryGetValue("fixtureId",out var key) && Regex.IsMatch(key,@"\A[a-f0-9]{32}\z") &&
                folder==Path.Combine(fixtures,key) &&
                !new[]{root,fixtures}.Any(dir=>(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) &&
                Bm02SourceOnly(folder,source,true) &&
                facts.TryGetValue("partHash",out var part) && LayeredHash(Path.Combine(folder,"demo.SLDPRT"))==part &&
                facts.TryGetValue("difbevelInputSha256",out var drawing) && LayeredHash(source)==drawing &&
                CompoundWindows(pid,frame,dialog,true) &&
                Bm02IssuePrompt(dialog,text=>SaveIssueTrial.Classify(text)=="generic-command-error");
        }

        bool FinishCutFailure(int pid,IntPtr frame,IntPtr dialog,string root,string folder,string source,
                              string id,out string detail){
            detail=null;
            var fixtures=Path.Combine(root,"fixtures");
            if(!facts.TryGetValue(id+"DatumPrompt",out var datum) || datum!="verified" ||
                !facts.TryGetValue(id+"Geometry",out var geo) || geo!="verified" ||
                facts.ContainsKey(id+"SavePrompt") || !facts.TryGetValue("fixtureId",out var key) ||
                !Regex.IsMatch(key,@"\A[a-f0-9]{32}\z") || folder!=Path.Combine(fixtures,key) ||
                new[]{root,fixtures}.Any(dir=>(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) ||
                !Bm02SourceOnly(folder,source,false) || !facts.TryGetValue("partHash",out var hash) ||
                LayeredHash(source)!=hash || !CompoundWindows(pid,frame,dialog,true))return false;
            string measured=null;
            const string num=@"(-?[0-9]{1,4}\.[0-9]{4}|\?)";
            const string pair=num+","+num;
            const string reason=@"\AJ14 (?:无法唯一读取母视图的剖切线|剖切线偏离孔轴或含无效线段|剖切线未跨越板件)。\r?\n";
            const string pattern=reason+"纸面 mm，X = "+num+"，须覆盖 "+num+" 至 "+num+@"。\r?\n首末段端点 "+
                pair+" / "+pair+" / "+pair+" / "+pair+@"。数据长度 ([0-9]{1,5})。\z";
            if(!Bm02IssuePrompt(dialog,text=>{
                if(id=="raisedboss" && facts.TryGetValue("raisedbossDesign",out var kind) && kind=="BOSS" &&
                   facts.TryGetValue("raisedbossRetained",out var state) && state=="unconfirmed-datum"){
                    var width=Regex.Match(text,@"\AJ15 剖面视图 A-A 尺寸 (40|16|12) 的类型、数值或引用不符。\z");
                    if(width.Success){measured="J15/"+width.Groups[1].Value;return true;}
                }
                if(id=="eqbevel"){
                    var reference=Regex.Match(text,@"\AJ61 修边尺寸的方向或引用不符。方向 ([YZ])，类型 ([0-9]{1,3})，引用 ([0-9]{1,2})，顶点 ([0-9]{1,2})。\z");
                    if(reference.Success){
                        measured="J61/"+string.Join("/",reference.Groups.Cast<Group>().Skip(1).Select(g=>g.Value));
                        return true;
                    }
                    if(text=="J61 无法确认倒角投影的箭头方向。"){measured="J61/axis";return true;}
                    if(text=="J61 无法创建剖面修边尺寸。"){measured="J61/create";return true;}
                }
                var match=Regex.Match(text,pattern);
                if(!match.Success)return false;
                measured=string.Join("/",match.Groups.Cast<Group>().Skip(1).Select(g=>g.Value));
                return true;
            }))return false;
            detail=measured;
            return detail!=null;
        }
        static int FinishMarkCount(string id)=>RaisedSite(id)?RaisedMarkCount(id):id=="innerround"?6:id=="outerround"?4:5;
        static string FinishTitle(string id)=>RaisedSite(id)?RaisedTitle(id):id=="innerround"?"内圆角":id=="outerround"?"外圆角":
            id=="angley" || id=="anglez"?"距离角度倒角":"双距离倒角";
        static bool RaisedSite(string id)=>RaisedMode("eng"+id+"part");
        static bool FinishDatum(string id,string message){
            if(RaisedSite(id))return RaisedDatum(id,message);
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
