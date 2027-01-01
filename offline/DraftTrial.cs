using System.Runtime.InteropServices;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW",ExactSpelling=true)]
        static extern IntPtr FormatMessage(IntPtr h,int msg,IntPtr w,IntPtr l,int flags,int timeout,out IntPtr value);

        // Use the actual installed dialog and its system-style check boxes.
        // Do not set state directly or change export preferences.
        void CheckH07Formats(int pid,string title,IntPtr dialog,IntPtr save,bool all,string prefix="h07"){
            var labels=new[]{PlatePrompts.SwFile,PlatePrompts.PdfFile,PlatePrompts.DwgFile,PlatePrompts.DxfFile};
            var boxes=new IntPtr[labels.Length];
            var matches=new int[labels.Length];
            EnumChildWindows(dialog,(child,state)=>{
                var name=new System.Text.StringBuilder(128);
                var text=new System.Text.StringBuilder(128);
                GetWindowThreadProcessId(child,out int owner);
                if(owner==pid && IsWindowVisible(child) && IsWindowEnabled(child) &&
                    GetClassName(child,name,128)>0 && (name.ToString()=="Button" ||
                        name.ToString().StartsWith("WindowsForms10.BUTTON.",StringComparison.OrdinalIgnoreCase)) &&
                    SendMessageTimeout(child,13,new IntPtr(text.Capacity),text,2,500,out var length)!=IntPtr.Zero){
                    int at=Array.IndexOf(labels,text.ToString());
                    if(at>=0){boxes[at]=child;matches[at]++;}
                }
                return true;
            },IntPtr.Zero);
            Check(matches.All(n=>n==1) && boxes.Distinct().Count()==4,"h07FormatControls");
            void Verify(int bits){
                Check(FindReview(pid,title)==dialog && IsWindowVisible(save) && IsWindowEnabled(save)==(bits!=0) &&
                    FindButton(dialog,PlatePrompts.Save)==(bits!=0?save:IntPtr.Zero),"h07FormatSave"+bits);
                for(int i=0;i<boxes.Length;i++){
                    Check(FindButton(dialog,labels[i])==boxes[i] &&
                        FormatMessage(boxes[i],0xf0,IntPtr.Zero,IntPtr.Zero,2,1000,out var value)!=IntPtr.Zero &&
                        value.ToInt64()==((bits>>i)&1),"h07FormatState"+bits+"_"+i);
                }
            }
            void Toggle(int index,int bits){
                Check(FindReview(pid,title)==dialog && FindButton(dialog,labels[index])==boxes[index] &&
                    FormatMessage(boxes[index],0xf5,IntPtr.Zero,IntPtr.Zero,2,2000,out _)!=IntPtr.Zero,
                    "h07FormatToggle"+index);
                Verify(bits);
            }
            Verify(3);
            if(all){
                Toggle(0,2);Toggle(1,0); // Nothing selected: the same save button must be disabled.
                Toggle(2,4);             // DWG alone must enable saving.
                Toggle(3,12);Toggle(1,14);Toggle(0,15);
            }
            facts[prefix+"Formats"]=all?"default/none/DWG/all":"default";
        }

        void DraftTrial(IModelDoc2 original,IView view,string source,string folder,bool withNotes,bool multiple,bool stepped=false,bool slot=false,bool previewOnly=false,string control=null){
            int singleIndex=SingleBoreIndex(control);
            bool singleBore=singleIndex!=0,arcSlot=ArcSlotMode(control),notch=NotchMode(control),r3=R3Mode(control),finish=FinishMode(control);
            bool channel=InstalledChannelId(control)!=null;
            var bm02Kind=Bm02Mode(control);
            bool bm02=bm02Kind!=Bm02Kind.None;
            bool existingPlate=control=="engh13drawing" || ((singleBore || arcSlot || notch || r3 || finish || channel || bm02) && control.EndsWith("drawing",StringComparison.Ordinal));
            bool exportAll=control=="engh07drawing";
            string plateId=channel?InstalledChannelId(control):finish?FinishId(control):r3?R3Id(control):notch?"notch":arcSlot?"arcslot":bm02?"bm02":singleBore?control.Substring(3,3):"h13";
            bool installedPlate=singleBore || arcSlot || notch || r3 || finish || channel || bm02 || existingPlate || control=="engh13part";
            const string title="安装板助手 · 出图、补标与另存";
            var root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline");
            var pid=app.GetProcessID();
            var marker=product!=null?new[]{pid.ToString(),product[2].ToString()}:File.ReadAllText(Path.Combine(root,"draft-command.txt")).Split(' ');
            var frame=new IntPtr(((IFrame)app.Frame()).GetHWndx64());
            GetWindowThreadProcessId(frame,out int owner);
            int command=int.Parse(marker[1]);
            Check(marker[0]==pid.ToString() && owner==pid && command>0 && command<=65535,"draftOwner");
            bool? expectDelivery=null;
            bool expectH21=!withNotes && !slot;
            string noSideMessage=control=="noSide"?"V17 视图 "+view.Name+" 缺少表达板厚的侧视图。":null;
            string missingLabel=null;
            void Click(string caption)=>ClickKnown(caption,IntPtr.Zero);
            void ClickKnown(string caption,IntPtr confirmed){
                bool channelStart=channel && caption=="预览尺寸";
                bool finishStart=finish && caption=="确认并预览";
                bool arcStart=arcSlot && caption=="预览尺寸";
                bool layeredStart=(notch || r3 || finish || LayeredMode(control)) && caption=="预览尺寸";
                string expectedTitle=arcStart?"安装板助手 · 圆弧槽复核":layeredStart?"安装板助手 · 槽层复核":title;
                IntPtr dialog=IntPtr.Zero,button=IntPtr.Zero;
                // The production command runs on the CAD UI thread before
                // the corresponding button is available.
                int dialogPolls=installedPlate?1200:150;
                for(int i=0;i<dialogPolls;i++){
                    Thread.Sleep(100);
                    dialog=FindReview(pid,expectedTitle);
                    if((arcStart || notch && layeredStart) && !existingPlate && product!=null && dialog==IntPtr.Zero &&
                        !facts.ContainsKey(plateId+"DatumPrompt") && i>=5){
                        var warning=FindReview(pid,title);
                        if(warning!=IntPtr.Zero && SlotDatumIssue(pid,frame,warning,root,folder,source,notch)){
                            facts[plateId+"Issue"]=notch?"S01":"G53";
                            if(FindReview(pid,title)==warning && SlotDatumIssue(pid,frame,warning,root,folder,source,notch)){
                                ClickKnown("返回",warning);
                                if(CompoundWindows(pid,frame,IntPtr.Zero) && app.GetProcessID()==pid &&
                                    app.RevisionNumber()=="29.5.1" && app.GetDocumentCount()==1 &&
                                    ReferenceEquals(app.IActiveDoc2,original) && original.GetPathName()==source &&
                                    !original.GetSaveFlag() && LayeredHash(source)==facts["partHash"]){
                                    facts[plateId+"IssueReturned"]="verified";
                                    if(notch)facts.Remove("notchRetained");
                                }
                            }
                            Check(false,notch?"notchS01":"arcslotG53");
                        }
                    }
                    if(control=="engdifbeveldrawing" && product!=null && caption=="继续调整" &&
                       dialog!=IntPtr.Zero && i>=5 && FindButton(dialog,"返回")!=IntPtr.Zero &&
                       ExistingBevelIssue(pid,frame,dialog,root,folder,source)){
                        facts[plateId+"Issue"]="generic-command-error";
                        if(FindReview(pid,title)==dialog && ExistingBevelIssue(pid,frame,dialog,root,folder,source)){
                            ClickKnown("返回",dialog);
                            if(CompoundWindows(pid,frame,IntPtr.Zero) && app.GetProcessID()==pid &&
                               app.RevisionNumber()=="29.5.1" && (int)CadSession.ReadCommandInfo(app,"CanConfigure")==1 &&
                               app.GetDocumentCount()==2 && ReferenceEquals(app.IActiveDoc2,original) &&
                               original.GetPathName()==source && !original.GetSaveFlag() &&
                               view.ReferencedDocument is IModelDoc2 model && !model.GetSaveFlag() &&
                               model.GetPathName()==Path.Combine(folder,"demo.SLDPRT") &&
                               Bm02SourceOnly(folder,source,true) && LayeredHash(source)==facts[plateId+"InputSha256"] &&
                               LayeredHash(model.GetPathName())==facts["partHash"]){
                                facts[plateId+"IssueReturned"]="verified";
                                facts.Remove(plateId+"Retained");
                            }
                        }
                        Check(false,plateId+"PreviewFailed");
                    }
                    // A failed native cut can replace the expected preview with a
                    // single Return button. Only dismiss the exact diagnostic on
                    // this probe's untouched part. Never acknowledge an unknown modal.
                    if(finish && !existingPlate && product!=null && caption=="继续调整" &&
                        dialog!=IntPtr.Zero && i>=5 && FindButton(dialog,"返回")!=IntPtr.Zero &&
                        FinishCutFailure(pid,frame,dialog,root,folder,source,plateId,out var detail)){
                        facts[plateId+"Blockers"]=detail.StartsWith("J61/",StringComparison.Ordinal)?"J61":
                            detail.StartsWith("J15/",StringComparison.Ordinal)?"J15":"J14";
                        facts[plateId+"CutReadback"]=detail;
                        if(FindReview(pid,title)==dialog &&
                            FinishCutFailure(pid,frame,dialog,root,folder,source,plateId,out var again) && detail==again){
                            ClickKnown("返回",dialog);
                            if(CompoundWindows(pid,frame,IntPtr.Zero) && app.GetProcessID()==pid &&
                               app.RevisionNumber()=="29.5.1" && (int)CadSession.ReadCommandInfo(app,"CanConfigure")==1 &&
                               app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,original) &&
                               original.GetPathName()==source && !original.GetSaveFlag() && Bm02SourceOnly(folder,source,false) &&
                               LayeredHash(source)==facts["partHash"]){
                                facts[plateId+"IssueReturned"]="verified";
                                facts.Remove(plateId+"Retained");
                            }
                        }
                        Check(false,plateId+"CutError");
                    }
                    if(confirmed!=IntPtr.Zero)Check(confirmed==dialog,plateId+"ReviewChanged");
                    if(dialog!=IntPtr.Zero && (button=FindButton(dialog,caption))!=IntPtr.Zero)break;
                }
                try {
                    if(channelStart || finishStart || arcStart || layeredStart){
                        bool recognized=false;
                        if(dialog!=IntPtr.Zero)EnumChildWindows(dialog,(child,state)=>{
                            var text=new System.Text.StringBuilder(512);
                            if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                                (channelStart?InstalledChannelDatum(plateId,text.ToString()):
                                finishStart?FinishDatum(plateId,text.ToString()):
                                arcStart?text.ToString().Contains("共 1 处结构") && text.ToString().Contains("以毛坯 X、Y 最小端为零点") &&
                                    text.ToString().Contains("起角和终角以 X 正向为 0°"):
                                r3?text.ToString().Contains("共 1 处结构") && text.ToString().Contains("规划 1 个原生剖视") &&
                                    text.ToString().Contains("窗口取左下边") && text.ToString().Contains("背视比例")==R3Rear(control):
                                notch?text.ToString().Contains("共 4 处结构") && text.ToString().Contains("规划 0 个原生剖视") &&
                                    text.ToString().Contains("左右开口槽取圆心 Y，上下开口槽取圆心 X"):
                                text.ToString().Contains("共 10 处结构") && text.ToString().Contains("规划 4 个原生剖视") &&
                                text.ToString().Contains("在副本预览，复核后另存")))recognized=true;
                            return true;
                        },IntPtr.Zero);
                        Check(recognized,channelStart?plateId+"ConfirmPlan":arcStart?"arcslotConfirmPlan":"layeredConfirmPlan");
                        if(channelStart)Check(button!=IntPtr.Zero && FindReview(pid,title)==dialog &&
                            FindButton(dialog,caption)==button,plateId+"DatumDialog");
                        if(arcStart || notch || r3 || finish || channel)facts[plateId+"DatumPrompt"]="verified";
                    }
                    if(channel && (caption=="删除临时副本" || caption=="确认删除")){
                        bool remove=caption=="确认删除",matched=false;
                        if(dialog!=IntPtr.Zero)EnumChildWindows(dialog,(child,state)=>{
                            var text=new System.Text.StringBuilder(2048);
                            if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(2048),text,2,500,out var got)!=IntPtr.Zero &&
                               (remove?text.ToString()=="删除本次通道预览副本及其修改？原件保留。":
                                   text.ToString().StartsWith("通道剖视预览",StringComparison.Ordinal) &&
                                   FindButton(dialog,"继续调整")!=IntPtr.Zero))matched=true;
                            return true;
                        },IntPtr.Zero);
                        Check(matched && button!=IntPtr.Zero && FindReview(pid,title)==dialog &&
                            FindButton(dialog,caption)==button,plateId+"DiscardPrompt");
                    }
                    if(finish && caption=="继续调整"){
                        bool preview=false;
                        if(dialog!=IntPtr.Zero)EnumChildWindows(dialog,(child,state)=>{
                            var text=new System.Text.StringBuilder(1024);
                            if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(1024),text,2,500,out var got)!=IntPtr.Zero &&
                                text.ToString().StartsWith(FinishTitle(plateId)+"预览，共 "+FinishMarkCount(plateId)+" 项尺寸，",StringComparison.Ordinal) &&
                                text.ToString().Contains("请复核剖面和加工面"))preview=true;
                            return true;
                        },IntPtr.Zero);
                        if(!preview && dialog!=IntPtr.Zero)CapturePlateIssue(dialog,plateId);
                        Check(preview && FindReview(pid,title)==dialog && FindButton(dialog,caption)==button,plateId+"PreviewMessage");
                    }
                    if(control=="noSide"){
                        bool found=false;
                        if(dialog!=IntPtr.Zero)EnumChildWindows(dialog,(child,state)=>{
                            var text=new System.Text.StringBuilder(512);
                            if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero &&
                                text.ToString().StartsWith(noSideMessage,StringComparison.Ordinal))found=true;
                            return true;
                        },IntPtr.Zero);
                        Check(found && FindButton(dialog,"预览尺寸")==IntPtr.Zero &&
                            FindButton(dialog,"标尺寸和孔注")==IntPtr.Zero &&
                            FindButton(dialog,PlatePrompts.Save)==IntPtr.Zero,"missingSideMessage");
                    }
                    if(expectDelivery.HasValue){
                        Check(dialog!=IntPtr.Zero && FindButton(dialog,"删除临时副本")!=IntPtr.Zero &&
                            (FindButton(dialog,PlatePrompts.Save)!=IntPtr.Zero)==expectDelivery.Value,"deliveryAvailability");
                        if(!expectDelivery.Value){
                            bool blocked=false;
                            EnumChildWindows(dialog,(child,state)=>{
                                var text=new System.Text.StringBuilder(1024);
                                if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(1024),text,2,500,out var length)!=IntPtr.Zero &&
                                    (LayeredMode(control)?text.ToString().Contains("综合板尺寸复核") && text.ToString().Contains("G71 ") &&
                                        text.ToString().Contains("已复核 4 个剖面的深度引用"):
                                    GrooveMode(control)?text.ToString().Contains("双端槽预览") && text.ToString().Contains("尚未开放交付") && text.ToString().Contains("槽边关联已核对"):
                                    ChannelMode(control)?text.ToString().Contains("通道剖视预览") && text.ToString().Contains("尚未开放交付") && text.ToString().Contains("剖切线已核对"):
                                    text.ToString().Contains("无法交付") && text.ToString().Contains(expectH21?"H21 ":missingTrial?"D01 ":"S16 ")) && (!missingTrial || (text.ToString().Contains(missingLabel) && text.ToString().Contains("原标注位置"))))blocked=true;
                                return true;
                            },IntPtr.Zero);
                            Check(blocked,"blockedMessage");
                        }
                        expectDelivery=null;
                    }
                    if((singleBore || arcSlot || notch || r3 || finish || channel || bm02) && button!=IntPtr.Zero && (caption=="标尺寸和孔注" || caption==PlatePrompts.Save)){
                        bool saving=caption==PlatePrompts.Save;
                        string[] required=channel?InstalledChannelSave(plateId,Path.Combine(folder,"demo-复核")):
                            finish?new[]{"4 个视图",FinishMarkCount(plateId)+" 项尺寸","保存位置","已核对设计记录、剖切位置及尺寸引用","设计版本 R3"}:
                            r3?new[]{R3Rear(control)?"5 个视图":"4 个视图","12 项尺寸","保存位置"}:
                            notch?new[]{"3 个视图","17 项尺寸","保存位置"}:arcSlot?new[]{"3 个视图","11 项尺寸","保存位置"}:saving?new[]{"原文件","保存位置"}:
                            new[]{"左边为 X 零点","下边为 Y 零点","不能用插件另存","出图、补标与另存"};
                        bool readable=false;
                        EnumChildWindows(dialog,(child,state)=>{
                            var text=new System.Text.StringBuilder(4096);
                            if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(4096),text,2,500,out var length)!=IntPtr.Zero &&
                                required.All(token=>text.ToString().Contains(token)))readable=true;
                            return true;
                        },IntPtr.Zero);
                        Check(readable && FindButton(dialog,saving?"继续调整":"预览尺寸")!=IntPtr.Zero,"h07DialogContent");
                        if(saving)CheckH07Formats(pid,title,dialog,button,exportAll,plateId);
                        facts[plateId+(saving?"SavePrompt":"DatumPrompt")]="verified";
                        // Allow the interactive desktop to finish painting the modeless children.
                        Thread.Sleep(1200);
                        Check(FindReview(pid,title)==dialog && FindButton(dialog,caption)==button,"h07DialogChanged");
                    }
                    Check(button!=IntPtr.Zero && PostMessage(button,0xf5,IntPtr.Zero,IntPtr.Zero),"draftButton"+caption);
                    // The mixed-plate command runs synchronously on the frame
                    // thread. Do not cancel an accepted prompt after only 10s.
                    int dismissPolls=installedPlate?dialogPolls:100;
                    for(int i=0;i<dismissPolls && FindReview(pid,expectedTitle)==dialog;i++)Thread.Sleep(100);
                    Check(FindReview(pid,expectedTitle)!=dialog,"draftDismiss");
                }finally{
                    if(!installedPlate && dialog!=IntPtr.Zero && FindReview(pid,expectedTitle)==dialog)PostMessage(dialog,0x10,IntPtr.Zero,IntPtr.Zero);
                }
                Thread.Sleep(500);
            }
            var statePath=Path.Combine(root,"draft-state.txt");
            void Run(string caption){
                // Never accept a previous command's completion in the same CAD process.
                if(product==null)File.Delete(statePath);
                Check(FindReview(pid,title)==IntPtr.Zero && PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),"draftPost");
                Click(caption);
            }
            PdfLockTrial pdfLock=null;
            Action<IntPtr> failedCompoundSave=null;
            void WaitDone(){
                string state="";
                for(int i=0;i<(LayeredMode(control) || installedPlate?1200:400);i++){
                    if(product!=null){
                        if(FindReview(pid,title)!=IntPtr.Zero)break;
                        if((notch || r3 || finish || channel || failedCompoundSave!=null) && !CompoundWindows(pid,frame,IntPtr.Zero)){
                            Thread.Sleep(100);
                            continue;
                        }
                        try{
                            if((int)CadSession.ReadCommandInfo(app,"CanConfigure")==1)return;
                        }catch(COMException ex) when(ex.HResult==unchecked((int)0x80010001) || ex.HResult==unchecked((int)0x8001010A)){}
                        Thread.Sleep(100);
                        continue;
                    }
                    try{
                        using(var file=new FileStream(statePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                        using(var reader=new StreamReader(file))state=reader.ReadToEnd();
                    }catch(IOException){state="";}
                    if(state==pid+" done")return;
                    if(state.StartsWith(pid+" issue ")){facts["reason"]=state;Thread.Sleep(400);break;}
                    Thread.Sleep(100);
                }
                var h=FindReview(pid,title);
                if(h!=IntPtr.Zero){
                    if(installedPlate){
                        CapturePlateIssue(h,plateId);
                        if(notch || r3 || finish || channel){
                            facts[plateId+"Retained"]="unconfirmed-command";
                            Check(false,plateId+"CommandError");
                        }
                        if(failedCompoundSave!=null){
                            if(pdfLock!=null && facts.TryGetValue("bm02SaveIssue",out var issue) &&
                                issue.StartsWith("PDF-export/",StringComparison.Ordinal) && pdfLock.ReleaseAfterError())
                                facts["bm02FailureFixture"]="exclusive-pdf-released";
                            failedCompoundSave(h);
                        }
                        else if(FindButton(h,"返回")!=IntPtr.Zero)ClickKnown("返回",h);
                        Check(false,plateId+"CommandError");
                    }
                    EnumChildWindows(h,(child,s)=>{
                        var b=new System.Text.StringBuilder(200);
                        if(SendMessageTimeout(child,13,new IntPtr(200),b,2,500,out var r)!=IntPtr.Zero && b.Length>3)
                            facts["draftIssue"]=b.ToString().Split('\r')[0];
                        return true;
                    },IntPtr.Zero);
                    PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
                    Thread.Sleep(400);
                    Check(false,"unexpectedDraftMessage");
                }
                facts["lastCommandState"]=state==pid+" busy"?"busy":"missingOrInvalid";
                Check(false,"commandTimeout");
            }
            byte[] ReadDrawing(){
                using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var buffer=new MemoryStream()){input.CopyTo(buffer);return buffer.ToArray();}
            }
            facts["fixtureId"]=Path.GetFileName(folder);
            var before=ReadDrawing();
            if(bm02Kind==Bm02Kind.Conflict){
                var conflictPart=existingPlate?(IModelDoc2)view.ReferencedDocument:original;
                int conflictCount=existingPlate?2:1;
                bool ConflictSourcesIntact()=>ReferenceEquals(app.IActiveDoc2,original) &&
                    original.GetPathName()==source && !original.GetSaveFlag() &&
                    conflictPart is IPartDoc && conflictPart.GetPathName()==Path.Combine(folder,"demo.SLDPRT") &&
                    !conflictPart.GetSaveFlag() && conflictPart.ConfigurationManager.ActiveConfiguration.Name=="Plate" &&
                    LayeredHash(conflictPart.GetPathName())==facts["partHash"] &&
                    (!existingPlate || (original is IDrawingDoc && LayeredHash(source)==facts["bm02InputSha256"]));
                Check(product!=null && app.GetDocumentCount()==conflictCount && ConflictSourcesIntact() &&
                    facts["bm02ConflictInput"]=="35/30/20/M12" && Bm02SourceOnly(folder,source,existingPlate),
                    "bm02ConflictSource");
                var conflictAnchors=existingPlate?Bm02ConflictAnchors(original,conflictPart,out _):null;
                // This negative case has no review or delivery actions. Do not
                // use WaitDone's generic error dismissal on unexpected prompts.
                facts["bm02Retained"]="unconfirmed-conflict-command";
                // BeginDraft reads the schedule before asking for a datum on an
                // existing drawing. A datum prompt here is an unexpected modal.
                if(existingPlate)Check(FindReview(pid,title)==IntPtr.Zero &&
                    PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),"draftPost");
                else Run("标尺寸和孔注");
                VerifyBm02Conflict(pid,title,frame,ClickKnown);
                facts.Remove("bm02Retained");
                int remaining=app.GetDocumentCount();
                facts["bm02ConflictDocuments"]=remaining.ToString();
                Check(remaining==conflictCount && ConflictSourcesIntact() && ReadDrawing().SequenceEqual(before),
                    "bm02ConflictOwner");
                if(existingPlate){
                    var currentAnchors=Bm02ConflictAnchors(original,conflictPart,out var keptX);
                    Check(conflictAnchors.SequenceEqual(currentAnchors),"bm02ConflictPreserved");
                    facts["bm02KeptX"]=keptX;
                }
                Check(Bm02SourceOnly(folder,source,existingPlate),"bm02ConflictUnexpectedFiles");
                facts["bm02ConflictDelivery"]="none";
                return;
            }
            if(installedPlate){
                int sourceCount=existingPlate?2:1;
                var model13=existingPlate?(IModelDoc2)view.ReferencedDocument:original;
                string[] InspectPlate(IModelDoc2 document,bool delivered)=>channel?
                    InspectInstalledChannel(document,model13,delivered,plateId):RaisedMode(control)?
                    InspectRaised(document,model13,delivered,control):finish?
                    InspectFinish(document,model13,delivered,control):r3?
                    InspectR3(document,model13,delivered,R3Rear(control)):arcSlot || notch?
                    InspectSlot(document,model13,delivered,notch):bm02?
                    InspectBm02(document,model13,delivered,bm02Kind):singleIndex==7?
                    InspectH07(document,model13,delivered):singleBore?
                    InspectSingleBore(document,model13,delivered,singleIndex):InspectH13(document,model13,delivered);
                var anchors13=existingPlate?PlateAnchors(original,plateId,out _):null;
                string CheckAnchors(IModelDoc2 drawing){
                    if(!existingPlate)return null;
                    var current=PlateAnchors(drawing,plateId,out var kept);
                    Check(anchors13.SequenceEqual(current),plateId+"XMoved");
                    return kept;
                }
                Check(product!=null && app.GetDocumentCount()==sourceCount && ReferenceEquals(app.IActiveDoc2,original),plateId+"InstalledSource");
                // A missing confirmation may mean a modal still owns the frame.
                // Suppress COM cleanup until the prompt has been safely dismissed.
                void StartPlate(){
                    if(notch || r3 || finish || channel)facts[plateId+"Retained"]="unconfirmed-datum";
                    Run(finish?"确认并预览":arcSlot || notch || r3 || channel?"预览尺寸":"标尺寸和孔注");
                    if(finish)Click("继续调整");
                    WaitDone();
                    if(notch || r3 || finish || channel){
                        Check(CompoundWindows(pid,frame,IntPtr.Zero),plateId+"AfterDatum");
                        facts.Remove(plateId+"Retained");
                    }
                }
                StartPlate();
                var work13=app.IActiveDoc2;
                var temporary=Directory.GetFiles(folder,"SWDraft-*.SLDDRW").Single();
                var output13=Path.Combine(folder,"demo-复核");
                bool Owned()=>app.GetDocumentCount()==sourceCount+1 && ReferenceEquals(work13,app.IActiveDoc2) &&
                    work13 is IDrawingDoc && work13.GetPathName()==temporary &&
                    original.GetPathName()==source && !original.GetSaveFlag() && ReadDrawing().SequenceEqual(before) &&
                    !Directory.Exists(output13) && !File.Exists(output13);
                Check(Owned(),plateId+"WorkingCopy");
                string[] positions13=null;
                try{CheckAnchors(work13);positions13=InspectPlate(work13,false);}
                catch(COMException ex) when((arcSlot || notch || r3 || finish || channel) && ex.HResult==unchecked((int)0x8002000D)){
                    // R157: failed external array dispatch. Only the known
                    // working copy may enter the normal review/discard path.
                    facts[plateId+"Check"]=facts["stage"]+"-array-locked";
                    Check(Owned(),plateId+"RecoveryOwner");
                }
                catch(Exception ex) when(ex is InvalidDataException || ex is InvalidOperationException){
                    facts[plateId+"Check"]=ex is InvalidDataException?ex.Message.Split(' ')[0]:facts["stage"];
                }
                // Ask the installed product to review exactly this working copy.
                // No direct export, auxiliary drawing, annotation edit or fallback.
                if(channel)facts[plateId+"Retained"]="unconfirmed-review";
                Check(Owned() && FindReview(pid,title)==IntPtr.Zero &&
                    PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),plateId+"ReviewPost");
                IntPtr review13=IntPtr.Zero;
                for(int i=0;i<1200;i++){
                    Thread.Sleep(100);
                    review13=FindReview(pid,title);
                    if(review13!=IntPtr.Zero && FindButton(review13,"删除临时副本")!=IntPtr.Zero)break;
                }
                Check(review13!=IntPtr.Zero && FindButton(review13,"删除临时副本")!=IntPtr.Zero &&
                    FindButton(review13,"继续调整")!=IntPtr.Zero,plateId+"ReviewDialog");
                bool available=FindButton(review13,PlatePrompts.Save)!=IntPtr.Zero;
                facts[plateId+"ReviewButton"]=available?"available":"blocked";
                if(!available || positions13==null){
                    if(!available)CapturePlateIssue(review13,plateId);
                    ClickKnown("删除临时副本",review13);Click("确认删除");WaitDone();
                    Check(app.GetDocumentCount()==sourceCount && ReferenceEquals(app.IActiveDoc2,original) &&
                        !Directory.EnumerateFileSystemEntries(folder,"SWDraft-*").Any() &&
                        !Directory.EnumerateDirectories(folder).Any() && !File.Exists(output13),plateId+"Discard");
                    if(channel && CompoundWindows(pid,frame,IntPtr.Zero))facts.Remove(plateId+"Retained");
                    facts[plateId+"Discard"]="clean";
                    Check(false,available?plateId+"WorkingCopyInvalid":plateId+"DeliveryBlocked");
                }
                if(bm02Kind==Bm02Kind.Compound){
                    // A timeout, unknown prompt or interrupted cleanup must never fall
                    // through to the normal source-only close path.
                    facts["bm02Retained"]="unconfirmed-save";
                    failedCompoundSave=dialog=>CloseFailedCompound(pid,frame,dialog,ClickKnown,root,folder,
                        temporary,work13,existingPlate?original:null,model13,
                        ()=>positions13.SequenceEqual(new DrawingTrial(app).InspectBm02(work13,model13,false,bm02Kind)));
                }
                using(pdfLock=control=="engbm02pdferrordrawing"?new PdfLockTrial(root,folder,facts["fixtureId"]):null){
                    ClickKnown(PlatePrompts.Save,review13);WaitDone();
                    if(channel){
                        Check(CompoundWindows(pid,frame,IntPtr.Zero),plateId+"AfterSave");
                        facts.Remove(plateId+"Retained");
                    }
                }
                if(failedCompoundSave!=null){
                    failedCompoundSave=null;
                    facts.Remove("bm02Retained");
                }
                Check(app.GetDocumentCount()==sourceCount && ReferenceEquals(app.IActiveDoc2,original) &&
                    !Directory.EnumerateFileSystemEntries(folder,"SWDraft-*").Any() &&
                    !original.GetSaveFlag() && ReadDrawing().SequenceEqual(before),plateId+"OriginalActive");
                var stem13=Path.Combine(output13,"demo-复核");
                var drawing13=stem13+".SLDDRW";
                var pdf13=stem13+".pdf";
                var deliverables=exportAll?new[]{drawing13,pdf13,stem13+".dwg",stem13+".dxf"}:new[]{drawing13,pdf13};
                var lock13=Path.Combine(output13,"~$"+Path.GetFileName(drawing13));
                bool DeliveryFiles(bool opened){
                    var entries=Directory.GetFileSystemEntries(output13);
                    if(entries.Length==deliverables.Length)return true;
                    // Only the open delivery can own this temporary SOLIDWORKS lock.
                    return opened && entries.Length==deliverables.Length+1 && entries.Contains(lock13,StringComparer.OrdinalIgnoreCase) &&
                        File.Exists(lock13) && (File.GetAttributes(lock13)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0;
                }
                bool RealPair(bool opened=false)=>Directory.Exists(output13) && Directory.GetDirectories(folder).SequenceEqual(new[]{output13}) &&
                    (File.GetAttributes(output13)&FileAttributes.ReparsePoint)==0 &&
                    DeliveryFiles(opened) &&
                    deliverables.All(path=>File.Exists(path) &&
                        (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0 && new FileInfo(path).Length>0);
                Check(RealPair() && app.GetOpenDocumentByName(drawing13)==null,plateId+"Pair");
                var hashes=deliverables.Select(LayeredHash).ToArray();
                Check(hashes.Distinct().Count()==deliverables.Length,plateId+"UniqueFiles");
                bool SameFiles()=>hashes.SequenceEqual(deliverables.Select(LayeredHash));
                int openError13=0,openWarning13=0;
                var saved13=app.OpenDoc6(drawing13,3,1,"",ref openError13,ref openWarning13);
                bool OwnDelivery()=>saved13 is IDrawingDoc && ReferenceEquals(app.IActiveDoc2,saved13) &&
                    app.GetDocumentCount()==sourceCount+1 && saved13.GetPathName()==drawing13;
                Check(OwnDelivery(),plateId+"PairOpen");
                try{
                    Check(openError13==0 && openWarning13==0,plateId+"PairOpenStatus");
                    CheckAnchors(saved13);
                    Check(positions13.SequenceEqual(InspectPlate(saved13,true)),plateId+"PairChanged");
                    if(existingPlate){
                        Check(OwnDelivery() && !saved13.GetSaveFlag(),plateId+"RepeatOwner");
                        facts[plateId+"OpenLock"]=File.Exists(lock13)?"present":"absent";
                        Check(RealPair(true),plateId+"RepeatFiles");
                        StartPlate();
                        var again13=app.IActiveDoc2;
                        var repeatPath13=Directory.GetFiles(output13,"SWDraft-*.SLDDRW").Single();
                        Check(again13 is IDrawingDoc && again13.GetPathName()==repeatPath13 &&
                            app.GetDocumentCount()==sourceCount+2,plateId+"RepeatCopy");
                        bool same=false;
                        try{
                            CheckAnchors(again13);
                            // No direct fill or edit. Read the result of the second menu invocation.
                            same=positions13.SequenceEqual(InspectPlate(again13,true));
                        }finally{
                            if(ReferenceEquals(again13,app.IActiveDoc2) && again13.GetPathName()==repeatPath13){
                                if(channel)facts[plateId+"Retained"]="unconfirmed-repeat-discard";
                                Run("删除临时副本");Click("确认删除");WaitDone();
                                if(channel){
                                    Check(CompoundWindows(pid,frame,IntPtr.Zero),plateId+"AfterRepeatDiscard");
                                    facts.Remove(plateId+"Retained");
                                }
                            }
                        }
                        Check(same,plateId+"RepeatChanged");
                        Check(OwnDelivery() && !saved13.GetSaveFlag() && RealPair(true),plateId+"RepeatCleanup");
                        Check(SameFiles(),plateId+"RepeatHashes");
                        facts[plateId+"Repeat"]="unchanged";
                    }
                }finally{
                    if(!(channel && facts.ContainsKey(plateId+"Retained")) && OwnDelivery() && !saved13.GetSaveFlag())app.CloseDoc(saved13.GetTitle());
                }
                Check(app.GetDocumentCount()==sourceCount && ReferenceEquals(app.IActiveDoc2,original) &&
                    app.GetOpenDocumentByName(drawing13)==null && RealPair() &&
                    SameFiles(),plateId+"PairClose");
                if(existingPlate)facts[plateId+(r3 || finish || channel?"KeptWidth":"KeptX")]=CheckAnchors(original);
                facts["draftPair"]="saved";
                facts[plateId+"Delivery"]=exportAll?"SLDDRW+PDF+DWG+DXF":"SLDDRW+PDF";
                facts[plateId+"Reopened"]=(singleBore || arcSlot || notch || r3 || finish || channel || bm02)?facts[plateId+"SavedViews"]:"3";
                facts[plateId+"PdfSha256"]=hashes[1];
                facts[plateId+"DrawingSha256"]=hashes[0];
                if(exportAll){
                    facts["h07DwgSha256"]=hashes[2];
                    facts["h07DxfSha256"]=hashes[3];
                }
                return;
            }
            if(ChannelMode(control) || GrooveMode(control) || LayeredMode(control)){
                var documents=app.GetDocumentCount();
                var modelPath=Path.Combine(folder,"demo.SLDPRT");
                var originalModel=LayeredMode(control)?LayeredBytes(modelPath):null;
                var files=Directory.GetFiles(folder).OrderBy(path=>path).ToArray();
                var old=view==null?null:new PlateViews((IDrawingDoc)original).Positions();
                Run("预览尺寸");WaitDone();
                if(LayeredMode(control))CheckLayeredPreview(original,folder);
                else if(GrooveMode(control))CheckUndercutPreview(original,folder,control.Contains("tee"));
                else CheckChannelPreview(original,folder,control.Contains("cross"));
                string destination=Path.Combine(folder,Path.GetFileNameWithoutExtension(source)+"-复核");
                if(LayeredMode(control)){
                    Check(!Directory.Exists(destination) && !File.Exists(destination),"noEarlyPair");
                    Directory.CreateDirectory(destination);
                    string guard=Path.Combine(destination,"existing.txt");
                    File.WriteAllText(guard,"keep");
                    expectDelivery=false;
                    Run("继续调整");WaitDone();
                    Check(File.ReadAllText(guard)=="keep" && Directory.GetFileSystemEntries(destination).Length==1,
                        "protectLayeredOutput");
                    facts["layeredCollision"]="protected";
                    File.Delete(guard);
                    Directory.Delete(destination,false);
                }else{
                    expectDelivery=false;
                    Run("继续调整");WaitDone();
                }
                if(LayeredPairMode(control)){
                    expectDelivery=true;
                    Run(PlatePrompts.Save);WaitDone();
                    string stem=Path.Combine(destination,Path.GetFileName(destination));
                    string released=stem+".SLDDRW";
                    Check(Directory.GetFileSystemEntries(destination).Length==2 && File.Exists(released) &&
                        new FileInfo(stem+".pdf").Length>0,"layeredPair");
                    int openError=0,openWarning=0;
                    var savedPair=app.OpenDoc6(released,3,1,"",ref openError,ref openWarning);
                    Check(savedPair!=null && openError==0 && openWarning==0 && savedPair.GetPathName()==released,
                        "layeredPairReopen");
                    try{CheckLayeredPreview(original,folder,released);}
                    finally{app.CloseDoc(savedPair.GetTitle());}
                    facts["draftPair"]="saved";
                    facts["draftReopen"]="checked";
                }else{
                    expectDelivery=false;
                    if(LayeredMode(control))expectDelivery=null;
                    Run("删除临时副本");Click("确认删除");WaitDone();
                    if(LayeredMode(control))Check(!Directory.Exists(destination),"layeredDiscardNoPair");
                }
                Check(app.GetDocumentCount()==documents && !original.GetSaveFlag() &&
                    original.GetPathName()==source && ReadDrawing().SequenceEqual(before) &&
                    (old==null || old.SequenceEqual(new PlateViews((IDrawingDoc)original).Positions())) &&
                    files.SequenceEqual(Directory.GetFiles(folder).OrderBy(path=>path)),"channelOriginal");
                facts["entryPoint"]=view==null?"SLDPRT":"SLDDRW";
                if(LayeredMode(control))Check(LayeredBytes(modelPath).SequenceEqual(originalModel),"layeredModelUnchanged");
                if(LayeredPairMode(control)){
                    facts["delivery"]="published";
                    return;
                }
                facts[LayeredMode(control)?"layeredDiscard":GrooveMode(control)?"grooveDiscard":"channelDiscard"]="clean";
                facts["delivery"]="blocked";
                return;
            }
            bool precise=control=="precision" || control=="profileload",large=control=="largepart",a4=control=="a4part" || control=="a4auto",fromPart=control=="bundlepart" || control=="engtemplate" || control=="titleblock" || a4 || control=="partwindow" || control=="partpanel" || control=="partslots" || precise || large || control=="frompart";
            double factor=large?4:1;
            var signature=fromPart?"":Signature(view);
            var originalViews=fromPart?null:new PlateViews((IDrawingDoc)original).Positions();
            string output=Path.Combine(folder,"demo-复核");
            string[] Temps()=>Directory.GetFiles(folder,"SWDraft-*.SLDDRW");
            void Original(){
                Check(original.GetPathName()==source && !original.GetSaveFlag() && (fromPart || Signature(view)==signature) &&
                    ReadDrawing().SequenceEqual(before) && Temps().Length==0,"originalIntact");
            }
            if(control=="noSide"){
                var layout=new PlateViews((IDrawingDoc)original);
                var documents=app.GetDocumentCount();
                Check(layout.All.Count==1 && layout.Side==null && Holes(Visible(view)).Length==7 &&
                    ReferenceEquals(original,app.IActiveDoc2),"missingSideInput");
                Original();
                Run("返回");WaitDone();Original();
                Check(ReferenceEquals(original,app.IActiveDoc2) && app.GetDocumentCount()==documents &&
                    originalViews.SequenceEqual(new PlateViews((IDrawingDoc)original).Positions()),"missingSideActive");
                Check(!Directory.EnumerateDirectories(folder).Any() &&
                    !Directory.EnumerateFiles(folder,"*.pdf").Any() &&
                    Directory.EnumerateFiles(folder,"*.SLDDRW").Where(f=>!Path.GetFileName(f).StartsWith("~$"))
                        .SequenceEqual(new[]{source},StringComparer.OrdinalIgnoreCase),"missingSideFiles");
                facts["sideGuard"]="V17";
                facts["sideSource"]="unchanged";
                facts["sideDelivery"]="no-copy-or-export";
                return;
            }
            Run("返回");WaitDone();Original();
            Check(!Directory.Exists(output),"noEarlyExport");
            facts["beforeDatum"]="unchanged";
            if(control=="gapX" || control=="gapY" || control=="gapPair" || control=="gapDuplicate"){
                var gapDocuments=app.GetDocumentCount();
                if(control=="gapDuplicate")GapNotice(control,view,folder,Run,Click,WaitDone,Original);
                else GapRepair(control,view,folder,signature,originalViews,Run,Click,WaitDone,Original);
                Check(app.GetDocumentCount()==gapDocuments && ReferenceEquals(app.IActiveDoc2,original) &&
                    originalViews.SequenceEqual(new PlateViews((IDrawingDoc)original).Positions()),"gapActive");
                Run("返回");WaitDone();Original();
                Check(!Directory.Exists(output),"gapRetry");
                facts[control+"Source"]="unchanged-retry";
                return;
            }
            if(control=="engtemplate"){
                TemplateTrial(original,folder,Run,Click,WaitDone,Original,()=>{
                    Check(FindReview(pid,title)==IntPtr.Zero && PostMessage(frame,0x111,new IntPtr(command),IntPtr.Zero),"templatePost");
                });
                return;
            }
            if(spaceTrial){
                Check(product!=null && closeSlot && !fromPart && (signature.Length>0)==xSpace,"spaceFixture");
                var drawing=(IDrawingDoc)original;
                var seed=Path.Combine(System.Environment.GetEnvironmentVariable("ProgramW6432"),"SWPlateAssistant","templates.json");
                var set=new Profiles.ProfileStore(Probe.ProfilePath()).Load(seed);
                var profile=set.profiles.Single(p=>p.name==set.Default);
                var zones=Probe.MatchZones(drawing,profile);
                double room=profile.heightMm-profile.frameMm-((double[])view.Position)[1]*1000-25*view.ScaleDecimal;
                Check(zones!=null && Math.Abs(room-6)<.01 &&
                    SheetReview.Read(drawing,zones,profile.clearanceMm).Findings.Count==0,"spaceBaseline");
                facts["spaceMm"]="6";
                Run("标尺寸和孔注");
                IntPtr issue=IntPtr.Zero;
                for(int i=0;i<1800;i++){
                    Thread.Sleep(100);
                    issue=FindReview(pid,title);
                    if(issue!=IntPtr.Zero && FindButton(issue,"返回")!=IntPtr.Zero)break;
                }
                Check(issue!=IntPtr.Zero,"spaceNotice");
                bool found=false;
                EnumChildWindows(issue,(child,state)=>{
                    var text=new System.Text.StringBuilder(512);
                    if(IsWindowVisible(child) && SendMessageTimeout(child,13,new IntPtr(512),text,2,500,out var length)!=IntPtr.Zero){
                        var line=text.ToString();
                        if(line.Length>4)facts["spaceHint"]=line.StartsWith("X ")? "X":line.StartsWith("Y ")? "Y":line.StartsWith("S17 ")? "S17":"other";
                        if(xSpace?line.StartsWith("X 组已有标注不匹配或排版无解"):line.StartsWith("S17 并排槽宽无法避让"))found=true;
                    }
                    return true;
                },IntPtr.Zero);
                bool noDelivery=FindButton(issue,PlatePrompts.Save)==IntPtr.Zero;
                Click("返回");WaitDone();Original();
                facts["spaceActive"]=ReferenceEquals(app.IActiveDoc2,original)?"source":"other";
                Check(found,"spaceHintMismatch");
                Check(noDelivery,"spaceDeliveryButton");
                Check(ReferenceEquals(app.IActiveDoc2,original),"spaceActiveSource");
                Check(originalViews.SequenceEqual(new PlateViews(drawing).Positions()),"spaceViews");
                Check(!Directory.Exists(output) && !Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"spaceFiles");
                facts["deliveryBlocked"]=xSpace?"X-ordinate":"S17-parallel";
                facts["draftSource"]="unchanged";
                // Re-enter the command to prove the failed preview is no longer pending.
                Run("返回");WaitDone();Original();
                Check(!Directory.Exists(output),"spaceRetry");
                facts["retry"]="cancelled";
                return;
            }
            if(control=="titleblock"){
                void ExpectBlock(string target,string key){
                    Run("标尺寸和孔注");
                    IntPtr dialog=IntPtr.Zero;
                    for(int i=0;i<600;i++){
                        Thread.Sleep(100);
                        dialog=FindReview(pid,title);
                        if(dialog!=IntPtr.Zero && FindButton(dialog,"返回")!=IntPtr.Zero)break;
                    }
                    Check(dialog!=IntPtr.Zero,"overflowDialog");
                    bool found=false;
                    EnumChildWindows(dialog,(child,s)=>{
                        var b=new System.Text.StringBuilder(256);
                        if(IsWindowVisible(child) &&
                            SendMessageTimeout(child,13,new IntPtr(256),b,2,500,out var r)!=IntPtr.Zero &&
                            b.ToString().StartsWith("T01 ") && b.ToString().Contains(target))found=true;
                        return true;
                    },IntPtr.Zero);
                    bool noSave=FindButton(dialog,PlatePrompts.Save)==IntPtr.Zero;
                    Click("返回");WaitDone();
                    Original();
                    Check(found && noSave && app.GetDocumentCount()==1 && ReferenceEquals(original,app.IActiveDoc2) &&
                        !Directory.Exists(output) && !Directory.GetFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).Any() &&
                        !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"overflowBlocked"+key);
                    facts[key]="T01";
                }
                ExpectBlock("图样名称","nameDialog");
                int errors=0,warnings=0;
                Check(source==Path.Combine(folder,"demo.SLDPRT") &&
                    original.Extension.get_CustomPropertyManager(original.ConfigurationManager.ActiveConfiguration.Name)
                        .Set2("PlateName","孔板")==0 &&
                    original.Extension.get_CustomPropertyManager("").Set2("PlateCode",new string('8',48))==0 &&
                    original.Save3(1,ref errors,ref warnings) && errors==0 && warnings==0,"seedWideCode");
                before=ReadDrawing();
                ExpectBlock("图样代号","codeDialog");
                facts["overflowFiles"]="no drawing or pdf";
                return;
            }
            if(control=="stepcancel" || control=="stepcopy"){
                if(control=="stepcopy"){
                    // External controller only. No annotation writes or delivery.
                    var path=Path.Combine(folder,"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW");
                    Probe.CopyOpenFile(source,path);
                    int errors=0,warnings=0;
                    var temp=app.OpenDoc6(path,3,1,"",ref errors,ref warnings);
                    Check(temp!=null && string.Equals(temp.GetPathName(),path,StringComparison.OrdinalIgnoreCase)
                        && ReferenceEquals(app.IActiveDoc2,temp),"copyOwner");
                    try{
                        Check(errors==0 && warnings==0 && originalViews.SequenceEqual(
                            new PlateViews((IDrawingDoc)temp).Positions()),"copyViews");
                    }finally{app.CloseDoc(temp.GetTitle());}
                    Check(app.GetOpenDocumentByName(path)==null && File.ReadAllBytes(path).SequenceEqual(before),"copyClosed");
                    File.Delete(path);
                    Original();
                    Check(!Directory.Exists(output),"copyNoDelivery");
                    facts["copyOnly"]="opened unchanged and removed";
                }
                else facts["cancelOnly"]="no copy or export";
                Check(!Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"noCancelPdf");
                return;
            }
            if(control=="frompart"){
                int originalCount=app.GetDocumentCount();
                Run("预览尺寸");WaitDone();
                var preview=app.IActiveDoc2;
                Check(Temps().Length==1 && preview.GetPathName()==Temps()[0] &&
                    !Directory.Exists(output),"partCoordinatePreview");
                var main=new PlateViews((IDrawingDoc)preview).Main;
                Check(PlateCoordinates.All(main).Count==16 && !PlateCoordinates.All(main).Any(d=>d.IsHoleCallout()),
                    "partCoordinatesOnly");
                expectH21=true;
                expectDelivery=false;
                Run("继续调整");WaitDone();
                Check(!Directory.Exists(output) && ReferenceEquals(preview,app.IActiveDoc2),"partCoordinateGuard");
                expectDelivery=false;
                Run("删除临时副本");Click("确认删除");WaitDone();
                Original();
                Check(!Directory.Exists(output) && !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),
                    "partCoordinateNoDelivery");
                Check(ReferenceEquals(original,app.IActiveDoc2) && app.GetDocumentCount()==originalCount &&
                    !Directory.EnumerateFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).Any(),"partCoordinateCleanup");
                facts["partCoordinateGuard"]="H21-discarded";
                expectH21=false;
            }
            int expected=tripleSlot?14:control=="dualslot" || control=="partslots"?12:(control=="panel" || control=="partpanel")?17:(control=="window" || control=="partwindow")?13:slot?(withNotes?11:8):stepped?(withNotes?16:11):withNotes?18:16;
            for(int step=fromPart || control=="dualslot" || control=="panel" || control=="window"?1:withNotes || previewOnly || control=="installedCoordinates"?2:slot?1:0;step<3;step++){
                // These historical A3 comparisons must exercise the explicit
                // one-drawing override. They never count towards default A4.
                var caption=withNotes?"标尺寸和孔注":"预览尺寸";
                if(control=="partslots" || control=="partwindow" || control=="partpanel" || control=="bundlepart"){
                    Run("改用 GB-A3");
                    Click(caption);
                    facts["paperChoice"]="explicit-A3";
                }else Run(caption);
                WaitDone();
                string originalNames;
                if(control=="stepdrain" || control=="steppreview" || (stepped && !previewOnly)){
                    // Return from a separate frame before collecting the controller's
                    // transient proxies. Never run a GC in the CAD process.
                    Check(!Directory.Exists(output),"noEarlyOutput");
                    var probes=InspectBeforeClose(Temps().Single(),signature,originalViews,Run,WaitDone,control=="steppreview",out originalNames);
                    CadSession.DrainController();
                    if(probes!=null)facts["livePreviewProxies"]=probes.Count(p=>p.IsAlive).ToString();
                    Check(!Directory.Exists(output),"noEarlyPair");
                    if(previewOnly || probes==null || facts["livePreviewProxies"]!="0"){
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output) && !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),
                            "previewNoDelivery");
                        facts["draftDiscard"]="clean";
                        facts["draftSource"]="unchanged";
                        facts["delivery"]="absent";
                        Check(probes!=null,"previewConflict");
                        Check(facts["livePreviewProxies"]=="0","proxyLifetime");
                        return;
                    }
                }else{
                    var copy=app.IActiveDoc2;
                    Check(Temps().Length==1 && copy.GetPathName()==Temps()[0] && !Directory.Exists(output),"isolatedPreview");
                    var copyViews=new PlateViews((IDrawingDoc)copy);
                    if(fromPart){
                        originalViews=copyViews.Positions();
                        double w=0,h=0;
                        var sheet=(ISheet)((IDrawingDoc)copy).GetCurrentSheet();
                        sheet.GetSize(ref w,ref h);
                        facts["sheetMm"]=Math.Round(w*1000)+"x"+Math.Round(h*1000);
                        facts["isoInitial"]=copyViews.Iso.GetDisplayMode2().ToString();
                        Check(ReferenceEquals(original,copyViews.Main.ReferencedDocument) &&
                            Math.Abs(copyViews.Main.ScaleDecimal-(a4?1:2/factor))<1e-8 && Math.Abs(copyViews.Side.ScaleDecimal-(a4?1:2/factor))<1e-8 &&
                            Math.Abs(copyViews.Iso.ScaleDecimal-.8/factor)<1e-8 &&
                            string.Equals(Path.GetFileName(sheet.GetTemplateName()),a4?"a4 - gb.slddrt":"a3 - gb.slddrt",StringComparison.OrdinalIgnoreCase),"partTemplate");
                        facts["holeScales"]=a4?"1/1/0.8":large?"0.5/0.5/0.2":"2/2/0.8";
                    }
                    var v=copyViews.Main;
                    var final=Signature(v);
                    originalNames=final.Replace("@"+Path.GetFileName(copy.GetPathName())+" ","@demo.SLDDRW ");
                    Check(PlateCoordinates.All(v).Count==expected && (fromPart || signature.Split('|').All(s=>originalNames.Split('|').Contains(s))),"draftProtection");
                    facts["draftDimensions"]=expected.ToString();
                    var preview=SheetReview.Read((IDrawingDoc)copy);
                    if(preview.Findings.Count>0){
                        facts["conflicts"]=string.Join("|",preview.Findings.Take(3));
                        foreach(var dim in PlateCoordinates.All(v)){
                            var pos=(double[])((IAnnotation)dim.GetAnnotation()).GetPosition();
                            facts["mark"+dim.GetNameForSelection().Split('@')[0]]=string.Join(",",dim.Type2,dim.GetDimension2(0).SystemValue,pos[0],pos[1]);
                        }
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(false,"previewConflict");
                    }
                    if(blockTrial || missingTrial || control=="repeatFull" || control=="repeatRepair")expectDelivery=true;
                    if(expectH21){
                        expectDelivery=false;
                        if(!stepped){
                            Check(copyViews.All.Count==3 && originalViews.SequenceEqual(copyViews.Positions()) &&
                                !copyViews.Thickness(copy,false) && PlateCoordinates.All(copyViews.Iso).Count==0 &&
                                copyViews.Side.GetDisplayMode2()==1 && copyViews.Iso.GetDisplayMode2()==1 &&
                                preview.Count==17 && !PlateCoordinates.All(v).Any(d=>d.IsHoleCallout()),"coordinateViews");
                            facts["coordinateViews"]="16+1+0";
                        }
                    }
                    Run("继续调整");WaitDone();
                    Check(!Directory.Exists(output) && Signature(v)==final,"noEarlyPair");
                    if(expectH21)facts["coordinateGuard"]="H21";
                    if(control=="repeatFull"){
                        Check(signature==originalNames && originalViews.SequenceEqual(copyViews.Positions()) &&
                            preview.Count==19 && !copyViews.Thickness(copy,false),"fullRepeat");
                        new ThroughHoles(v,Holes(Visible(v))).Verify(true);
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output),"fullCancel");
                        facts["fullRepeat"]="19-preserved-cancelled";
                        return;
                    }
                    if(missingTrial){
                        Check(closeSlot && !fromPart && !ReferenceEquals(copy,original),"missingFixture");
                        var group=PlateCoordinates.All(v).Where(d=>!d.IsHoleCallout() && d.GetText(
                            (int)SolidWorks.Interop.swconst.swDimensionTextParts_e.swDimensionTextSuffix)?.Contains("贯穿")==true)
                            .OrderBy(d=>((double[])((IAnnotation)d.GetAnnotation()).GetPosition())[0]).ToArray();
                        Check(group.Length==3,"missingWidths");
                        missingLabel=SheetReview.Label(v,group[1].GetNameForSelection());
                        copy.ClearSelection2(true);
                        Check(((IAnnotation)group[1].GetAnnotation()).Select3(false,null) &&
                            ((ISelectionMgr)copy.SelectionManager).GetSelectedObjectCount2(-1)==1,"missingSelect");
                        Check(copy.Extension.DeleteSelection2(0),"missingRemove");
                        copy.ForceRebuild3(false);
                        Check(PlateCoordinates.All(v).Count==expected-1 &&
                            !PlateCoordinates.All(v).Any(d=>SheetReview.Label(v,d.GetNameForSelection())==missingLabel),"missingCount");
                        expectDelivery=false;
                        Run("继续调整");WaitDone();
                        facts["deliveryBlocked"]="D01-middle";
                        DispatchReview("关闭",missing:true);
                        facts["missingReview"]="D01-no-target";
                        Check(!Directory.Exists(output),"missingNoExport");
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output) && !Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"missingCancel");
                        facts["draftDiscard"]="clean";
                        facts["draftSource"]="unchanged";
                        return;
                    }
                    if(blockTrial){
                        Check(product!=null && closeSlot && !fromPart,"blockFixture");
                        var widths=PlateCoordinates.All(v).Where(d=>!d.IsHoleCallout() && d.GetText(
                            (int)SolidWorks.Interop.swconst.swDimensionTextParts_e.swDimensionTextSuffix)?.Contains("贯穿")==true)
                            .OrderBy(d=>((double[])((IAnnotation)d.GetAnnotation()).GetPosition())[0]).ToArray();
                        Check(widths.Length==3,"blockWidths");
                        var mid=(IAnnotation)widths[1].GetAnnotation();
                        var right=(IAnnotation)widths[2].GetAnnotation();
                        var p=(double[])mid.GetPosition();
                        var q=(double[])right.GetPosition();
                        Check(Math.Abs(p[1]-q[1])>.001 && mid.SetPosition2(p[0],q[1],p[2]),"blockAlign");
                        copy.ForceRebuild3(false);
                        var blockedSig=Signature(v);
                        var report=SheetReview.Read((IDrawingDoc)copy,null,.75);
                        int at=report.Findings.FindIndex(f=>f.StartsWith("S16 "));
                        Check(at>=0 && report.Targets[at].Length==2,"blockDetected");
                        expectDelivery=false;
                        Run("继续调整");WaitDone();
                        Check(!Directory.Exists(output) && Signature(v)==blockedSig,"blockNoExport");
                        facts["deliveryBlocked"]="S16";
                        copy.ClearSelection2(true);
                        DispatchReview("定位标注",finding:at);
                        var selection=(ISelectionMgr)copy.SelectionManager;
                        var expectedNames=widths.Skip(1).Select(d=>d.GetNameForSelection()).OrderBy(n=>n);
                        Check(selection.GetSelectedObjectCount2(-1)==2 &&
                            Enumerable.Range(1,2).Select(k=>((IDisplayDimension)selection.GetSelectedObject6(k,-1))
                            .GetNameForSelection()).OrderBy(n=>n).SequenceEqual(expectedNames),"blockPair");
                        facts["located"]="middle-right";
                        copy.ClearSelection2(true);
                        Check(mid.SetPosition2(p[0],p[1],p[2]),"blockRestore");
                        copy.ForceRebuild3(false);
                        Check(Signature(v)==final && SheetReview.Read((IDrawingDoc)copy,null,.75).Findings.Count==0,"blockClean");
                        expectDelivery=true;
                        Run("继续调整");WaitDone();
                        Check(!Directory.Exists(output),"blockNoConfirm");
                        facts["deliveryRestored"]="yes";
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output) && !Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"blockCancel");
                        facts["draftDiscard"]="clean";
                        facts["draftSource"]="unchanged";
                        return;
                    }
                    if(previewOnly){
                        var layout=new PlateViews((IDrawingDoc)copy);
                        Check(stepped && layout.Side!=null && layout.Iso!=null &&
                            originalViews.SequenceEqual(layout.Positions()) && preview.Count==expected+1 &&
                            layout.Iso.GetDisplayMode2()==1 && PlateCoordinates.All(layout.Iso).Count==0 &&
                            !layout.Thickness(copy,false),"stepPreview");
                        var side=PlateCoordinates.All(layout.Side).Single();
                        Check(Math.Abs(side.GetDimension2(0).SystemValue-.008)<1e-8,"previewThickness");
                        facts["previewIso"]="1";
                        facts["sheetCount"]=preview.Count.ToString();
                        facts["sideThicknessMm"]="8";
                        facts["isoDimensions"]="0";
                        facts["positions"]="preserved";
                        CheckStepNotes(copy,v,withNotes,false);
                        if(control=="steppending"){
                            // Simulate saving and closing the test preview outside the
                            // menu. Leave the add-in state pending until disconnect.
                            var retained=Temps().Single();
                            Check(copy.GetPathName()==retained && ReferenceEquals(app.IActiveDoc2,copy),"pendingOwner");
                            int saveErrors=0,saveWarnings=0;
                            Check(copy.Save3(1,ref saveErrors,ref saveWarnings) && saveErrors==0 &&
                                saveWarnings==0 && !copy.GetSaveFlag(),"pendingSave");
                            app.CloseDoc(copy.GetTitle());
                            Check(app.GetOpenDocumentByName(retained)==null && File.Exists(retained) &&
                                !Directory.Exists(output) && !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),
                                "pendingClosed");
                            Check(!original.GetSaveFlag() && (fromPart || Signature(view)==signature) &&
                                ReadDrawing().SequenceEqual(before),"pendingOriginal");
                            facts["closedDraft"]="retained";
                            facts["draftSource"]="unchanged";
                            facts["delivery"]="absent";
                            return;
                        }
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output) && !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),
                            "previewNoDelivery");
                        facts["draftDiscard"]="clean";
                        facts["draftSource"]="unchanged";
                        facts["delivery"]="absent";
                        return;
                    }
                    if(step==0){
                        var temp=copy.GetPathName();
                        int errors=0,warnings=0;
                        app.ActivateDoc3(original.GetTitle(),false,0,ref errors);
                        Check(app.IActiveDoc2.GetPathName()==source,"switchSource");
                        Run("暂不处理");WaitDone();
                        Check(app.IActiveDoc2.GetPathName()==source && File.Exists(temp) && !Directory.Exists(output),"guardSwitch");
                        facts["switched"]="protected";
                        app.ActivateDoc3(copy.GetTitle(),false,0,ref errors);
                        Check(app.IActiveDoc2.GetPathName()==temp && Signature(v)==final,"switchBack");
                        Check(copy.Save3(1,ref errors,ref warnings) && errors==0 && warnings==0,"manualSave");
                        app.CloseDoc(copy.GetTitle());
                        var saved=File.ReadAllBytes(temp);
                        app.ActivateDoc3(original.GetTitle(),false,0,ref errors);
                        Run("知道了");WaitDone();
                        Check(File.ReadAllBytes(temp).SequenceEqual(saved) && !Directory.Exists(output),"manualClose");
                        facts["closedDraft"]="retained";
                        File.Move(temp,Path.Combine(folder,"retained.SLDDRW"));
                        Original();
                        continue;
                    }
                    if(expectH21 && step==2){
                        expectDelivery=false;
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();
                        Check(!Directory.Exists(output) && Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Length==0,"noCoordinateDelivery");
                        facts["draftSource"]="unchanged";
                        facts["delivery"]="absent";
                        return;
                    }
                    if(step==1){
                        Run("删除临时副本");Click("确认删除");WaitDone();
                        Original();Check(!Directory.Exists(output),"cancelNoFiles");
                        facts["draftDiscard"]="clean";
                        continue;
                    }
                }
                Directory.CreateDirectory(output);
                var sentinel=Path.Combine(output,"demo-复核.pdf");
                File.WriteAllText(sentinel,"keep");
                Run(PlatePrompts.Save);Click("返回");WaitDone();
                Check(File.ReadAllText(sentinel)=="keep" && Directory.GetFiles(output).Length==1,"noOverwrite");
                facts["existingOutput"]="protected";
                File.Delete(sentinel);Directory.Delete(output);
                try{
                    Run(PlatePrompts.Save);WaitDone();
                }catch{
                    // Retain the failed test drawing on disk, close only a clean,
                    // isolated fixture after a known export failure.
                    if(facts.TryGetValue("reason",out var reason) && reason.Contains("PDF result=") &&
                       Temps().Length==1 && app.GetDocumentCount()==2 &&
                       app.IActiveDoc2.GetPathName()==Temps()[0] && !app.IActiveDoc2.GetSaveFlag() &&
                       original.GetPathName()==source && !original.GetSaveFlag() && ReadDrawing().SequenceEqual(before)){
                        app.CloseDoc(app.IActiveDoc2.GetTitle());
                        facts["failedPreview"]="retained";
                    }
                    throw;
                }
                Original();
                var delivered=Path.Combine(output,"demo-复核.SLDDRW");
                Check(Directory.GetFiles(output).Length==2 && File.Exists(delivered) &&
                    new FileInfo(Path.Combine(output,"demo-复核.pdf")).Length>0,"draftOutput");
                int err=0,warn=0;
                var reopened=app.OpenDoc6(delivered,3,1,"",ref err,ref warn);
                Check(reopened!=null && err==0 && warn==0 && reopened.GetPathName()==delivered,"reopenDraft");
                try {
                    var proxies=ReadDelivery(reopened,originalViews,originalNames,multiple,slot,stepped,withNotes,factor,fromPart,precise,expected);
                    if(precise)PrecisionTrial(reopened);
                    if(control=="frompart"){
                        var data=new Profiles.ProfileStore(Probe.ProfilePath()).Load(null);
                        var p=data.profiles.Single(a=>a.name==data.Default);
                        Check(p.name=="Title-Test" && p.fields.Count==2,"mappedProfile");
                        string cfg=original.ConfigurationManager.ActiveConfiguration.Name;
                        Profiles.TitleFields.Bind(reopened,original,cfg,p,false);
                        facts["titleReopened"]="linked";
                        var wrong=p.Copy("Rejected");
                        wrong.fields[0].property="MissingPlateProperty";
                        bool rejected=false;
                        try{Profiles.TitleFields.Bind(reopened,original,cfg,wrong,false);}
                        catch(InvalidDataException e){rejected=e.Message.Contains("MissingPlateProperty");}
                        Check(rejected,"missingTitleProperty");
                        facts["titleMissing"]="rejected";
                    }
                    if(stepped)CheckReleased("liveReopenProxies",proxies);
                }finally{app.CloseDoc(reopened.GetTitle());}
                Original();
                facts["draftPair"]="saved";
                facts["draftSource"]="unchanged";
            }
        }
        void CapturePlateIssue(IntPtr dialog,string plateId){
            // Read only the product's reason codes. Never persist the dialog
            // contents, file paths or model metadata in the controller log.
            EnumChildWindows(dialog,(child,state)=>{
                var buffer=new System.Text.StringBuilder(4096);
                if(!IsWindowVisible(child) || SendMessageTimeout(child,13,new IntPtr(buffer.Capacity),
                    buffer,2,500,out var length)==IntPtr.Zero)return true;
                var msg=buffer.ToString();
                if((InstalledChannelSite(plateId) || FinishMode("eng"+plateId+"part")) &&
                   facts.TryGetValue(plateId+"SavePrompt",out var confirmed) && confirmed=="verified"){
                    var reason=SaveIssueTrial.Classify(msg);
                    if(reason!=null){
                        string key=plateId+"SaveIssue";
                        facts[key]=facts.TryGetValue(key,out var prior) && reason!=prior?"ambiguous":reason;
                    }
                }
                if(plateId=="bm02" && facts.TryGetValue("bm02SavePrompt",out var savePrompt) &&
                   savePrompt=="verified" && facts.TryGetValue("bm02Bound",out var design) && design=="tap-compound-2"){
                    var issue=SaveIssueTrial.Classify(msg);
                    if(issue!=null){
                        if(facts.TryGetValue("bm02SaveIssue",out var first) && first!=issue)issue="ambiguous";
                        facts["bm02SaveIssue"]=issue;
                    }
                }
                int start=msg.IndexOf("无法交付",StringComparison.Ordinal);
                var codes=System.Text.RegularExpressions.Regex.Matches(start<0?msg:msg.Substring(start),
                    @"(?m)^([A-Z][0-9]{2,3}) ").Cast<System.Text.RegularExpressions.Match>()
                    .Select(m=>m.Groups[1].Value).Distinct().ToArray();
                if(codes.Length==0)return true;
                facts[plateId+"Blockers"]=string.Join("/",codes);
                if(plateId=="notch" && codes.Contains("G56")){
                    foreach(var mode in new[]{"沿线","偏移"}){
                        var match=System.Text.RegularExpressions.Regex.Match(msg,
                            @"(?m)^槽宽初排（"+mode+@"）读回 ([0-9]{1,2})，方向不符 ([0-9]{1,2})，过近 ([0-9]{1,2})，同向最大净距 ([0-9]{1,3}\.[0-9]{3}) mm\r?$");
                        if(match.Success)facts[mode=="沿线"?"notchInline":"notchOffset"]=
                            string.Join("/",Enumerable.Range(1,4).Select(i=>match.Groups[i].Value));
                        if(!match.Success)continue;
                        const string point=@"\((-?[0-9]{1,4}\.[0-9]{3},-?[0-9]{1,4}\.[0-9]{3})\)";
                        var sample=System.Text.RegularExpressions.Regex.Match(msg.Substring(match.Index+match.Length),
                            @"\A\n首个移位（纸面 mm）目标 "+point+"，实读 "+point+
                            @"\r?\n文字框 "+point+" 至 "+point+@"\r?\n最近线段 "+point+" 至 "+point+@"(?=\r?\n|\z)");
                        if(sample.Success)facts[mode=="沿线"?"notchInlineSample":"notchOffsetSample"]=
                            string.Join("/",Enumerable.Range(1,6).Select(i=>sample.Groups[i].Value));
                    }
                }
                if(plateId=="arcslot" && codes.Contains("S25")){
                    foreach(var line in msg.Split('\n')){
                        var reason=ArcSlotIssueTrial.Reason(line.TrimEnd('\r'));
                        if(reason==null)continue;
                        facts["arcslotRejection"]=facts.TryGetValue("arcslotRejection",out var known) && known!=reason?
                            "ambiguous":reason;
                    }
                }
                if(plateId=="bm02" && codes.Contains("B18")){
                    var site=System.Text.RegularExpressions.Regex.Match(msg,@"(?m)^B18 X=(35|90) Y=30 组合孔排版未通过");
                    if(site.Success){
                        facts["bm02RejectedSite"]=site.Groups[1].Value=="35"?"T01":"T02";
                        var counts=CompoundPlacement.Reasons.Select((name,i)=>{
                            var m=System.Text.RegularExpressions.Regex.Match(msg,name+@"\(([1-9][0-9]?)\)");
                            return m.Success?((Layout.CalloutPlacement.Obstacle)i).ToString()+"-"+m.Groups[1].Value:null;
                        }).Where(x=>x!=null);
                        facts["bm02Rejection"]=String.Join("/",counts);
                        var split=System.Text.RegularExpressions.Regex.Match(msg,@"邻孔\(([0-9]{1,2})\) 下跨\(([0-9]{1,2})\) 调整箭头\(([01])\)");
                        if(split.Success)facts["bm02Rejection"]+="/neighbor-"+split.Groups[1].Value+
                            "/below-"+split.Groups[2].Value+"/aim-"+split.Groups[3].Value;
                        var placement=System.Text.RegularExpressions.Regex.Match(msg,
                            @"定位\(([0-4]/[0-9]/[0-9]/[0-9]{1,2}/-?[0-9]{1,6}(?:,-?[0-9]{1,6}){0,3}/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?/-?[0-9]{1,6})\)");
                        if(placement.Success)facts["bm02Rejection"]+="/tip-"+placement.Groups[1].Value;
                        var rebuilt=System.Text.RegularExpressions.Regex.Match(msg,
                            @"回读\(([0-2]/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?/-?[0-9]{1,6}(?:,-?[0-9]{1,6})?)\)");
                        if(rebuilt.Success)facts["bm02Rejection"]+="/refresh-"+rebuilt.Groups[1].Value;
                    }
                }
                if(plateId=="bm02" && codes.Contains("H53")){
                    var site=System.Text.RegularExpressions.Regex.Match(msg,@"(?m)^H53 X=(35|90) Y=30 ");
                    if(site.Success)facts["bm02RejectedSite"]=site.Groups[1].Value=="35"?"T01":"T02";
                    var reasons=new[]{"关联缺失","未关联整圆","重复引用","合注缺失或重复","外圆引用不唯一","有未核实的隐藏孔注","孔壁不唯一","孔壁没有所属特征","下段没有对应向导","切除特征不匹配","切除尺寸不唯一","切除深度或角度不匹配","引线未指向外圆","源尺寸被改写","保护沉孔前后缀不匹配","尺寸引用已改变","显示值与模型引用不符","加工面或旋向未核实","找不到唯一圆边","无法选择圆边","无法生成源尺寸","入口定义未核实","下段向导定义未核实","无法选择引线圆边","无法合并原生引用","引线缺少外圆目标","引线所选圆边与入口不符","引线所选视图不符","无法核实合注字高","合注不可见","合注引线数量不符","合注尺寸格式不符","合注引线样式未设置","合注未能绑定外圆","合注无法选中","合注无法增选外圆","合注没有选中外圆","合注无法定位",
                        "水平线与引线未相接","水平线未分隔上下两行","合注组标识不唯一","合注成组选择失败","上下行未同步移动","下行未绑定主视图","下行创建失败","下行有独立引线","下行范围无效","水平线短于下行","下行无法定位","旧合注缺少分隔线","合注移动选择失败","合注上行未到位","合注上行未复位","合注下行未复位"};
                    int reason=Array.FindIndex(reasons,r=>msg.Contains("组合螺纹孔"+r+"，"));
                    facts["bm02Rejection"]="pair-check-"+(reason+1);
                    if(reason+1==40){
                        var offsets=System.Text.RegularExpressions.Regex.Match(msg,@"行距\((-?[0-9]{1,6}(?:,-?[0-9]{1,6}){8})\)");
                        if(offsets.Success)facts["bm02Rejection"]+="/rows-"+offsets.Groups[1].Value;
                    }
                }
                // Older products also use H49 for design binding. Distinguish that
                // path from the two known compound entry sites after binding.
                if(plateId=="bm02" && facts.TryGetValue("bm02Bound",out var bound) &&
                   bound=="tap-compound-2" && (codes.Contains("H49") || codes.Contains("H50") || codes.Contains("H51"))){
                    var mouth=System.Text.RegularExpressions.Regex.Match(msg,
                        @"(?m)^H(49|50) X=(35|90) Y=30 (孔口标注未关联下段螺纹|无法核实同一孔注的入口尺寸和螺纹关联)");
                    if(mouth.Success){
                        facts["bm02RejectedSite"]=mouth.Groups[2].Value=="35"?"T01":"T02";
                        facts["bm02Rejection"]=mouth.Groups[1].Value=="49"?"mouth-no-thread-row":"mouth-unverified-pair";
                    }else if(codes.Contains("H51") || msg.Contains("H49 螺纹孔入口设计与下段孔壁不一致。"))
                        facts["bm02Rejection"]="entry-design";
                }
                if(plateId=="bm02" && codes.Contains("H10")){
                    var site=System.Text.RegularExpressions.Regex.Match(msg,
                        @"H10 实际孔注为 ((?:[0-9]+X)?Ø[0-9.]+贯穿|格式不符)，请核对直径 (5|6[.]8) mm");
                    if(site.Success)facts["bm02Mismatch"]=site.Groups[1].Value+"/"+site.Groups[2].Value;
                }
                if(plateId=="h13" && codes.Contains("B18")){
                    // Persist only a known synthetic site ID, never dialog text.
                    var site=System.Text.RegularExpressions.Regex.Match(msg,
                        @"B18 [^\r\n]* X=(15|45|75|105) Y=(15|45|75) mm");
                    if(site.Success){
                        int column=(int.Parse(site.Groups[1].Value)-15)/30;
                        int row=(75-int.Parse(site.Groups[2].Value))/30;
                        facts[plateId+"BlockedSite"]="H"+(1+4*row+column).ToString("00");
                    }
                }
                return false;
            },IntPtr.Zero);
        }

        string[] InspectH13(IModelDoc2 document,IModelDoc2 part,bool delivered){
            var drawing13=(IDrawingDoc)document;
            // The installed default file and the engineer's saved selection
            // have different identities. Read the actual sheet twice, including
            // after reopening the delivery, without editing its format.
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles),
                "SWPlateAssistant","templates.json");
            var store=new Profiles.ProfileStore(Probe.ProfilePath());
            var set=store.Load(seed);
            var requested=set.profiles.Single(p=>p.name==set.Default);
            var sheet=(ISheet)drawing13.GetCurrentSheet();
            var actual=sheet.GetTemplateName();
            Check((store.UsingSeed || requested.fourCorners && !String.IsNullOrEmpty(requested.formatSha256)) &&
                Probe.MatchZones(drawing13,requested)!=null &&
                String.Equals(actual,Profiles.DrawingProfile.Resolve(requested.format,true),StringComparison.OrdinalIgnoreCase),
                "h13SheetFormat");
            void Record(string key,string value){
                string name="h13Template_"+key;
                if(delivered)Check(facts.TryGetValue(name,out string previous) && previous==value,"h13FormatChanged");
                else facts[name]=value;
            }
            Record("source",store.UsingSeed?"factory":"configured");
            Record("config",Profiles.DrawingProfile.FormatDigest(store.UsingSeed?seed:Probe.ProfilePath()));
            Record("format",Profiles.DrawingProfile.FormatDigest(actual));
            Record("drawing",Profiles.DrawingProfile.FormatDigest(Profiles.DrawingProfile.Resolve(requested.drawing,false)));
            var views13=new PlateViews(drawing13);
            Check(views13.All.Count==3 && views13.Side!=null && views13.Back==null &&
                views13.Iso!=null && views13.All.All(v=>v.ReferencedConfiguration=="Plate" &&
                ReferenceEquals(v.ReferencedDocument,part)),"h13Views");
            var front13=new ViewEnvelope(views13.Main);
            var side13=new ViewEnvelope(views13.Side);
            var iso13=new ViewEnvelope(views13.Iso);
            string Bounds13(ViewEnvelope frame13)=>FormattableString.Invariant(
                $"{frame13.Left:0.##},{frame13.Bottom:0.##},{frame13.Right:0.##},{frame13.Top:0.##}");
            facts["h13ViewBoxesMm"]=string.Join("/",Bounds13(front13),Bounds13(side13),Bounds13(iso13));
            Check(side13.Left>front13.Right && Math.Abs(front13.Top-side13.Top)<.1 &&
                Math.Abs(front13.Bottom-side13.Bottom)<.1 && iso13.Top<side13.Bottom &&
                iso13.Left>210 && iso13.Top<148.5 && iso13.Left<side13.Right &&
                iso13.Right>side13.Left,"h13RightColumn");
            var mounted=BoreReader.Read(views13.Main);
            var stamp=ModelHoleSchedule.Bind(views13.Main,mounted);
            Check(mounted.Length==12 && stamp!=null,"h13Rebind");
            if(delivered)ModelHoleSchedule.SealCopy(document,stamp,false);
            ModelHoleSchedule.CheckThreadViews(views13,mounted);
            var rows13=ModelHoleSchedule.CheckThreeViews(views13,mounted,stamp);
            facts["h13Segments"]=String.Join("/",rows13.OrderBy(r=>r.Id,StringComparer.Ordinal).Select(r=>
                FormattableString.Invariant($"{r.Id},{r.Segments.Length},{(r.Through?"T":"B")},{r.Remaining:0.######}")));
            facts["h13Bound"]="12";
            facts["h13Views"]="3";
            double paperW=0,paperH=0;
            ((ISheet)drawing13.GetCurrentSheet()).GetSize(ref paperW,ref paperH);
            Check(drawing13.GetSheetCount()==1 && Math.Abs(paperW-.420)<1e-6 &&
                Math.Abs(paperH-.297)<1e-6,"h13Sheet");
            facts["h13SheetMm"]="420x297";
            facts["h13HiddenViews"]=string.Join("/",new[]{views13.Main,views13.Side,views13.Iso}
                .Select(item13=>item13.GetDisplayMode2()==(int)SolidWorks.Interop.swconst.swDisplayMode_e.swHIDDEN_GREYED?"visible":"removed"));
            string Axis13(int axis13,double[] expected13){
                var axisRows=PlateCoordinates.Axis(views13.Main,axis13);
                var numbers=axisRows.Select(d13=>BoreGeometry.Mm(d13.GetDimension2(0).SystemValue)).ToArray();
                Check(numbers.SequenceEqual(expected13) && axisRows.All(d13=>{
                    var p13=DisplayReader.Read(d13).Text.Single().RawPosition;
                    return !d13.GetOverride() && (axis13==0?p13[1]*1000<front13.Bottom:p13[0]*1000>front13.Right);
                }),"h13Axis"+axis13);
                return String.Join(",",numbers);
            }
            facts["h13X"]=Axis13(0,new[]{0d,15,45,75,105,120});
            facts["h13Y"]=Axis13(1,new[]{0d,15,45,75,90});
            var threadSites=new System.Collections.Generic.List<string>();
            facts["h13CalloutRims"]=string.Join("/",PlateCoordinates.All(views13.Main)
                .Where(d13=>d13.IsHoleCallout()).Select(d13=>{
                    var edges13=(object[])((IAnnotation)d13.GetAnnotation()).GetAttachedEntities3();
                    var edge13=(IEdge)edges13.Single();
                    var circle13=(double[])((ICurve)edge13.GetCurve()).CircleParams;
                    double x13=BoreGeometry.Mm(circle13[0]);
                    if(BoreGeometry.Mm(circle13[1])==15 && (x13==45 || x13==75)){
                        var site=x13==45?"H10":"H11";
                        var shot=DisplayReader.Read(d13);
                        var tap=shot.Text.Where(t=>t.Text.Contains("M10")).ToArray();
                        var pilot=shot.Text.Where(t=>t.Text.Contains("底孔")).ToArray();
                        Check(shot.Issues.Count==0 && tap.Length==1 && (site=="H10"?
                            pilot.Length==0 && BoreNotes.Label(d13)=="M10":
                            pilot.Length==1 && tap[0].RawPosition[1]>pilot[0].RawPosition[1] &&
                            !tap[0].Text.Contains("1.5") && !tap[0].Text.Contains("6H")),site+"ThreadDisplay");
                        threadSites.Add(site);
                    }
                    return FormattableString.Invariant($"{circle13[0]*1000:0.###},{circle13[1]*1000:0.###},{circle13[6]*2000:0.###}");
                }).OrderBy(rim13=>rim13,StringComparer.Ordinal));
            string threadOrder=string.Join("/",threadSites.OrderBy(id=>id,StringComparer.Ordinal));
            Check(threadOrder=="H10/H11","h13ThreadSites");
            facts[delivered?"h13ReopenedThreadFirst":"h13ThreadFirst"]=threadOrder;
            facts["h13Dimensions"]=string.Join("/",views13.All.Select(v13=>PlateCoordinates.All(v13).Count()));
            Check(facts["h13HiddenViews"]=="visible/visible/visible" &&
                !views13.Thickness(document,false) && PlateCoordinates.All(views13.Iso).Count==0,"h13Display");
            BoreNotes.Verify(views13.Main,true,scheduled:mounted);
            Check(facts["h13Dimensions"]=="23/1/0" &&
                PlateCoordinates.All(views13.Main).Count(d=>d.IsHoleCallout())==12,"h13SingleCallouts");
            return views13.Positions().Concat(new[]{stamp,facts["h13CalloutRims"],facts["h13Dimensions"]})
                .Concat(views13.All.Select(v=>Signature(v).Replace("@"+Path.GetFileName(document.GetPathName())+" ","@drawing ")))
                .ToArray();
        }

        void CheckReleased(string field,WeakReference[] proxies){
            CadSession.DrainController();
            facts[field]=proxies.Count(p=>p.IsAlive).ToString();
            Check(proxies.Length==4 && facts[field]=="0",field);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference[] ReadDelivery(IModelDoc2 reopened,string[] originalViews,string originalNames,
                                     bool multiple,bool slot,bool stepped,bool withNotes,double factor,bool fromPart,bool precise,int expected){
            IDisplayDimension side=null;
            var layout=new PlateViews((IDrawingDoc)reopened);
            var read=layout.Main;
            if(multiple){
                Check(layout.All.Count==3 && layout.Side!=null && layout.Iso!=null &&
                    originalViews.SequenceEqual(layout.Positions()),"viewPositions");
                var thickness=side=PlateCoordinates.All(layout.Side).Single();
                if(fromPart){
                    Profiles.DimensionStyle.Verify(reopened,4,precise?3:2,precise?"宋体":null);
                    var fragments=PlateCoordinates.All(read).Concat(new[]{thickness}).Select(d=>DisplayReader.Read(d)).ToList();
                    var heights=fragments.SelectMany(s=>s.Text).Select(f=>f.RawHeight*1000).ToList();
                    facts["styleHeights"]=string.Join(",",heights.Select(x=>Math.Round(x,4)).Distinct());
                    Check(fragments.Count==expected+1 && fragments.All(s=>s.Text.Count>0 && s.Issues.Count==0) &&
                        heights.All(x=>Math.Abs(x-4)<.001),"styleDisplay");
                    facts["styleDimensions"]=fragments.Count.ToString();
                }
                Check(Math.Abs(thickness.GetDimension2(0).SystemValue-(precise?.008125:.008*factor))<1e-8 &&
                    !((IAnnotation)thickness.GetAnnotation()).IsDangling(),"plateThickness");
                Check(!layout.Thickness(reopened,true) && PlateCoordinates.All(layout.Side).Count==1,"thicknessRerun");
                Check(PlateCoordinates.All(layout.Iso).Count==0,"isoClean");
                facts["sideThicknessMm"]=precise?"8.125":(8*factor).ToString();
                facts["isoDimensions"]="0";
                facts["isoReopened"]=layout.Iso.GetDisplayMode2().ToString();
                Check(facts["isoReopened"]=="1","isoHidden");
                facts["positions"]="preserved";
                facts["sheetCount"]=SheetReview.Read((IDrawingDoc)reopened).Count.ToString();
            }
            Check(Signature(read).Replace("@demo-复核.SLDDRW ","@demo.SLDDRW ")==originalNames && SheetReview.Read((IDrawingDoc)reopened).Findings.Count==0,"draftRoundTrip");
            if(slot)VerifySlot(reopened,read,withNotes);
            else if(stepped){
                CheckStepNotes(reopened,read);
            }else if(withNotes){
                var group=new ThroughHoles(read,Holes(Visible(read)));
                var savedSignature=Signature(read);
                bool dirty=reopened.GetSaveFlag();
                group.Verify(true);
                Check(group.Fill(reopened,(double[])read.GetOutline(),fromPart && facts["sheetMm"]=="210x297"?.210:.420,.297,.75)==0 && Signature(read)==savedSignature && reopened.GetSaveFlag()==dirty,"rerunNotes");
                facts["notesRerun"]="unchanged";
            }
            facts["draftReopen"]=PlateCoordinates.All(read).Count.ToString();
            return stepped ? ViewProxies(layout,side) : null;
        }

        static WeakReference[] ViewProxies(PlateViews layout,IDisplayDimension side){
            return new object[]{layout.Main,layout.Side,layout.Iso,side}.Select(o=>new WeakReference(o)).ToArray();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference[] InspectBeforeClose(string temp,string signature,string[] positions,Action<string> run,Action wait,bool repeat,out string savedNames){
            var copy=app.IActiveDoc2;
            Check(copy.GetPathName()==temp,"isolatedPreview");
            var v=new PlateViews((IDrawingDoc)copy).Main;
            var final=Signature(v);
            var originalNames=savedNames=final.Replace("@"+Path.GetFileName(temp)+" ","@demo.SLDDRW ");
            Check(PlateCoordinates.All(v).Count==16 && signature.Split('|').All(s=>originalNames.Split('|').Contains(s)),"draftProtection");
            facts["draftDimensions"]="16";
            var preview=SheetReview.Read((IDrawingDoc)copy);
            if(preview.Findings.Count>0){
                facts["conflicts"]=string.Join("|",preview.Findings.Take(3));
                return null;
            }
            Check(preview.Count==17,"previewCount");
            run("继续调整");wait();
            Check(Signature(v)==final,"noEarlyPair");
            var layout=new PlateViews((IDrawingDoc)copy);
            Check(layout.Side!=null && layout.Iso!=null && positions.SequenceEqual(layout.Positions()) &&
                layout.Iso.GetDisplayMode2()==1 && PlateCoordinates.All(layout.Iso).Count==0 &&
                !layout.Thickness(copy,false),"stepPreview");
            var side=PlateCoordinates.All(layout.Side).Single();
            Check(Math.Abs(side.GetDimension2(0).SystemValue-.008)<1e-8,"previewThickness");
            facts["previewIso"]="1";
            facts["sheetCount"]=preview.Count.ToString();
            facts["sideThicknessMm"]="8";
            facts["isoDimensions"]="0";
            facts["positions"]="preserved";
            CheckStepNotes(copy,v,true,repeat);
            return new object[]{copy,v,layout.Side,layout.Iso,side}.Select(o=>new WeakReference(o)).ToArray();
        }
        void CheckStepNotes(IModelDoc2 reopened,IView read,bool withNotes=true,bool repeat=true){
            PlateViews.CheckRearEdges(read);
            facts["rearHidden"]=read.GetDisplayMode2().ToString();
            var notes=PlateCoordinates.All(read).Where(d=>d.IsHoleCallout()).ToArray();
            if(withNotes)BoreNotes.Verify(read);
            Check(notes.Length==(withNotes?6:1),"notesCount");
            for(int j=0;j<notes.Length;j++)
                facts["note"+j]=BoreNotes.Label(notes[j]).Replace("反面","REAR").Replace("贯穿","THRU");
            if(withNotes && !repeat)facts["notesRerun"]="skipped";
            if(withNotes && repeat){
                var savedSignature=Signature(read);
                var dirty=reopened.GetSaveFlag();
                Check(BoreNotes.Fill(reopened,read,(double[])read.GetOutline(),.420,.297,.75)==0 &&
                    dirty==reopened.GetSaveFlag() && savedSignature==Signature(read),"steppedRepeat");
                facts["notesRerun"]="unchanged";
            }
            foreach(int k in new[]{0,1}){
                var values=PlateCoordinates.Axis(read,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3));
                facts["axis"+k]=String.Join(",",values);
            }
            Check(facts["axis0"]=="0,13,30,50,67" && facts["axis1"]=="0,12,38,50","steppedAxes");
        }
    }
}
