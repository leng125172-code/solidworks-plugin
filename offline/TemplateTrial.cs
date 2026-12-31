using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SWOffline.Profiles;
using Environment=System.Environment;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void TemplateTrial(IModelDoc2 part,string folder,Action<string> run,Action<string> click,
                           Action wait,Action original,Action post){
            const string title="安装板助手 · 出图、补标与另存";
            var pid=app.GetProcessID();
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SWPlateAssistant","profiles.json");
            var seed=Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432"),"SWPlateAssistant","templates.json");
            Check(product!=null && !File.Exists(path) && !File.Exists(path+".bak") && !File.Exists(path+".lock"),
                  "cleanTemplateTrial");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            void Intact(){
                original();
                Check(app.GetDocumentCount()==1 && ReferenceEquals(part,app.IActiveDoc2) &&
                    !Directory.EnumerateFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).Any() &&
                    !Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any() &&
                    !Directory.Exists(Path.Combine(folder,"demo-复核")),"templateOriginal");
            }
            void Reject(string key,Action<DrawingProfile> change,string prefix,bool confirm=false,string field=null){
                var set=new ProfileStore(path).Load(seed);
                var p=set.profiles.Single(a=>a.name==set.Default);
                Check(p.name=="GB-A3","templateDefault");
                change(p);
                p.CheckEditable();
                var file=Path.Combine(folder,key+".json");
                using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write)){
                    new DataContractJsonSerializer(typeof(ProfileSet)).WriteObject(stream,set);
                }
                var expected=File.ReadAllBytes(file);
                // Same-volume move without replacement, even if a profile appeared during preflight.
                File.Move(file,path);
                try{
                    if(confirm)run("标尺寸和孔注");else post();
                    IntPtr dialog=IntPtr.Zero;
                    for(int i=0;i<1200;i++){
                        Thread.Sleep(100);
                        dialog=FindReview(pid,title);
                        if(dialog!=IntPtr.Zero && FindButton(dialog,"返回")!=IntPtr.Zero)break;
                    }
                    Check(dialog!=IntPtr.Zero,key+"Dialog");
                    bool matched=false;
                    EnumChildWindows(dialog,(child,state)=>{
                        var text=new StringBuilder(512);
                        if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                            text.ToString().StartsWith(prefix) && (field==null || text.ToString().Contains(field)))matched=true;
                        return true;
                    },IntPtr.Zero);
                    bool blocked=FindButton(dialog,SWOffline.Layout.PlatePrompts.Save)==IntPtr.Zero &&
                        FindButton(dialog,"标尺寸和孔注")==IntPtr.Zero;
                    click("返回");wait();Intact();
                    Check(matched && blocked,key+"Notice");
                    facts[key]="blocked";
                }finally{
                    Check(File.ReadAllBytes(path).SequenceEqual(expected),"testProfileChanged");
                    File.Move(path,file);
                }
            }
            Reject("missingDrawing",p=>p.drawing=Path.Combine(folder,"missing.drwdot"),"找不到 .drwdot 文件");
            Reject("missingFormat",p=>p.format=Path.Combine(folder,"missing.slddrt"),"找不到 .slddrt 文件");
            Reject("sheetMismatch",p=>p.widthMm=425,"模板纸幅与配置不符",true);
            Reject("missingProperty",p=>p.fields.Add(new Mapping{target="图样名称",property="ProbeAbsent"}),
                "零件缺少标题栏属性 ProbeAbsent",true);
            Reject("titleOverflow",p=>p.fields.Add(new Mapping{target="图样代号",property="ProbeLong",
                cell=new SWOffline.Layout.TitleCell{x=361,y=19.5,width=48,height=8}}),"T01 ",true,"图样代号");
            post();
            bool ready=false;
            for(int i=0;i<300 && !ready;i++){
                Thread.Sleep(100);
                var dialog=FindReview(pid,title);
                ready=dialog!=IntPtr.Zero && FindButton(dialog,"预览尺寸")!=IntPtr.Zero &&
                    FindButton(dialog,"标尺寸和孔注")!=IntPtr.Zero;
            }
            click("返回");wait();Intact();
            Check(ready,"templateRetryDialog");
            Check(!File.Exists(path),"templateRestored");
            facts["templateRetry"]="default-cancelled";
            facts["draftSource"]="unchanged";
        }
    }
}
