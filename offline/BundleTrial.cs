using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void BundleTrial(){
            var id=System.Environment.GetEnvironmentVariable("SWPLATE_BUNDLE_TEST");
            Check(Guid.TryParseExact(id,"N",out var guid),"bundleId");
            var root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures",id,"03-实操样件");
            var slots=Path.Combine(root,"01-三槽板");
            var holes=Path.Combine(root,"02-普通孔板");
            var drawing=Path.Combine(slots,"demo.SLDDRW");
            var slotPart=Path.Combine(slots,"demo.SLDPRT");
            var holePart=Path.Combine(holes,"demo.SLDPRT");
            var before=new[]{drawing,slotPart,holePart}.ToDictionary(p=>p,File.ReadAllBytes);
            void Inspect(string file,string key,Action<IModelDoc2> test){
                Check(app.GetDocumentCount()==0,key+"Empty");
                int err=0,warn=0;
                var doc=app.OpenDoc6(file,file==holePart?1:3,1,"",ref err,ref warn);
                facts[key+"Warnings"]=warn.ToString();
                Check(doc!=null && doc.GetPathName()==file,key+"Path");
                try{
                    Check(err==0 && ReferenceEquals(doc,app.IActiveDoc2),key+"Active");
                    test(doc);
                }finally{
                    if(ReferenceEquals(app.IActiveDoc2,doc) && doc.GetPathName()==file)app.CloseDoc(doc.GetTitle());
                }
                Check(app.GetDocumentCount()==0,key+"Closed");
            }
            PlateViews Linked(IModelDoc2 doc,string expected,string key){
                var views=new PlateViews((IDrawingDoc)doc);
                Check(views.All.Count==3 && views.All.All(v=>String.Equals(((IModelDoc2)v.ReferencedDocument).GetPathName(),
                    expected,StringComparison.OrdinalIgnoreCase)),key+"Link");
                facts[key+"Refs"]="3";
                return views;
            }
            Inspect(drawing,"slot",doc=>{
                var views=Linked(doc,slotPart,"slot");
                Check(!doc.GetSaveFlag() && PlateCoordinates.All(views.Main).Count==1,"slotClean");
                missingTrial=closeSlot=tripleSlot=parallelSlot=offsetSlot=true;
                DraftTrial(doc,views.Main,drawing,slots,true,true,slot:true,control:"dualslot");
                foreach(var key in new[]{"draftDimensions","draftDiscard","draftSource"})facts["slot_"+key]=facts[key];
                foreach(var key in new[]{"draftDimensions","draftDiscard","draftSource"})facts.Remove(key);
            });
            missingTrial=closeSlot=tripleSlot=parallelSlot=offsetSlot=false;
            Inspect(holePart,"part",part=>{
                Check(!part.GetSaveFlag(),"partClean");
                DraftTrial(part,null,holePart,holes,true,true,control:"bundlepart");
            });
            Inspect(Path.Combine(holes,"demo-复核","demo-复核.SLDDRW"),"saved",doc=>{
                var views=Linked(doc,holePart,"saved");
                Check(PlateCoordinates.All(views.Main).Count==18 && PlateCoordinates.All(views.Side).Count==1,"savedCount");
            });
            Check(before.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"bundleUnchanged");
            facts["fixtureId"]=id;
            facts["bundleSources"]="3-unchanged";
        }
    }
}
