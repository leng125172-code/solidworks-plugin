using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void SeedSlot(ISketchManager sm,bool mixed){
            var old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                if(mixed){
                    // Native straight slot, length measured centre to centre.
                    sm.AddToDB=false;
                    var slot=sm.CreateSketchSlot(0,0,.010,0,-.010,0,0,.010,0,0,0,0,1,false);
                    Check(slot!=null && Math.Abs(slot.Width-.010)<1e-8,"verticalSlot");
                    sm.AddToDB=true;
                    foreach(double x in new[]{-.025,.025})
                        Check(sm.CreateCircleByRadius(x,.010,0,.003)!=null,"pairedHoles");
                    return;
                }
                Check(sm.CreateLine(-.012,.005,0,.012,.005,0)!=null &&
                    sm.Create3PointArc(.012,.005,0,.012,-.005,0,.017,0,0)!=null &&
                    sm.CreateLine(.012,-.005,0,-.012,-.005,0)!=null &&
                    sm.Create3PointArc(-.012,-.005,0,-.012,.005,0,-.017,0,0)!=null,"slotSeed");
            }finally{sm.AddToDB=old;}
        }
        void SlotTrial(ref IModelDoc2 doc,IView v,string folder,double x,double y,bool mixed){
            facts["fixtureId"]=Path.GetFileName(folder);
            var drawing=(IDrawingDoc)doc;
            var model=(IModelDoc2)v.ReferencedDocument;
            var names=(string[])model.GetModelViewNames();
            var side=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[4],.34,y,0);
            var iso=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[7],.34,.104,0);
            Check(side!=null && iso!=null,"slotViews");
            side.ScaleDecimal=2;iso.ScaleDecimal=.8;
            ConfigureNewIso(iso);
            doc.ForceRebuild3(false);
            Check(true,"slotRead");
            foreach(var edge in Visible(v).Where(e=>((ICurve)e.GetCurve()).IsCircle() && e.GetStartVertex()!=null)){
                var cp=edge.GetCurveParams3();
                var c=(double[])((ICurve)edge.GetCurve()).CircleParams;
                var mid=(double[])edge.Evaluate2((cp.UMinValue+cp.UMaxValue)/2,0);
                var ax=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                var bx=(double[])((IVertex)edge.GetEndVertex()).GetPoint();
                facts["arc"+Math.Sign(c[mixed?1:0])]=string.Join(",",new[]{ax[0],ax[1],bx[0],bx[1],c[0],c[1],mid[0],mid[1],cp.UMinValue,cp.UMaxValue});
            }
            new SlotDimensions(v,Visible(v));
            doc.ClearSelection2(true);
            var top=Visible(v).Single(e=>((ICurve)e.GetCurve()).IsLine() &&
                Math.Abs(((double[])((IVertex)e.GetStartVertex()).GetPoint())[1]-.025)<1e-8 &&
                Math.Abs(((double[])((IVertex)e.GetEndVertex()).GetPoint())[1]-.025)<1e-8);
            Check(v.SelectEntity(top,false) && doc.AddHorizontalDimension2(x,y+.071,0)!=null,"slotSeedWidth");
            doc.ClearSelection2(true);
            var file=Path.Combine(folder,"demo.SLDDRW");
            Save(doc,file);
            DraftTrial(doc,v,file,folder,mixed,true,slot:true);
            if(mixed){
                app.CloseDoc(doc.GetTitle());doc=null;
                ChangeSlot(ref doc,model,folder);
            }
        }
        void ChangeSlot(ref IModelDoc2 doc,IModelDoc2 model,string folder){
            var part=Path.Combine(folder,"demo.SLDPRT");
            var source=Path.Combine(folder,"demo.SLDDRW");
            var file=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            int err=0,warn=0;
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(err==0 && model.GetPathName()==part && app.IActiveDoc2.GetPathName()==part &&
                app.GetDocumentCount()==1,"ownedSlotFixture");
            var input=File.ReadAllBytes(source);
            var delivery=File.ReadAllBytes(file);
            using(var stream=new FileStream(part,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var dest=new FileStream(Path.Combine(folder,"initial.SLDPRT"),FileMode.CreateNew,FileAccess.Write))
                stream.CopyTo(dest);
            var profile=(IFeature)model.FirstFeature();
            while(profile!=null && profile.GetTypeName2()!="ProfileFeature")profile=(IFeature)profile.GetNextFeature();
            Check(profile!=null && profile.Select2(false,0),"slotSketch");
            model.EditSketch();
            var sm=model.SketchManager;
            try{
                var elements=(object[])sm.ActiveSketch.GetSketchSegments();
                var slot=elements.Cast<ISketchSegment>().Select(e=>e.GetSketchSlot()).FirstOrDefault(s=>s!=null);
                Check(slot!=null && Math.Abs(slot.Width-.010)<1e-8,"slotEntities");
                slot.Width=.012;
                Check(Math.Abs(slot.Width-.012)<1e-8,"slotResize");
            }finally{sm.InsertSketch(true);}
            model.ForceRebuild3(false);
            Check(model.Save3(1,ref err,ref warn) && err==0 && warn==0,"slotModelSave");
            doc=app.OpenDoc6(file,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && doc.GetPathName()==file,"slotChangedOpen");
            doc.ForceRebuild3(false);
            var layout=new PlateViews((IDrawingDoc)doc);
            var updated=new SlotDimensions(layout.Main,Visible(layout.Main));
            Check(updated.Ends.All(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[6]-.006)<1e-8),"slotChangedEnds");
            Check(!updated.Width(app,doc,false),"slotLinkedWidth");
            VerifySlot(doc,layout.Main,true);
            Check(!layout.Thickness(doc,false) && layout.Iso.GetDisplayMode2()==1,"slotSidePreserved");
            Save(doc,Path.Combine(folder,"wider.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            Check(input.SequenceEqual(File.ReadAllBytes(source)) && delivery.SequenceEqual(File.ReadAllBytes(file)),"slotDrawingsUnchanged");
            facts["linkedSlot"]="10->12";
        }
        void VerifySlot(IModelDoc2 doc,IView read,bool mixed){
            var before=Signature(read);
            var dirty=doc.GetSaveFlag();
            var after=new SlotDimensions(read,Visible(read).ToArray());
            Check(!after.Width(app,doc,true),"repeatWidth");
            for(int k=0;k<2;k++){
                facts["axis"+k]=String.Join(",",PlateCoordinates.Axis(read,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3)));
                Check(PlateCoordinates.MatchesAxis(app,read,k,after.Datum[k],after.Locations),"slotRecheck"+k);
            }
            var report=SheetReview.Read((IDrawingDoc)doc);
            if(mixed){
                var group=new ThroughHoles(read,after.Holes,after);
                group.Verify(true);
                Check(group.Fill(doc,(double[])read.GetOutline(),.42,.297,.75)==0,"repeatSlotHoles");
                Check(facts["axis0"]=="0,15,40,65" && facts["axis1"]=="0,15,35" &&
                    report.Count==11 && report.Findings.Count==0,"mixedSlotSheet");
                var note=PlateCoordinates.All(read).Single(d=>d.IsHoleCallout());
                facts["slotHoles"]=BoreNotes.Label(note).Replace("贯穿","THRU");
                var ann=(IAnnotation)note.GetAnnotation();
                var edge=((object[])ann.GetAttachedEntities3()).OfType<IEdge>().Single();
                var anchor=(double[])((ICurve)edge.GetCurve()).CircleParams;
                Check(Math.Abs(anchor[0]+.025)<1e-8 && ((double[])ann.GetPosition())[0]<.086,"slotLeader");
                facts["leaderX"]="15";
            }else Check(facts["axis0"]=="0,28,52" && facts["axis1"]=="0,25" && report.Count==8 && report.Findings.Count==0,"slotSheet");
            Check(dirty==doc.GetSaveFlag() && Signature(read)==before,"slotRepeat");
            facts["slotRepeat"]="unchanged";
        }
    }
}
