using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Allow only the known product warning (while dismissing it), the
        // original frame and the exact helper classes observed in this CAD
        // process. EnumWindows can see helpers absent from the UIA desktop.
        static bool CompoundWindows(int pid,IntPtr frame,IntPtr warning,bool disabledHelpers=false){
            bool foundFrame=false,foundWarning=warning==IntPtr.Zero;
            return EnumWindows((h,state)=>{
                if(!IsWindowVisible(h))return true;
                if(GetWindowThreadProcessId(h,out int owner)==0)return false;
                if(owner!=pid)return true;
                var name=new StringBuilder(128);
                if(GetClassName(h,name,name.Capacity)==0)return false;
                if(h==frame){
                    foundFrame=true;
                    return name.ToString().StartsWith("Afx:",StringComparison.Ordinal) &&
                        IsWindowEnabled(h)==(warning==IntPtr.Zero);
                }
                if(h==warning){
                    foundWarning=true;
                    return IsWindowEnabled(h);
                }
                string helper=name.ToString();
                return (helper=="swBalloonTip" || helper=="swThumbnailWnd" ||
                    helper=="Internet Explorer_Hidden") && IsWindowEnabled(h)==!(disabledHelpers && warning!=IntPtr.Zero);
            },IntPtr.Zero) && foundFrame && foundWarning;
        }

        // Only the installed compound fixture's confirmed PDF error can enter
        // this path. Preserve every file and leave the failed command failed.
        void CloseFailedCompound(int pid,IntPtr frame,IntPtr dialog,Action<string,IntPtr> click,
            string root,string folder,string workPath,IModelDoc2 work,IModelDoc2 drawing,IModelDoc2 part,Func<bool> sameWork){
            try{
                if(!facts.TryGetValue("bm02SaveIssue",out var issue) || !issue.StartsWith("PDF-export/",StringComparison.Ordinal) ||
                    facts["bm02Bound"]!="tap-compound-2" || facts["bm02WorkReferences"]!="verified" ||
                    facts["bm02SavePrompt"]!="verified" || facts["bm02Formats"]!="default" ||
                    !Bm02IssuePrompt(dialog,text=>SaveIssueTrial.Classify(text)==issue))return;
                // The same modal product warning as the G53 path disables
                // the known CAD helper windows until Return is pressed.
                facts["bm02Retained"]="unconfirmed-warning";
                if(!CompoundWindows(pid,frame,dialog,true))return;
                click("返回",dialog);
                bool Ready()=>CompoundWindows(pid,frame,IntPtr.Zero) && app.GetProcessID()==pid &&
                    app.RevisionNumber()=="29.5.1" && (int)CadSession.ReadCommandInfo(app,"CanConfigure")==1;
                facts["bm02Retained"]="unconfirmed-session";
                if(!Ready())return;

                facts["bm02Retained"]="unconfirmed-files";
                string id=facts["fixtureId"];
                var fixtures=Path.Combine(root,"fixtures");
                if(!Regex.IsMatch(id,@"\A[a-f0-9]{32}\z") || folder!=Path.Combine(fixtures,id) ||
                    Path.GetDirectoryName(workPath)!=folder ||
                    !Regex.IsMatch(Path.GetFileName(workPath),@"\ASWDraft-[a-f0-9]{32}\.SLDDRW\z"))return;
                bool seeded=drawing!=null;
                var docs=seeded?new[]{work,drawing,part}:new[]{work,part};
                var partPath=Path.Combine(folder,"demo.SLDPRT");
                var paths=seeded?new[]{workPath,Path.Combine(folder,"demo.SLDDRW"),partPath}:new[]{workPath,partPath};
                var locks=paths.Select(p=>Path.Combine(folder,"~$"+Path.GetFileName(p)));
                bool Files()=>new[]{root,fixtures,folder}.All(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0) &&
                    Directory.EnumerateFileSystemEntries(folder).All(p=>(paths.Contains(p) || locks.Contains(p)) &&
                        (File.GetAttributes(p)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0) &&
                    paths.All(p=>new FileInfo(p).Length>0);
                if(!Files())return;
                string digest=LayeredHash(workPath);
                var hashes=seeded?new[]{digest,facts["bm02InputSha256"],facts["partHash"]}:new[]{digest,facts["partHash"]};
                if(hashes.Distinct().Count()!=docs.Length)return;
                facts["bm02FailureWorkSha256"]=digest;

                // Recheck all remaining objects, not just the active one. A
                // partial close is never permission to close a different file.
                bool Owned(int i){
                    if(!Files() || !hashes.SequenceEqual(paths.Select(LayeredHash)) || !Ready() ||
                        app.GetDocumentCount()!=docs.Length-i)return false;
                    if(i==docs.Length)return app.IActiveDoc2==null;
                    var open=app.GetDocuments() as object[];
                    return open?.Length==docs.Length-i && ReferenceEquals(app.IActiveDoc2,docs[i]) &&
                        docs.Skip(i).Select((d,j)=>open.Count(o=>ReferenceEquals(o,d))==1 &&
                            d.GetPathName()==paths[i+j] && !d.GetSaveFlag()).All(valid=>valid);
                }
                facts["bm02Retained"]="unconfirmed-documents";
                if(!Owned(0))return;
                facts["bm02Retained"]="unconfirmed-work";
                if(!sameWork())return;
                for(int i=0;i<docs.Length;i++){
                    facts["bm02Retained"]="unconfirmed-close-"+i;
                    if(!Owned(i))return;
                    var title=docs[i].GetTitle();
                    var stem=Path.GetFileNameWithoutExtension(paths[i]);
                    bool named=title==Path.GetFileName(paths[i]) || title==stem;
                    // R163: both drawings reported "stem - current sheet".
                    // Compare the complete live title; never split a hyphenated
                    // name or infer ownership from a suffix or prefix.
                    if(!named && docs[i] is IDrawingDoc sheetDoc && sheetDoc.GetSheetCount()==1 &&
                        sheetDoc.GetCurrentSheet() is ISheet sheet){
                        var name=sheet.GetName();
                        named=!String.IsNullOrWhiteSpace(name) && title==stem+" - "+name;
                    }
                    if(!named ||
                        docs.Skip(i).Count(d=>String.Equals(d.GetTitle(),title,StringComparison.OrdinalIgnoreCase))!=1 ||
                        !CompoundWindows(pid,frame,IntPtr.Zero))return;
                    app.CloseDoc(title);
                }
                if(!Owned(docs.Length))return;
                facts["bm02FailureClosed"]=docs.Length.ToString();
                facts.Remove("bm02Retained");
            }catch(Exception ex){
                // No retry or fallback. Preserve the original menu failure in WaitDone.
                facts["bm02CleanupError"]=ex.GetType().Name;
            }
        }
    }
}
