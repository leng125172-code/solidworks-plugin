using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Profiles;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Called only after the original file and the delivered pair have passed
        // their own checks. Discard model edits without saving this test session.
        void TitleTrial(IModelDoc2 part,string folder){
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
        }
    }
}
