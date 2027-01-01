using System;
using System.IO;
using System.Linq;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        bool SlotDatumIssue(int pid,IntPtr frame,IntPtr warning,string root,string folder,string source,bool notch){
            string message=notch?"S01 槽壁、开口方向或余厚不明确，请核对剖面。":
                "G53 槽端圆弧不连续、方向不一致或存在重复。";
            if(notch && (!facts.TryGetValue("notchGeometry",out var geometry) || geometry!="verified" ||
                facts.ContainsKey("notchDatumPrompt") || facts.ContainsKey("notchSavePrompt")))return false;
            var fixtures=Path.Combine(root,"fixtures");
            return facts.TryGetValue("fixtureId",out var id) &&
                System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-f0-9]{32}\z") &&
                folder==Path.Combine(fixtures,id) &&
                new[]{root,fixtures}.All(dir=>(File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0) &&
                Bm02SourceOnly(folder,source,false) && facts.TryGetValue("partHash",out var digest) &&
                LayeredHash(source)==digest && CompoundWindows(pid,frame,warning,true) &&
                Bm02IssuePrompt(warning,text=>text==message);
        }
    }
}
