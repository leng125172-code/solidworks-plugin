using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Fixture creation ends at the saved assembly. The installed menu
        // owns component resolution, deduplication, drafting and export.
        void AssemblyTrial(string folder){
            const string title="安装板助手 · 出图、补标与另存";
            const string config="Plate";
            const string drawingNo="DEMO-001",partName="自建样板";
            var source=Path.Combine(folder,"demo.SLDPRT");
            var path=Path.Combine(folder,"pair.SLDASM");
            var output=AssemblyBatch.Output(new AssemblyItem(source,config));
            var leaf=Path.GetFileName(output);
            var pdf=Path.Combine(output,leaf+".pdf");
            var template=Path.Combine(templates,"gb_assembly.asmdot");
            int pid=app.GetProcessID();
            var frame=new IntPtr(((IFrame)app.Frame()).GetHWndx64());
            GetWindowThreadProcessId(frame,out int owner);
            Check(product!=null && owner==pid && File.Exists(template) &&
                !Directory.EnumerateFileSystemEntries(folder).Any(),"assemblyStart");
            facts["entryPoint"]="SLDASM";
            facts["assemblyLeaf"]=leaf;
            IModelDoc2 part=null,assembly=null;
            bool dispatched=false,profileOwned=false;
            var settings=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWPlateAssistant","profiles.json");
            var saved=Path.Combine(folder,"assembly-profile.json");
            bool Clean(IModelDoc2 model,string file,string key)=>
                model!=null && model.GetPathName()==file && !model.GetSaveFlag() &&
                facts.TryGetValue(key,out var sha) && LayeredHash(file)==sha;
            bool Sources()=>Clean(assembly,path,"assemblyHash") && Clean(part,source,"partHash") &&
                part.ConfigurationManager.ActiveConfiguration.Name==config;
            bool Original()=>app.GetDocumentCount()==2 && ReferenceEquals(app.IActiveDoc2,assembly) && Sources();
            bool NoDraft()=>!Directory.EnumerateFileSystemEntries(folder,"SWDraft-*").Any() &&
                !Directory.EnumerateDirectories(folder).Any();
            void Send(IModelDoc2 model){
                Check(ReferenceEquals(app.IActiveDoc2,model) && FindReview(pid,title)==IntPtr.Zero &&
                    PostMessage(frame,0x111,new IntPtr(product[2]),IntPtr.Zero),"assemblyPost");
                dispatched=true;
            }
            IntPtr Prompt(string action,params string[] tokens){
                IntPtr dialog=IntPtr.Zero;
                for(int attempt=0;attempt<1200;attempt++){
                    Thread.Sleep(100);
                    dialog=FindReview(pid,title);
                    if(dialog!=IntPtr.Zero && FindButton(dialog,action)!=IntPtr.Zero)break;
                    if(dialog!=IntPtr.Zero && attempt>=5 &&
                        (FindButton(dialog,"返回")!=IntPtr.Zero || FindButton(dialog,PlatePrompts.Discard)!=IntPtr.Zero)){
                        CapturePlateIssue(dialog,"assembly");
                        break;
                    }
                }
                Check(dialog!=IntPtr.Zero && FindButton(dialog,action)!=IntPtr.Zero,"assemblyPrompt"+action);
                bool match=false;
                EnumChildWindows(dialog,(child,state)=>{
                    var text=new StringBuilder(4096);
                    if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(text.Capacity),text,2,500,out var length)!=IntPtr.Zero &&
                        tokens.All(t=>text.ToString().Contains(t)))match=true;
                    return true;
                },IntPtr.Zero);
                Check(match,"assemblyText"+action);
                return dialog;
            }
            void Click(IntPtr dialog,string action){
                Thread.Sleep(1250); // Allow the real dialog to paint before checking and dispatching.
                var button=FindButton(dialog,action);
                Check(dialog==FindReview(pid,title) && button!=IntPtr.Zero &&
                    PostMessage(button,0xf5,IntPtr.Zero,IntPtr.Zero),"assemblyClick"+action);
                for(int i=0;i<1200;i++){
                    Thread.Sleep(100);
                    if(dialog!=FindReview(pid,title) || FindButton(dialog,action)!=button)return;
                }
                Check(false,"assemblyDismiss"+action);
            }
            void Done(){
                for(int i=0;i<1200;i++){
                    Thread.Sleep(100);
                    Check(FindReview(pid,title)==IntPtr.Zero,"assemblyUnexpectedDialog");
                    try{
                        if((int)CadSession.ReadCommandInfo(app,"CanConfigure")==1)return;
                    }catch(COMException ex) when(ex.HResult==unchecked((int)0x80010001) || ex.HResult==unchecked((int)0x8001010A)){}
                }
                Check(false,"assemblyTimeout");
            }
            try{
                part=(IModelDoc2)app.NewDocument(Path.Combine(templates,"gb_part.prtdot"),0,0,0);
                Check(part is IPartDoc && part.GetPathName()=="" && app.GetDocumentCount()==1 &&
                    ReferenceEquals(app.IActiveDoc2,part),"assemblyPart");
                var props=part.Extension.get_CustomPropertyManager("");
                int textType=(int)swCustomInfoType_e.swCustomInfoText;
                Check(props.Add3("图号/规格",textType,drawingNo,1)==0 &&
                    props.Add3("名称",textType,partName,1)==0,"assemblySetProperties");
                MakeH07(part,source);
                bool Matches(string property,string expected){
                    var stored=part.Extension.get_CustomPropertyManager("");
                    int status=stored.Get6(property,false,out var raw,out var value,out var resolved,out var linked);
                    return status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                        resolved && !linked && raw==expected && value==expected;
                }
                Check(Matches("图号/规格",drawingNo) && Matches("名称",partName) &&
                    Clean(part,source,"partHash"),"assemblySavedProperties");
                assembly=(IModelDoc2)app.NewDocument(template,0,0,0);
                Check(assembly is IAssemblyDoc && ReferenceEquals(assembly,app.IActiveDoc2) &&
                    app.GetDocumentCount()==2 && assembly.GetPathName()=="","assemblyNew");
                var model=(IAssemblyDoc)assembly;
                IComponent2 Insert(double x){
                    assembly.ClearSelection2(true);
                    var item=(IComponent2)model.AddComponent5(source,
                        (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig,
                        "",true,config,x,0,0);
                    Check(item!=null && item.GetPathName()==source && item.ReferencedConfiguration==config &&
                        ReferenceEquals(item.GetModelDoc2(),part),"assemblyInsert");
                    return item;
                }
                var components=new[]{Insert(0),Insert(.180)};
                assembly.ClearSelection2(true);
                assembly.ForceRebuild3(false);
                Check(components[0].Name2!=components[1].Name2 && model.GetComponentCount(true)==2 &&
                    !File.Exists(path) && ReferenceEquals(app.IActiveDoc2,assembly),"assemblyInstances");
                Save(assembly,path);
                // Inserting the second instance can mark the synthetic part
                // dirty. Finish fixture authoring before recording menu inputs.
                Check(!dispatched && app.GetDocumentCount()==2 && assembly.GetPathName()==path &&
                    part.GetPathName()==source && ReferenceEquals(app.IActiveDoc2,assembly) &&
                    part.ConfigurationManager.ActiveConfiguration.Name==config &&
                    LayeredHash(source)==facts["partHash"],"assemblySetupSource");
                if(part.GetSaveFlag()){
                    int errors=0,warnings=0;
                    Check(part.Save3(1,ref errors,ref warnings) && errors==0 && warnings==0 &&
                        !part.GetSaveFlag(),"assemblySetupSave");
                    facts["assemblySetupSaved"]="yes";
                }
                facts["partHash"]=LayeredHash(source);
                facts["assemblyHash"]=LayeredHash(path);
                void SelectAndPlan(int count){
                    Check(Original() && NoDraft(),"assemblyBeforeSelection");
                    assembly.ClearSelection2(true);
                    for(int i=0;i<count;i++)
                        Check(components[i].Select4(i!=0,null,false),"assemblySelect"+i);
                    var selection=(ISelectionMgr)assembly.SelectionManager;
                    Check(selection.GetSelectedObjectCount2(-1)==count,"assemblySelectionCount");
                    for(int i=0;i<count;i++){
                        var component=selection.GetSelectedObject6(i+1,-1) as IComponent2 ??
                            selection.GetSelectedObjectsComponent4(i+1,-1) as IComponent2;
                        Check(component!=null && component.Name2==components[i].Name2 && component.GetPathName()==source &&
                            component.ReferencedConfiguration==config,"assemblySelected"+i);
                    }
                    Send(assembly);
                    var dialog=Prompt("开始出图","共 1 份",Path.GetFileName(source),config);
                    Check(FindButton(dialog,"返回")!=IntPtr.Zero,"assemblyReturnButton");
                    Click(dialog,count==1?"返回":"开始出图");
                }
                // Exercise the installed menu with an explicit mapping in a fresh
                // profile. Never replace a user profile, backup or pending edit.
                var home=Path.GetDirectoryName(settings);
                Directory.CreateDirectory(home);
                Check((File.GetAttributes(home)&FileAttributes.ReparsePoint)==0 &&
                    !Directory.EnumerateFileSystemEntries(home,"profiles.json*").Any(),"assemblyEmptyProfile");
                var store=new Profiles.ProfileStore(saved);
                var set=store.Load(Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                    "SWPlateAssistant","templates.json"));
                var profile=set.profiles.Single(p=>p.name==set.Default);
                Check(profile.name=="GB-A3" && profile.fields.Count==0,"assemblyProfileSeed");
                profile.fields.Add(new Profiles.Mapping{target="图样代号",property="图号/规格",
                    cell=new TitleCell{x=361,y=19.5,width=48,height=8}});
                store.Save(set);
                facts["assemblyProfileSha256"]=LayeredHash(saved);
                File.Copy(saved,settings,false);
                profileOwned=true;
                SelectAndPlan(1);
                Done();
                Check(Original() && NoDraft(),"assemblyCancel");
                facts["assemblyCancel"]="clean";
                SelectAndPlan(2);
                facts["assemblySelected"]="1/2";
                facts["assemblyUnique"]="1";
                var datum=Prompt(PlatePrompts.Annotate,"左边为 X 零点","下边为 Y 零点",drawingNo,partName);
                facts["assemblyProperties"]="verified";
                Click(datum,PlatePrompts.Annotate);
                Done();
                var copy=app.IActiveDoc2;
                var temporary=Directory.GetFiles(folder,"SWDraft-*.SLDDRW").Single();
                Check(copy is IDrawingDoc && copy.GetPathName()==temporary && app.GetDocumentCount()==3 &&
                    Sources() && !Directory.Exists(output),"assemblyWork");
                string inspectionFailure=null;
                try{InspectH07(copy,part,false,facts["assemblyProfileSha256"]);}
                catch(Exception ex) when(ex is InvalidDataException || ex is InvalidOperationException){
                    inspectionFailure=ex is InvalidDataException?ex.Message.Split(' ')[0]:facts["stage"];
                    facts["assemblyCheck"]=inspectionFailure;
                }
                Check(ReferenceEquals(app.IActiveDoc2,copy) && copy.GetPathName()==temporary,"assemblyWorkOwner");
                Send(copy);
                var save=Prompt(PlatePrompts.Discard);
                Check(FindButton(save,"继续调整")!=IntPtr.Zero,"assemblyReview");
                if(inspectionFailure!=null || FindButton(save,PlatePrompts.Save)==IntPtr.Zero){
                    CapturePlateIssue(save,"assembly");
                    Click(save,PlatePrompts.Discard);
                    Click(Prompt("确认删除","只删除本次临时副本"),"确认删除");
                    Done();
                    Check(Original() && NoDraft(),"assemblyDiscard");
                    facts["assemblyDiscard"]="clean";
                    Check(false,"assemblyBlocked");
                }
                Check(Prompt(PlatePrompts.Save,"原文件","保存位置",leaf)==save,"assemblySaveDialog");
                var button=FindButton(save,PlatePrompts.Save);
                CheckH07Formats(pid,title,save,button,false);
                facts.Remove("h07Formats");
                var sw=FindButton(save,PlatePrompts.SwFile);
                Check(FindReview(pid,title)==save && sw!=IntPtr.Zero &&
                    FormatMessage(sw,0xf5,IntPtr.Zero,IntPtr.Zero,2,2000,out _)!=IntPtr.Zero,"assemblyPdfSelect");
                foreach(var label in new[]{PlatePrompts.SwFile,PlatePrompts.PdfFile,PlatePrompts.DwgFile,PlatePrompts.DxfFile}){
                    var box=FindButton(save,label);
                    Check(FindReview(pid,title)==save && box!=IntPtr.Zero &&
                        FormatMessage(box,0xf0,IntPtr.Zero,IntPtr.Zero,2,1000,out var value)!=IntPtr.Zero &&
                        value.ToInt64()==(label==PlatePrompts.PdfFile?1:0),"assemblyPdfOnly");
                }
                Check(FindButton(save,PlatePrompts.Save)==button,"assemblySaveOwner");
                Click(save,PlatePrompts.Save);
                Done();
                Check(Original() && !File.Exists(temporary) && app.GetOpenDocumentByName(temporary)==null &&
                    !Directory.EnumerateFileSystemEntries(folder,"SWDraft-*").Any(),"assemblyReturn");
                facts["assemblyReturn"]="active";
                facts["assemblySource"]="unchanged";
                Check(Directory.GetDirectories(folder).SequenceEqual(new[]{output}) &&
                    (File.GetAttributes(output)&FileAttributes.ReparsePoint)==0 &&
                    Directory.GetFileSystemEntries(output).SequenceEqual(new[]{pdf}) &&
                    (File.GetAttributes(pdf)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0 &&
                    new FileInfo(pdf).Length>0,"assemblyDelivery");
                facts["assemblyPdfSha256"]=LayeredHash(pdf);
                facts["assemblyExport"]="PDF";
            }finally{
                if(profileOwned){
                    if((File.GetAttributes(settings)&FileAttributes.ReparsePoint)!=0 ||
                        LayeredHash(settings)!=facts["assemblyProfileSha256"])Check(false,"assemblyProfileChanged");
                    File.Move(settings,Path.Combine(folder,"used-profile.json"));
                    facts["assemblyProfile"]="archived";
                }
                // Do not close an unrecognized document, a modified source,
                // or any window while an unexpected prompt is present.
                if(FindReview(pid,title)==IntPtr.Zero){
                    if(assembly!=null && app.GetDocumentCount()==2 && ReferenceEquals(app.IActiveDoc2,assembly) &&
                        (Sources() || (!dispatched && assembly.GetPathName()=="")))
                        app.CloseDoc(assembly.GetTitle());
                    if(part!=null && app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,part) &&
                        (Clean(part,source,"partHash") || (!dispatched && part.GetPathName()=="")))
                        app.CloseDoc(part.GetTitle());
                }
            }
        }
    }
}
