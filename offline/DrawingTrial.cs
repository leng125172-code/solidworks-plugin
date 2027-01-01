using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline {
    [ComVisible(false)]
    public sealed partial class DrawingTrial {
        readonly ISldWorks app;
        readonly string templates=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.CommonApplicationData),"SOLIDWORKS","SOLIDWORKS 2021","templates");
        readonly Dictionary<string,string> facts=new Dictionary<string,string>();
        public DrawingTrial(ISldWorks sw) { app=sw; }
        string h13Trace;
        static Bm02Kind Bm02Mode(string mode){
            switch(mode){
                case "engbm02part":case "engbm02drawing":return Bm02Kind.Plain;
                case "engbm02tappart":case "engbm02tapdrawing":return Bm02Kind.Tapped;
                case "engbm02compoundpart":case "engbm02compounddrawing":case "engbm02pdferrordrawing":return Bm02Kind.Compound;
                case "engbm02thinpart":case "engbm02thindrawing":return Bm02Kind.Thin;
                case "engbm02depthpart":case "engbm02depthdrawing":return Bm02Kind.Depth;
                case "engbm02finepart":case "engbm02finedrawing":return Bm02Kind.Fine;
                case "engbm02lhpart":case "engbm02lhdrawing":return Bm02Kind.LeftHand;
                case "engbm02conflict":case "engbm02conflictdrawing":return Bm02Kind.Conflict;
                case "engbm02suppressedpart":case "engbm02suppresseddrawing":return Bm02Kind.Suppressed;
                default:return Bm02Kind.None;
            }
        }
        static int SingleBoreIndex(string mode){
            switch(mode){
                case "engh07part":case "engh07drawing":return 7;
                case "engh08part":case "engh08drawing":return 8;
                case "engh12part":case "engh12drawing":return 12;
                default:return 0;
            }
        }
        void Check(bool ok,string stage) {
            facts["stage"]=stage;
            if(h13Trace!=null)File.AppendAllText(h13Trace,DateTime.UtcNow.ToString("O")+" "+stage+" "+ok+"\r\n");
            if(!ok) throw new InvalidOperationException(stage);
        }
        void Save(IModelDoc2 doc,string path) {
            int errors=0,warnings=0;
            bool ok=doc.Extension.SaveAs(path,0,1,null,ref errors,ref warnings);
            Check(ok && errors==0 && File.Exists(path),"save"+Path.GetExtension(path));
        }
        static IEnumerable<IView> Views(IDrawingDoc drawing) {
            var sheet=(IView)drawing.GetFirstView();
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView()) yield return v;
        }
        void ConfigureNewIso(IView iso){
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline","templates.json");
            var data=new Profiles.ProfileStore(Probe.ProfilePath()).Load(seed);
            var profile=data.profiles.Single(p=>p.name==data.Default);
            Check(profile.isoHiddenLines,"isoDefault");
            Layout.PlateViews.SetIsoLines(iso,profile.isoHiddenLines);
            facts["isoInitial"]=iso.GetDisplayMode2().ToString();
        }
        int[] product;
        bool missingTrial,blockTrial,spaceTrial,xSpace;
        public Dictionary<string,string> Run(string drawing,string format,double widthMm,double heightMm,string mode) {
            if(mode=="h13part")throw new InvalidDataException("Retired preview-only entry point");
            bool gapTrial=mode=="coordgap" || mode=="engcoordgap";
            if(mode=="coordgap")mode="holes";
            bool repeat=mode=="engrepeat";
            bool installedHoles=mode=="engholes";
            bool h13Drawing=mode=="engh13drawing";
            bool h13Menu=mode=="engh13part" || h13Drawing;
            int singleIndex=SingleBoreIndex(mode);
            bool singleBore=singleIndex!=0,arcSlot=ArcSlotMode(mode),notch=NotchMode(mode),r3=R3Mode(mode),finish=FinishMode(mode);
            bool channel=InstalledChannelId(mode)!=null;
            var bm02Kind=Bm02Mode(mode);
            bool bm02=bm02Kind!=Bm02Kind.None;
            bool bm02Conflict=bm02Kind==Bm02Kind.Conflict;
            bool seededDrawing=(singleBore || arcSlot || notch || r3 || finish || channel || bm02) && mode.EndsWith("drawing",StringComparison.Ordinal);
            string plateId=channel?InstalledChannelId(mode):finish?FinishId(mode):r3?R3Id(mode):notch?"notch":arcSlot?"arcslot":bm02?"bm02":singleBore?mode.Substring(3,3):"h13";
            bool installed=mode=="engassembly" || singleBore || arcSlot || notch || r3 || finish || channel || bm02 || h13Menu || mode=="engh13change" || repeat || mode=="engcoordgap" || mode=="engtitlesave" || mode=="engtitleload" || mode=="engbundle" || mode=="engsave" || mode=="engload" || mode=="engtemplate" || mode=="engmenu" || mode=="engholes" || mode=="engxspace" || mode=="engspace" || mode=="engmissingdim" || mode=="engblock" || mode=="engreview" || mode=="engstepped" || mode=="engpanel" || mode=="engpartpanel" || mode=="engclose" || mode=="engslots";
            if(installed){
                product=((string)CadSession.ReadCommandInfo(app,"CommandIds")).Split(',').Select(int.Parse).ToArray();
                Check(product.Length==3 && product.Distinct().Count()==3 && product.All(n=>n>0 && n<=65535),"installedIds");
                facts["commandIds"]=string.Join(",",product);
                if(mode=="engtitlesave" || mode=="engtitleload")mode=mode.Substring(3);
                if(mode=="engmissingdim"){mode="missingdim";facts["entryPoint"]="SLDDRW";}
                blockTrial=mode=="engblock";
                xSpace=mode=="engxspace";
                spaceTrial=xSpace || mode=="engspace";
                if(blockTrial || spaceTrial)mode="engclose";
                if(mode=="engclose"){mode="closeslot";facts["entryPoint"]="SLDDRW";}
                if(mode=="engreview"){mode="review";facts["entryPoint"]="SLDDRW";}
                if(mode=="engstepped"){mode="stepped";facts["entryPoint"]="SLDDRW";}
                if(mode=="engpanel"){mode="panel";facts["entryPoint"]="SLDDRW";}
                if(mode=="engpartpanel")mode="partpanel";
                if(repeat || gapTrial || mode=="engholes")mode="holes";
                if(mode=="engslots")mode="partslots";
                if(mode=="engload")mode="a4part";
            }
            var folder=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline","fixtures",Guid.NewGuid().ToString("N"));
            if(mode=="titlesave" || mode=="titleload"){
                if(!Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var isolatedId))
                    throw new InvalidDataException("Missing isolated title fixture");
                folder=Path.Combine(Path.GetDirectoryName(folder),isolatedId.ToString("N"));
                if(Directory.Exists(folder)!=(mode=="titleload"))throw new InvalidDataException("Wrong title fixture state");
            }
            Directory.CreateDirectory(folder);
            bool partWindow=mode=="partpanel" || mode=="partwindow",partSlots=mode=="partslots";
            missingTrial=mode=="missingdim";
            closeSlot=missingTrial || mode=="closeslot" || mode=="slotguard";
            tripleSlot=closeSlot || mode=="tripleslot";
            parallelSlot=tripleSlot || mode=="parallelslot";
            offsetSlot=parallelSlot || mode=="offsetslot";
            bool dual=offsetSlot || partSlots || mode=="dualslot",panel=mode=="panel" || mode=="partpanel",window=partWindow || panel || mode=="window";
            bool stepMenu=mode=="stepcontrol" || mode=="stepload" || mode=="stepcancel" || mode=="stepcopy" || mode=="stepcoords" || mode=="stepdrain" || mode=="steppending" || mode=="stepnotes" || mode=="steppreview" || mode=="stepreopen" || mode=="stepped";
            bool precise=mode=="precision" || mode=="profileload";
            bool fromPart=mode=="engtemplate" || mode=="titleblock" || mode=="titlesave" || mode=="a4part" || mode=="a4auto" || partWindow || partSlots || precise || mode=="frompart" || mode=="largepart";
            double factor=mode=="largepart"?4:1;
            bool holeSheet=mode=="mixed" || mode=="draftonly" || mode=="holes" || mode=="views";
            bool dense=fromPart || mode=="review" || mode=="dense" || holeSheet;
            var partPath=Path.Combine(folder,"demo.SLDPRT");
            var drawingPath=Path.Combine(folder,"demo.SLDDRW");
            string titlePath=null;
            byte[] titleBytes=null;
            void StageTitleProfile(){
                var settings=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "SWPlateAssistant","profiles.json");
                Check(!File.Exists(settings) && !File.Exists(settings+".bak") && !File.Exists(settings+".lock") &&
                    Path.GetDirectoryName(Probe.ProfilePath())==folder,"installedTitleClean");
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                var staged=Path.Combine(folder,"installed-"+mode+".json");
                File.Copy(Probe.ProfilePath(),staged);
                titleBytes=File.ReadAllBytes(staged);
                File.Move(staged,settings);
                titlePath=settings;
                DispatchReview("取消",true);
                facts["titleProfile"]="opened-cancelled";
            }
            IModelDoc2 part=null,doc=null;
            try {
                Check(app.GetDocumentCount()==0,"empty");
                if(mode=="engassembly"){
                    AssemblyTrial(folder);
                    Check(app.GetDocumentCount()==0,"assemblyClose");
                    facts["stage"]="passed";
                    return facts;
                }
                if(mode=="engh13change"){
                    H13Change(folder);
                    facts["stage"]="passed";
                    return facts;
                }
                if(h13Menu){
                    Check(product!=null,"h13Installed");
                    facts["entryPoint"]=h13Drawing?"SLDDRW":"SLDPRT";
                    var origin=Directory.GetParent(folder).FullName;
                    var proof=File.ReadAllLines(Path.Combine(origin,"H13.source"));
                    Check(proof.Length==2 && Guid.TryParseExact(proof[0],"N",out var pinned) &&
                        pinned.ToString("N")==proof[0] && proof[1].Length==64,"h13Source");
                    string saved=Path.Combine(origin,proof[0],"demo.SLDPRT");
                    Check((File.GetAttributes(Path.GetDirectoryName(saved))&FileAttributes.ReparsePoint)==0 &&
                        (File.GetAttributes(saved)&FileAttributes.ReparsePoint)==0 && LayeredHash(saved)==proof[1],"h13SourceHash");
                    File.Copy(saved,partPath,false);
                    Check(LayeredHash(partPath)==proof[1],"h13CopyHash");
                    facts["partHash"]=proof[1];
                    int openErr=0,openWarn=0;
                    part=app.OpenDoc6(partPath,1,1,"Plate",ref openErr,ref openWarn);
                    Check(part!=null && part.GetPathName()==partPath && openErr==0 && openWarn==0 &&
                        part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && !part.GetSaveFlag() &&
                        app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,part),"h13PartOpen");
                    try{
                        if(h13Drawing){
                            PreparePlateInput(ref doc,part,drawingPath,drawing,format,"h13");
                            DraftTrial(doc,new Layout.PlateViews((IDrawingDoc)doc).Main,drawingPath,folder,true,true,control:mode);
                        }else DraftTrial(part,null,partPath,folder,true,true,control:mode);
                    }
                    finally{
                        bool intact=LayeredHash(saved)==proof[1] && LayeredHash(partPath)==proof[1] &&
                            part.GetPathName()==partPath && !part.GetSaveFlag();
                        facts["h13Source"]=intact?"unchanged":"changed";
                        if(!intact)Check(false,"h13OriginalHash");
                        if(h13Drawing && facts.TryGetValue("h13InputSha256",out string initial)){
                            bool kept=doc!=null && doc.GetPathName()==drawingPath && !doc.GetSaveFlag() &&
                                LayeredHash(drawingPath)==initial;
                            facts["h13Input"]=kept?"unchanged":"changed";
                            if(!kept)Check(false,"h13InputHash");
                        }
                    }
                    facts["stage"]="passed";
                    return facts;
                }
                if(mode=="engbundle"){BundleTrial();facts["stage"]="passed";return facts;}
                if(mode=="engsave" || (installed && mode=="a4part")){
                    var path=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                        "SWPlateAssistant","profiles.json");
                    if(mode=="engsave"){
                        Check(!File.Exists(path) && !File.Exists(path+".bak"),"noUserSettings");
                        DispatchReview("保存配置",true,true);
                    }
                    var config=new Profiles.ProfileStore(path).Load(null);
                    Check(config.Default=="GB-A4" && config.profiles.Count==2 &&
                        config.profiles.Any(p=>p.name=="GB-A3"),"installedDefault");
                    facts["savedDefault"]=config.Default;
                    if(mode=="engsave"){
                        facts["settings"]="saved";
                        facts["stage"]="passed";
                        return facts;
                    }
                    facts["settings"]="reopened";
                }
                if(mode=="engmenu"){
                    DispatchReview("取消",true);
                    Check(app.GetDocumentCount()==0,"settingsEmpty");
                    facts["settings"]="opened-cancelled";
                    facts["stage"]="passed";
                    return facts;
                }
                if(mode=="titleload"){
                    if(installed)StageTitleProfile();
                    ReopenTitles(folder,ref part,ref doc);
                    facts["stage"]="passed";return facts;
                }
                if(mode=="a4auto"){
                    Check(Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var isolatedAuto)
                        && !File.Exists(Probe.ProfilePath()) && !File.Exists(Probe.ProfilePath()+".bak"),"freshAutoPaper");
                }
                if(!installed && mode=="a4part"){
                    Check(!File.Exists(Probe.ProfilePath()),"freshA4");
                    DispatchReview("保存配置",true,true);
                    var selected=new Profiles.ProfileStore(Probe.ProfilePath()).Load(null);
                    Check(selected.Default=="GB-A4","selectA4");
                    facts["savedDefault"]=selected.Default;
                }
                if(mode=="profilesave" || mode=="profileload"){
                    Check(Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var run),"profileIsolation");
                    var path=Probe.ProfilePath();
                    if(mode=="profilesave"){
                        Check(!File.Exists(path),"freshProfile");
                        var store=new Profiles.ProfileStore(path);
                        var set=store.Load(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)),"templates.json"));
                        Check(set.profiles.Count==2 && set.Default=="GB-A3" && set.profiles[0].decimals==2,"initialProfile");
                        var custom=set.profiles[0].Copy("Restart-Test");
                        custom.font="宋体";custom.decimals=3;
                        set.profiles.Add(custom);store.Save(set);
                        DispatchReview("保存配置",true,true);
                    }
                    var saved=new Profiles.ProfileStore(path).Load(null);
                    Check(saved.Default=="Restart-Test" && saved.profiles.Count==3 &&
                        saved.profiles[2].name==saved.Default && saved.profiles[2].font=="宋体" &&
                        saved.profiles[2].decimals==3 && saved.profiles[0].decimals==2,"profileDefault");
                    facts["savedDefault"]=saved.Default;
                    if(mode=="profilesave"){facts["stage"]="passed";return facts;}
                }
                part=(IModelDoc2)app.NewDocument(Path.Combine(templates,"gb_part.prtdot"),0,0,0);
                Check(part!=null,"part");
                if(singleBore || arcSlot || notch || r3 || finish || channel || bm02){
                    Check(product!=null,plateId+"Installed");
                    facts["entryPoint"]=seededDrawing?"SLDDRW":"SLDPRT";
                    if(channel)MakeInstalledChannel(part,partPath,plateId);
                    else if(RaisedMode(mode))MakeRaised(part,partPath,mode);
                    else if(finish)MakeFinish(part,partPath,mode);
                    else if(r3)MakeR3(part,partPath,R3Rear(mode));
                    else if(notch)MakeNotch(part,partPath);
                    else if(arcSlot)MakeArcSlot(part,partPath);
                    else if(bm02)BuildBm02(part,partPath,bm02Kind);
                    else if(singleIndex==7)MakeH07(part,partPath);
                    else MakeSingleBore(part,partPath,singleIndex);
                    try{
                        if(seededDrawing){
                            PreparePlateInput(ref doc,part,drawingPath,drawing,format,plateId,bm02Conflict,Bm02Stock(bm02Kind));
                            DraftTrial(doc,new Layout.PlateViews((IDrawingDoc)doc).Main,drawingPath,folder,true,true,control:mode);
                        }else DraftTrial(part,null,partPath,folder,true,true,control:mode);
                    }
                    finally{
                        // Never call back into a CAD session with an unrecognized modal.
                        bool retained=(notch || r3 || finish || channel) && facts.ContainsKey(plateId+"Retained") || (bm02Conflict || bm02Kind==Bm02Kind.Compound) && facts.ContainsKey("bm02Retained");
                        bool closed=bm02Kind==Bm02Kind.Compound && facts.ContainsKey("bm02FailureClosed");
                        bool intact=!retained && (closed || part.GetPathName()==partPath && !part.GetSaveFlag()) &&
                            LayeredHash(partPath)==facts["partHash"];
                        facts[plateId+"Source"]=retained?"unverified":intact?"unchanged":"changed";
                        if(!retained && !intact)Check(false,plateId+"OriginalHash");
                        if(seededDrawing && facts.TryGetValue(plateId+"InputSha256",out string initial)){
                            bool kept=!retained && (closed || doc!=null && doc.GetPathName()==drawingPath && !doc.GetSaveFlag()) &&
                                LayeredHash(drawingPath)==initial;
                            facts[plateId+"Input"]=retained?"unverified":kept?"unchanged":"changed";
                            if(!retained && !kept)Check(false,plateId+"InputHash");
                        }
                    }
                    facts["stage"]="passed";
                    return facts;
                }
                if(mode=="h13"){H13(ref part,partPath);facts["stage"]="passed";return facts;}
                if(ChannelMode(mode) || GrooveMode(mode) || LayeredMode(mode)){
                    bool cross=mode.Contains("cross");
                    if(LayeredMode(mode))BuildLayered(part);
                    else if(GrooveMode(mode))BuildUndercut(part,mode.Contains("tee"));
                    else BuildChannel(part,cross);
                    Save(part,partPath);
                    if(mode.StartsWith("part")){
                        DraftTrial(part,null,partPath,folder,false,false,control:mode);
                        Check(!File.Exists(drawingPath),"channelNoDrawing");
                    }else{
                        doc=(IModelDoc2)app.NewDocument(drawing,0,0,0);
                        Check(doc!=null,"channelDrawing");
                        var main=LayeredMode(mode)?SeedLayered(doc,part,format):SeedChannel(doc,part,format,cross);
                        Save(doc,drawingPath);
                        DraftTrial(doc,main,drawingPath,folder,false,false,control:mode);
                    }
                    Check(!part.GetSaveFlag(),"channelCleanPart");
                    facts["stage"]="passed";return facts;
                }
                var plane=(IFeature)part.FirstFeature();
                while(plane!=null && plane.GetTypeName2()!="RefPlane") plane=(IFeature)plane.GetNextFeature();
                Check(plane!=null && plane.Select2(false,0),"plane");
                var sm=part.SketchManager;
                sm.InsertSketch(true);
                Check(sm.CreateCornerRectangle(-.04*factor,-.025*factor,0,.04*factor,.025*factor,0)!=null,"rect");
                if(window)SeedWindow(sm,panel);else if(dual || mode=="slots" || mode=="slotmix")SeedSlot(part,sm,dual || mode=="slotmix",dual);else if(mode=="bores" || stepMenu)SeedBores(sm);else if(dense){
                    bool add=sm.AddToDB;
                    try {
                        sm.AddToDB=true;
                        for(int i=0;i<6;i++)
                            Check(sm.CreateCircleByRadius((-.020+i*.005)*factor+(precise && i==2?.000125:0),(-.005+i*.005)*factor+(precise && i==2?.000375:0),0,.0015*factor)!=null,"row"+i);
                        if(fromPart || holeSheet)Check(sm.CreateCircleByRadius(-.020*factor,.020*factor,0,.0025*factor)!=null,"sharedCoordinates");
                    } finally { sm.AddToDB=add; }
                }else Check(sm.CreateCircleByRadius(.010,.005,0,.005)!=null,"circle");
                sm.InsertSketch(true);
                var boss=part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,(precise?.008125:.008*factor),0,false,false,false,false,0,0,false,false,false,false,true,true,true,0,0,false);
                Check(boss!=null,"extrude");
                if(mode=="bores" || stepMenu || panel)CutBores(part,panel);
                part.ClearSelection2(true);
                if(mode=="frompart" || mode=="titleblock" || mode=="titlesave" || mode=="precision"){
                    Check(Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out var isolated) &&
                        !File.Exists(Probe.ProfilePath()),"titleSandbox");
                    var store=new Profiles.ProfileStore(Probe.ProfilePath());
                    if(installed){
                        File.Copy(Path.Combine(folder+".editor","profiles.json"),Probe.ProfilePath());
                        var edited=store.Load(null);
                        Check(edited.Default=="Title-Test" && edited.profiles.Count==3 &&
                            edited.profiles.Single(p=>p.name==edited.Default).fields.Count==2,"editorMappings");
                        facts["titleOrigin"]="installed-editor";
                    }else{
                        var data=store.Load(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)),"templates.json"));
                        var profile=data.profiles.Single(a=>a.name==data.Default).Copy("Title-Test");
                        if(precise){
                            profile.name="Precision-Test";
                            profile.font="宋体";
                            profile.decimals=3;
                        }else{
                            profile.fields.Add(new Profiles.Mapping{target="图样名称",property="PlateName",cell=new Layout.TitleCell{x=361,y=29,width=48,height=18}});
                            profile.fields.Add(new Profiles.Mapping{target="图样代号",property="PlateCode",cell=new Layout.TitleCell{x=361,y=19.5,width=48,height=8}});
                        }
                        data.profiles.Add(profile);data.Default=profile.name;store.Save(data);
                    }
                    void Add(string cfg,string name,string value){
                        Check(part.Extension.get_CustomPropertyManager(cfg).Add3(name,(int)swCustomInfoType_e.swCustomInfoText,value,0)==0,"titleSeed");
                    }
                    Add("","PlateName","BASE");
                    Add("","PlateCode","PL-008");
                    Add(part.ConfigurationManager.ActiveConfiguration.Name,"PlateName",mode=="titleblock"?new string('板',30):"孔板");
                }
                if(mode=="engtemplate")
                    Check(part.Extension.get_CustomPropertyManager("").Add3("ProbeLong",(int)swCustomInfoType_e.swCustomInfoText,new string('8',48),0)==0,"longTitle");
                Save(part,partPath);
                if(fromPart){
                    Check(!File.Exists(drawingPath) && app.GetDocumentCount()==1,"onlyPart");
                    if(installed && mode=="titlesave")StageTitleProfile();
                    DraftTrial(part,null,partPath,folder,true,true,slot:partSlots || partWindow,control:mode=="titlesave"?"frompart":mode);
                    Check(!File.Exists(drawingPath) && app.GetDocumentCount()==1,"partOnlyAfter");
                    if(mode=="a4auto"){
                        Check(!File.Exists(Probe.ProfilePath()) && !File.Exists(Probe.ProfilePath()+".bak"),"autoNoProfileWrite");
                        facts["paperChoice"]="factory-A4";
                    }
                    if(partSlots)ChangeSlot(ref doc,part,folder,true,fromPart:true);
                    if(partWindow)ChangeWindow(ref doc,part,folder,panel,fromPart:true);
                    if(mode=="frompart" || mode=="titlesave")TitleTrial(part,folder,mode=="titlesave");
                    facts["entryPoint"]="SLDPRT";
                    facts["stage"]="passed";return facts;
                }
                var names=(string[])part.GetModelViewNames();
                doc=(IModelDoc2)app.NewDocument(drawing,0,0,0);
                Check(doc!=null,"drawing");
                var dr=(IDrawingDoc)doc;
                var sheet=(ISheet)dr.GetCurrentSheet();
                sheet.SetTemplateName(format);
                // Only this newly created fixture has no engineer notes to preserve.
                int reload=sheet.ReloadTemplate(false);
                facts["reload"]=reload.ToString();
                double w=0,h=0;
                sheet.GetSize(ref w,ref h);
                facts["sheetMm"]=Math.Round(w*1000)+"x"+Math.Round(h*1000);
                Check(reload==0 && String.Equals(sheet.GetTemplateName(),format,StringComparison.OrdinalIgnoreCase)
                    && Math.Abs(w*1000-widthMm)<.1 && Math.Abs(h*1000-heightMm)<.1,"sheetFormat");
                double x=Math.Max(.09,w*.32),y=h*.56;
                if(stepMenu || holeSheet || dual || mode=="slots" || mode=="slotmix" || window){x=.166;y=.192;}
                // At 2:1 the plate top is 281 mm, leaving only 6 mm inside the A3 frame.
                if(spaceTrial)y=.231;
                var front=dr.CreateDrawViewFromModelView3(partPath,names[1],x,y,0);
                Check(front!=null,"front");
                if(mode=="fontprobe"){
                    FontTrial(doc,front,folder,x,y);
                    facts["stage"]="passed";return facts;
                }
                if(dual || mode=="slots" || mode=="slotmix" || window){
                    front.ScaleDecimal=2;doc.ForceRebuild3(false);
                    if(mode=="slotguard"){
                        SlotGuard(doc,front,folder);
                        facts["stage"]="passed";return facts;
                    }
                    SlotTrial(ref doc,front,folder,x,y,dual || mode=="slotmix" || window,window,panel,dual);
                    facts["stage"]="passed";return facts;
                }
                if(mode=="bores" || stepMenu){
                    front.ScaleDecimal=stepMenu?2:1;doc.ForceRebuild3(false);
                    BoreTrial(ref doc,front,folder,x,y,mode);
                    if(mode=="stepped"){
                        app.CloseDoc(doc.GetTitle());doc=null;
                        CheckThicknessChange(ref doc,part,boss,folder);
                    }
                    facts["stage"]="passed";return facts;
                }
                if(dense){
                    // Only the explicit collision stress fixtures use a reduced single view.
                    front.ScaleDecimal=holeSheet?2:.5;
                    doc.ForceRebuild3(false);
                    if(mode=="review"){
                        ReviewTrial(doc,front,folder,x,y);
                        facts["stage"]="passed";
                        return facts;
                    }
                    if(holeSheet){
                        if(mode=="draftonly" || installedHoles){
                            // Keep the rejected single view separate from the corrected three-view input.
                            var single=Path.Combine(folder,"no-side.SLDDRW");
                            Save(doc,single);
                            DraftTrial(doc,front,single,folder,false,false,control:"noSide");
                        }
                        var elevation=dr.CreateDrawViewFromModelView3(partPath,names[4],.353,y,0);
                        var iso=dr.CreateDrawViewFromModelView3(partPath,names[7],.353,.104,0);
                        Check(elevation!=null && iso!=null,"multiViews");
                        elevation.ScaleDecimal=front.ScaleDecimal;
                        Layout.PlateViews.ShowSideEdges(elevation);
                        iso.ScaleDecimal=.8;
                        ConfigureNewIso(iso);
                        doc.ForceRebuild3(false);
                        Check(Math.Abs(front.ScaleDecimal-2)<1e-8 && Math.Abs(elevation.ScaleDecimal-2)<1e-8 &&
                            Math.Abs(iso.ScaleDecimal-.8)<1e-8 && elevation.GetDisplayMode2()==1 &&
                            iso.GetDisplayMode2()==1,"holeSheetScales");
                        facts["holeScales"]="2/2/0.8";
                        facts["sideHidden"]="1";
                        facts["matrices"]=String.Join(";",new[]{elevation,iso}.Select(z=>String.Join(",",((double[])z.ModelToViewTransform.ArrayData).Take(9).Select(n=>Math.Round(n,3)))));
                        if(installed){
                            DispatchReview("关闭");
                            facts["reviewMenu"]="opened-closed";
                        }
                        if(gapTrial){
                            CoordinateGapTrial(ref doc,front,folder,x,y);
                            facts["stage"]="passed";return facts;
                        }
                        Mixed(ref doc,front,drawingPath,folder,x,y,w,h,mode!="mixed" && mode!="draftonly",mode=="draftonly",installedHoles);
                        if(mode=="holes"){
                            app.CloseDoc(doc.GetTitle());doc=null;
                            if(repeat) RepeatTrial(part,folder);
                            else CountChange(part,folder);
                        }
                        facts["stage"]="passed";
                        return facts;
                    }
                    Save(doc,drawingPath);
                    app.CloseDoc(doc.GetTitle());doc=null;
                    Dense(ref doc,drawingPath,folder,x,y,0);
                    app.CloseDoc(doc.GetTitle());doc=null;
                    Dense(ref doc,drawingPath,folder,x,y,1);
                    facts["stage"]="passed";
                    return facts;
                }
                front.ScaleDecimal=1;
                var side=dr.CreateDrawViewFromModelView3(partPath,names[4],w*.78,y,0);
                Check(side!=null,"side");
                side.ScaleDecimal=1;
                doc.ForceRebuild3(false);
                var comp=front.RootDrawingComponent.Component;
                var edges=(object[])front.GetVisibleEntities2(comp,(int)swViewEntityType_e.swViewEntityType_Edge);
                Check(edges!=null && edges.Length>=5,"edges");
                IEdge horizontal=null,vertical=null,hole=null;
                foreach(IEdge e in edges) {
                    var curve=(ICurve)e.GetCurve();
                    if(curve.IsCircle()){hole=e;continue;}
                    if(!curve.IsLine())continue;
                    var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                    var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                    if(Math.Abs(a[0]-b[0])>.079 && a[1]<0)horizontal=e;
                    if(Math.Abs(a[1]-b[1])>.049 && a[0]<0)vertical=e;
                }
                Check(horizontal!=null && vertical!=null && hole!=null,"geometry");
                doc.ClearSelection2(true);
                Check(front.SelectEntity(horizontal,false),"pickWidth");
                var width=(IDisplayDimension)doc.AddHorizontalDimension2(x,y-.05,0);
                Check(width!=null,"width");
                doc.ClearSelection2(true);
                Check(front.SelectEntity(vertical,false),"pickHeight");
                Check(doc.AddVerticalDimension2(x-.065,y,0)!=null,"height");
                doc.ClearSelection2(true);
                Check(front.SelectEntity(hole,false),"pickHole");
                Check(doc.AddDimension2(x+.05,y+.05,0)!=null,"diameter");
                doc.ClearSelection2(true);
                doc.ForceRebuild3(false);
                var ann=(IAnnotation)width.GetAnnotation();
                var point=(double[])ann.GetPosition();
                var before=point[1];
                var originalText=DisplayReader.Read(width);
                Check(originalText.Text.Count==1,"baselineWidthText");
                Check(ann.SetPosition2(point[0],before-.005,point[2]),"move");
                doc.ForceRebuild3(false);
                var after=((double[])ann.GetPosition())[1];
                Check(Math.Abs(after-before+.005)<.0001,"moved5mm");
                facts["movedMm"]="5";
                var movedText=DisplayReader.Read(width);
                Check(movedText.Text.Count==1,"movedWidthText");
                var delta=(movedText.Text[0].RawPosition[1]-originalText.Text[0].RawPosition[1])*1000;
                facts["textDeltaMm"]=Math.Round(delta,4).ToString(System.Globalization.CultureInfo.InvariantCulture);
                Check(Math.Abs(delta+5)<.01,"textMovement");
                Save(doc,drawingPath);
                Save(doc,Path.Combine(folder,"demo.pdf"));
                app.CloseDoc(doc.GetTitle());doc=null;
                int err=0,warn=0;
                doc=app.OpenDoc6(drawingPath,3,1,"",ref err,ref warn);
                Check(doc!=null && err==0,"reopen");
                int views=0,dims=0,texts=0,lines=0,issues=0;
                var values=new List<int>();
                foreach(var v in Views((IDrawingDoc)doc)){
                    views++;
                    for(IDisplayDimension d=v.GetFirstDisplayDimension5();d!=null;d=d.GetNext5()){
                        dims++;
                        var shot=DisplayReader.Read(d);
                        facts["d"+dims]=shot.Text.Count+" texts, "+shot.Lines.Count+" lines, blanks="+shot.BlankSlots+" "+String.Join(",",shot.Issues);
                        texts+=shot.Text.Count;lines+=shot.Lines.Count;issues+=shot.Issues.Count;
                        var mm=d.GetDimension2(0).SystemValue*1000;
                        Check(Math.Abs(mm-Math.Round(mm))<.001,"precision");
                        if(Math.Abs(mm-80)<.001){
                            var pos=(double[])((IAnnotation)d.GetAnnotation()).GetPosition();
                            Check(Math.Abs(pos[1]-after)<.0001,"persistMove");
                            facts["movePersisted"]="yes";
                        }
                        values.Add((int)Math.Round(mm));
                    }
                }
                values.Sort();
                facts["views"]=views.ToString(); facts["dims"]=dims.ToString();
                facts["valuesMm"]=String.Join(",",values);facts["texts"]=texts.ToString();
                facts["lines"]=lines.ToString();facts["issues"]=issues.ToString();
                Check(views==2 && dims==3 && facts["valuesMm"]=="10,50,80","readback");
                Check(texts>=3 && lines>0 && issues==0,"display");
                app.CloseDoc(doc.GetTitle());doc=null;
                Advanced(ref doc,part,partPath,drawing,folder,names[1],x,y,format);
                facts["stage"]="passed";
            } catch(Exception ex){if((mode=="engassembly" || mode=="h13" || singleBore || arcSlot || notch || r3 || finish || channel || bm02 || h13Menu || mode=="bores" || stepMenu || mode=="views" || dual || mode=="slots" || mode=="slotmix" || window) && ex is InvalidDataException)facts["detail"]=ex.Message.Split(' ')[0];facts["error"]=ex.GetType().Name;facts["hr"]=ex.HResult.ToString();}
            finally {
                // Keep both the drawing and its referenced part untouched on an unknown modal.
                bool compoundHandled=bm02Kind==Bm02Kind.Compound &&
                    (facts.ContainsKey("bm02Retained") || facts.ContainsKey("bm02FailureClosed"));
                bool notchRetained=(notch || r3 || finish || channel) && facts.ContainsKey(plateId+"Retained");
                if(!notchRetained && !compoundHandled && doc!=null && !(bm02Conflict && facts.ContainsKey("bm02Retained"))){
                    if(!seededDrawing && !h13Drawing)app.CloseDoc(doc.GetTitle());
                    else if(app.GetDocumentCount()==2 && ReferenceEquals(app.IActiveDoc2,doc) &&
                        doc.GetPathName()==drawingPath && !doc.GetSaveFlag() &&
                        facts.TryGetValue(plateId+"InputSha256",out var digest) && LayeredHash(drawingPath)==digest)
                        app.CloseDoc(doc.GetTitle());
                    else facts[plateId+"Retained"]="unconfirmed-drawing-state";
                }
                if(notchRetained){
                    if(facts["stage"]=="passed")facts["stage"]=plateId+"Retained";
                }else if(compoundHandled || bm02Conflict && facts.ContainsKey("bm02Retained")){
                    if(facts["stage"]=="passed")facts["stage"]=compoundHandled?"bm02CommandError":"bm02ConflictRetained";
                }else if(part!=null && (singleBore || arcSlot || notch || r3 || finish || channel || bm02 || h13Menu)){
                    // The only model we own is the untouched copy in this run's fixture.
                    if(app.GetDocumentCount()==1 && ReferenceEquals(app.IActiveDoc2,part) &&
                        part.GetPathName()==partPath && !part.GetSaveFlag() &&
                        facts.TryGetValue("partHash",out var expectedPart) && LayeredHash(partPath)==expectedPart)
                        app.CloseDoc(part.GetTitle());
                    else facts[plateId+"Retained"]="unconfirmed-document-state";
                    if(app.GetDocumentCount()!=0 && facts["stage"]=="passed")facts["stage"]=plateId+"Close";
                }else if(part!=null) app.CloseDoc(part.GetTitle());
                if(titlePath!=null){
                    if(!File.ReadAllBytes(titlePath).SequenceEqual(titleBytes))facts["stage"]="profileModified";
                    else{
                        File.Move(titlePath,Path.Combine(folder,"installed-"+mode+".json"));
                        facts["titleCleanup"]="archived";
                    }
                }
            }
            return facts;
        }
    }
}
