// Exercise the controller's actual close sequence with fake CAD objects and
// windows. Only the synthetic fixture directory is touched.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        readonly Dictionary<string,string> facts=new Dictionary<string,string>();
        readonly Session app=new Session();
        static string scenario;
        static bool warning;
        class Session {
            internal List<IModelDoc2> open=new List<IModelDoc2>();
            internal List<string> closed=new List<string>();
            internal int GetProcessID()=>scenario=="pid"?2:1;
            internal string RevisionNumber()=>"29.5.1";
            internal IModelDoc2 IActiveDoc2=>scenario=="inactive"?open.Last():open.FirstOrDefault();
            internal int GetDocumentCount()=>open.Count;
            internal object[] GetDocuments()=>open.ToArray();
            internal void CloseDoc(string title){
                closed.Add(title);
                if(scenario=="refused")return;
                open.RemoveAt(0);
                if(scenario=="late-edit")open.Last().Dirty=true;
                if(scenario=="late-popup")scenario="popup";
                if(scenario=="late-hash")File.AppendAllText(open.Last().PathName,"change");
            }
        }
        static class CadSession {
            internal static object ReadCommandInfo(Session app,string name)=>scenario=="busy"?0:1;
        }
        static string LayeredHash(string path)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
        static bool EnumWindows(Func<IntPtr,IntPtr,bool> visit,IntPtr state)=>visit(1,state) &&
            (!warning || visit(2,state)) && visit(3,state) && (scenario=="no-thumb" || visit(5,state)) && visit(6,state) &&
            (scenario!="popup" || visit(4,state));
        static bool IsWindowVisible(IntPtr h)=>true;
        static bool IsWindowEnabled(IntPtr h)=>h==1?!warning:
            warning && (h==3 || h==5 || h==6)?scenario=="enabled" && h==5:h!=5 || scenario!="disabled-helper";
        static int GetWindowThreadProcessId(IntPtr h,out int owner){owner=1;return 1;}
        static int GetClassName(IntPtr h,StringBuilder b,int capacity)=>b.Append(h==1?"Afx:Frame":h==3?"swBalloonTip":
            h==5?"swThumbnailWnd":h==6?(scenario=="lookalike"?"Internet Explorer_Hidden2":"Internet Explorer_Hidden"):"#32770").Length;
        static bool Bm02IssuePrompt(IntPtr h,Func<string,bool> known)=>scenario!="other" &&
            known("PDF 导出未通过（错误 1，警告 0）。本次未交付，请检查导出设置。");

        public static void FailedSaveCases(Action<bool,string> assert){
            warning=true;
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽外轨道选择失败。")=="outer-select" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽圆心角选择的轨道或切点不符。")=="angle-picks" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽圆心角创建返回错误。")=="angle-api","arc slot outer rail and angle diagnostic codes");
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽重建后主视图没有圆心标记。")=="center-empty","center-empty");
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽重建后主视图仅有其他位置的标记。")=="center-other","center-other");
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽轨道标记仅匹配视图局部坐标。")=="center-local","center-local");
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽轨道标记位置与图纸圆心不符。")=="center-offset","center-offset");
            assert(ArcSlotIssueTrial.Reason("S25 圆弧槽轨道圆心标记创建失败。")=="center-create" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽分布半径重建后未能确认实际引用、数值和显示。")=="radius-rebuild" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽槽宽无法创建原生尺寸。")=="width-create" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽圆心角排版后关联丢失。")=="angle-layout" &&
                ArcSlotIssueTrial.Reason("S25 圆弧槽轨道圆心标记创建失败。extra")=="unclassified" &&
                ArcSlotIssueTrial.Reason("other")==null,"arc-slot diagnostic codes exclude arbitrary text");
            foreach(var test in new[]{"clean","no-thumb","enabled","popup","lookalike"}){
                scenario=test;
                assert(CompoundWindows(1,1,2,true)==(test=="clean" || test=="no-thumb") &&
                    !CompoundWindows(1,1,0,true),"arc-slot rejection windows "+test);
            }
            foreach(bool seeded in new[]{false,true})
            foreach(var test in new[]{"clean","sheet","sheet-wrong","sheet-multiple","popup","enabled","disabled-helper","lookalike","other","pid","busy","inactive","wrong-path","dirty","changed","extra",
                "file","empty","reference","refused","late-edit","late-popup","late-hash","missing-issue","ambiguous",
                "other-code","work-hash","other-object","wrong-fixture","dirty-work","edit-during-check"}){
                scenario=test;
                warning=true;
                var trial=new DrawingTrial();
                var root=Directory.CreateTempSubdirectory();
                try{
                    var id=Guid.NewGuid().ToString("N");
                    var folder=root.CreateSubdirectory(Path.Combine("fixtures",id)).FullName;
                    IModelDoc2 Add(string name){
                        var path=Path.Combine(folder,name);
                        File.WriteAllText(path,name);
                        var doc=new IModelDoc2{PathName=path};
                        if(name.EndsWith(".SLDDRW") && test.StartsWith("sheet")){
                            doc=new IDrawingDoc{PathName=path,Count=test=="sheet-multiple"?2:1,
                                DisplayTitle=Path.GetFileNameWithoutExtension(path)+" - Sheet-"+(test=="sheet-wrong"?"2":"1")};
                        }
                        trial.app.open.Add(doc);
                        return doc;
                    }
                    var work=Add("SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW");
                    var drawing=seeded?Add("demo.SLDDRW"):null;
                    var part=Add("demo.SLDPRT");
                    var paths=trial.app.open.Select(d=>d.PathName).ToArray();
                    var f=trial.facts;
                    f["fixtureId"]=id;
                    f["bm02Retained"]="unconfirmed-save";
                    f["bm02SaveIssue"]="PDF-export/1/0";
                    f["bm02SavePrompt"]=f["bm02WorkReferences"]="verified";
                    f["bm02Bound"]="tap-compound-2";
                    f["bm02Formats"]="default";
                    f["partHash"]=LayeredHash(part.PathName);
                    if(seeded)f["bm02InputSha256"]=LayeredHash(drawing.PathName);
                    if(test=="missing-issue")f.Remove("bm02SaveIssue");
                    if(test=="ambiguous")f["bm02SaveIssue"]="ambiguous";
                    if(test=="other-code")f["bm02SaveIssue"]="PDF-export/2/0";
                    if(test=="wrong-fixture")f["fixtureId"]=Guid.NewGuid().ToString("N");
                    if(test=="dirty-work")work.Dirty=true;
                    if(test=="other-object")trial.app.open[0]=new IModelDoc2{PathName=work.PathName};
                    if(test=="changed")File.AppendAllText((drawing??part).PathName,"changed");
                    if(test=="dirty")part.Dirty=true;
                    if(test=="empty")File.WriteAllText(work.PathName,"");
                    if(test=="wrong-path")part.PathName+=".other";
                    if(test=="extra")trial.app.open.Add(new IModelDoc2());
                    if(test=="file")Directory.CreateDirectory(Path.Combine(folder,"demo-复核"));
                    trial.CloseFailedCompound(1,1,2,(caption,h)=>warning=false,root.FullName,folder,
                        work.PathName,work,drawing,part,()=>{
                            if(test=="edit-during-check")part.Dirty=true;
                            if(test=="work-hash")File.AppendAllText(work.PathName,"change");
                            return test!="reference";
                        });
                    bool clean=test=="clean" || test=="sheet";
                    int count=clean?paths.Length:test.StartsWith("late-") || test=="refused"?1:0;
                    assert(trial.app.closed.SequenceEqual(paths.Take(count).Select(path=>test=="sheet" && path.EndsWith(".SLDDRW")?
                        Path.GetFileNameWithoutExtension(path)+" - Sheet-1":Path.GetFileName(path))) &&
                        paths.All(File.Exists) && !f.ContainsKey("bm02CleanupError") &&
                        f.ContainsKey("bm02Retained")!=clean && f.ContainsKey("bm02FailureClosed")==clean &&
                        (clean?trial.app.open.Count==0 && f["bm02FailureWorkSha256"]==LayeredHash(work.PathName):true) &&
                        (warning==new[]{"other","popup","enabled","lookalike","missing-issue","ambiguous","other-code"}.Contains(test)),"compound failed save "+seeded+"/"+test);
                }finally{root.Delete(true);}
            }
        }
    }
}
