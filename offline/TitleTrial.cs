using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Profiles;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Called only after the original file and the delivered pair have passed
        // their own checks. Only titlesave persists changes on the generated fixture.
        void TitleTrial(IModelDoc2 part,string folder,bool persist){
            var path=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            Check(part.GetPathName()==Path.Combine(folder,"demo.SLDPRT") && !part.GetSaveFlag() &&
                app.GetDocumentCount()==1 && File.Exists(path),"titleTrialOwner");
            var files=new[]{path,part.GetPathName(),Path.ChangeExtension(path,".pdf")};
            byte[] Read(string file){
                using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var buffer=new MemoryStream()){stream.CopyTo(buffer);return buffer.ToArray();}
            }
            var before=files.Select(Read).ToArray();
            var data=new ProfileStore(Probe.ProfilePath()).Load(null);
            var profile=data.profiles.Single(p=>p.name=="Title-Test");
            var cfg=part.ConfigurationManager.ActiveConfiguration.Name;
            int err=0,warn=0;
            var doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && warn==0 && doc.GetPathName()==path,"titleTrialOpen");
            try{
                void Change(string name,string code){
                    Check(part.Extension.get_CustomPropertyManager(cfg).Set2("PlateName",name)==0 &&
                        part.Extension.get_CustomPropertyManager("").Set2("PlateCode",code)==0,"titleSet");
                    part.ForceRebuild3(false);
                    doc.ForceRebuild3(false);
                }
                void Inspect(string name,string code,string key){
                    var drawing=(IDrawingDoc)doc;
                    drawing.EditTemplate();
                    try{
                        var notes=((object[])((IView)drawing.GetFirstView()).GetNotes()).Cast<INote>().ToArray();
                        foreach(var value in new[]{name,code}){
                            var note=notes.SingleOrDefault(n=>n.GetText()==value);
                            Check(note!=null,"titleRead"+key);
                            facts[key+(value==name?"Name":"Code")]=string.Join(",",((double[])note.GetExtent()).Select(x=>Math.Round(x*1000,3)));
                        }
                    }finally{drawing.EditSheet();}
                }
                Inspect("孔板","PL-008","old");
                Change("安装底板","PL-009");
                Inspect("安装底板","PL-009","updated");
                TitleFields.Bind(doc,part,cfg,profile,false);
                facts["titleRefresh"]="both";
                void Reject(string target){
                    bool blocked=false;
                    try{TitleFields.Bind(doc,part,cfg,profile,false);}
                    catch(InvalidDataException ex){blocked=ex.Message.StartsWith("T01 ") && ex.Message.Contains(target);}
                    Check(blocked,"titleOverflow"+target);
                }
                var longName=new string('板',30);
                Change(longName,"PL-009");
                Inspect(longName,"PL-009","long");
                Reject("图样名称");
                var longCode=new string('8',48);
                Change("安装底板",longCode);
                Inspect("安装底板",longCode,"wide");
                Reject("图样代号");
                facts["titleOverflow"]="both rejected";
                Change("孔板","PL-008");
                TitleFields.Bind(doc,part,cfg,profile,false);
            }finally{app.CloseDoc(doc.GetTitle());}
            Check(files.Select((f,i)=>Read(f).SequenceEqual(before[i])).All(v=>v),"titleFiles");
            facts["titleFiles"]="unchanged";
            if(!persist)return;
            Check(Path.GetDirectoryName(Probe.ProfilePath())==folder && app.GetDocumentCount()==1 &&
                part.GetPathName()==files[1] && ReferenceEquals(part,app.IActiveDoc2),"persistOwner");
            using(var backup=new FileStream(Path.Combine(folder,"initial.SLDPRT"),FileMode.CreateNew,FileAccess.Write))
                backup.Write(before[1],0,before[1].Length);
            Check(part.Extension.get_CustomPropertyManager(cfg).Set2("PlateName","安装底板")==0 &&
                part.Extension.get_CustomPropertyManager("").Set2("PlateCode","PL-009")==0,"persistSet");
            part.ForceRebuild3(false);
            Check(part.Save3(1,ref err,ref warn) && err==0 && warn==0 && !part.GetSaveFlag() &&
                !Read(files[1]).SequenceEqual(before[1]) && Read(path).SequenceEqual(before[0]) &&
                Read(files[2]).SequenceEqual(before[2]),"persistModel");
            facts["persisted"]="testPartOnly";
        }

        void ReopenTitles(string folder,ref IModelDoc2 part,ref IModelDoc2 doc){
            facts["fixtureId"]=Path.GetFileName(folder);
            var path=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            var source=Path.Combine(folder,"demo.SLDPRT");
            var pdf=Path.Combine(folder,"updated.pdf");
            var files=new[]{source,path,Path.ChangeExtension(path,".pdf"),Path.Combine(folder,"initial.SLDPRT")};
            var before=files.Select(File.ReadAllBytes).ToArray();
            Check(!File.Exists(pdf) && !before[0].SequenceEqual(before[3]),"persistFresh");
            var data=new ProfileStore(Probe.ProfilePath()).Load(null);
            var profile=data.profiles.Single(p=>p.name==data.Default);
            Check(profile.name=="Title-Test" && profile.fields.Count==2,"persistProfile");
            int err=0,warn=0;
            part=app.OpenDoc6(source,1,1,"",ref err,ref warn);
            Check(part!=null && part.GetPathName()==source && err==0 && warn==0,"persistPart");
            var cfg=part.ConfigurationManager.ActiveConfiguration.Name;
            doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            facts["loadWarning"]=warn.ToString();
            Check(doc!=null && doc.GetPathName()==path && err==0 && warn==0 &&
                app.GetDocumentCount()==2 && ReferenceEquals(doc,app.IActiveDoc2),"persistOpen");
            doc.ForceRebuild3(false);
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing);
            Check(views.All.Count==3 && ReferenceEquals(views.Main.ReferencedDocument,part) &&
                views.Main.ReferencedConfiguration==cfg,"persistReference");
            TitleFields.Bind(doc,part,cfg,profile,false);
            drawing.EditTemplate();
            try{
                var notes=((object[])((IView)drawing.GetFirstView()).GetNotes()).Cast<INote>().ToArray();
                Check(notes.Count(n=>n.TagName=="图样名称" && n.GetText()=="安装底板")==1 &&
                    notes.Count(n=>n.TagName=="图样代号" && n.GetText()=="PL-009")==1,"persistValues");
            }finally{drawing.EditSheet();}
            var review=SheetReview.Read(drawing,profile.Zones(),profile.clearanceMm);
            Check(review.Count==19 && review.Findings.Count==0,"persistReview");
            facts["sheetCount"]=review.Count.ToString();
            facts["titleRestart"]="bothLinked";
            if(product!=null){
                DispatchReview("关闭");
                facts["titleMenu"]="reviewed";
            }
            Save(doc,pdf);
            app.CloseDoc(doc.GetTitle());doc=null;
            app.CloseDoc(part.GetTitle());part=null;
            Check(app.GetDocumentCount()==0 && files.Select((f,i)=>File.ReadAllBytes(f).SequenceEqual(before[i])).All(v=>v),
                "persistProtected");
            facts["titleFiles"]="unchanged";
        }
    }
}
