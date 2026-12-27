using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void SeedWindow(ISketchManager sm,bool panel){
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                double u=.004/Math.Sqrt(2);
                foreach(int i in new[]{-1,1}){
                    Check(sm.CreateLine(-.010,i*.016,0,.010,i*.016,0)!=null &&
                        sm.CreateLine(i*.014,-.012,0,i*.014,.012,0)!=null,"windowSides");
                    foreach(int j in new[]{-1,1})
                        Check(sm.Create3PointArc(i*.010,j*.016,0,i*.014,j*.012,0,i*(.010+u),j*(.012+u),0)!=null,"windowCorner");
                    if(panel)Check(sm.CreateCircleByRadius(i*.025,-.010,0,.003)!=null,"panelLower");
                    Check(sm.CreateCircleByRadius(i*.025,.010,0,.003)!=null,"windowHoles");
                }
                if(panel)Check(sm.CreateCircleByRadius(-.025,0,0,.003)!=null,"panelThrough");
            }finally{sm.AddToDB=old;}
        }
        bool offsetSlot,parallelSlot,tripleSlot,closeSlot;
        double RightSlotX=>closeSlot?.030:.033;
        void SeedSlot(IModelDoc2 part,ISketchManager sm,bool mixed,bool dual){
            var old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                if(mixed){
                    sm.AddToDB=false;
                    double sx=offsetSlot?.015:0;
                    var slot=sm.CreateSketchSlot(0,0,.010,sx,-.010,0,sx,.010,0,0,0,0,1,false);
                    Check(slot!=null && Math.Abs(slot.Width-.010)<1e-8,"verticalSlot");
                    if(offsetSlot){
                        var axis=((object[])sm.ActiveSketch.GetSketchSegments()).Cast<ISketchSegment>()
                            .Single(e=>e.ConstructionGeometry && e is ISketchLine);
                        part.ClearSelection2(true);
                        Check(axis.Select4(false,null),"selectSlotAxis");
                        part.SketchAddConstraints("sgFIXED");
                        part.ClearSelection2(true);
                    }
                    sm.AddToDB=true;
                    if(parallelSlot){
                        Check(sm.CreateLine(-.018,-.010,0,-.018,.010,0)!=null &&
                            sm.Create3PointArc(-.018,.010,0,-.008,.010,0,-.013,.015,0)!=null &&
                            sm.CreateLine(-.008,.010,0,-.008,-.010,0)!=null &&
                            sm.Create3PointArc(-.008,-.010,0,-.018,-.010,0,-.013,-.015,0)!=null,"verticalPair");
                        if(tripleSlot){
                            double cx=RightSlotX;
                            Check(sm.CreateLine(cx-.004,-.010,0,cx-.004,.010,0)!=null &&
                                sm.Create3PointArc(cx-.004,.010,0,cx+.004,.010,0,cx,.014,0)!=null &&
                                sm.CreateLine(cx+.004,.010,0,cx+.004,-.010,0)!=null &&
                                sm.Create3PointArc(cx+.004,-.010,0,cx-.004,-.010,0,cx,-.014,0)!=null,"thirdSlot");
                        }
                        foreach(double y in new[]{-.010,.010})
                            Check(sm.CreateCircleByRadius(-.025,y,0,.003)!=null,"pairedHoles");
                        return;
                    }
                    if(dual){
                        Check(sm.CreateLine(-.025,-.005,0,-.013,-.005,0)!=null &&
                            sm.Create3PointArc(-.013,-.005,0,-.013,-.015,0,-.008,-.010,0)!=null &&
                            sm.CreateLine(-.013,-.015,0,-.025,-.015,0)!=null &&
                            sm.Create3PointArc(-.025,-.015,0,-.025,-.005,0,-.030,-.010,0)!=null,"horizontalPair");
                    }
                    foreach(double x in new[]{-.025,dual?-.013:.025})
                        Check(sm.CreateCircleByRadius(x,.010,0,.003)!=null,"pairedHoles");
                    return;
                }
                Check(sm.CreateLine(-.012,.005,0,.012,.005,0)!=null &&
                    sm.Create3PointArc(.012,.005,0,.012,-.005,0,.017,0,0)!=null &&
                    sm.CreateLine(.012,-.005,0,-.012,-.005,0)!=null &&
                    sm.Create3PointArc(-.012,-.005,0,-.012,.005,0,-.017,0,0)!=null,"slotSeed");
            }finally{sm.AddToDB=old;}
        }
        // Disposable unsaved drawing only. Exercise a blocked search, then
        // deliberately align two widths to test review and immutable references.
        void SlotGuard(IModelDoc2 doc,IView front,string folder){
            var slots=new SlotDimensions(front,Visible(front));
            Check(slots.Count==3 && !PlateCoordinates.All(front).Any(),"guardBlank");
            var blocked=new SheetZones(420,297,5,new[]{
                new ReservedArea{name="guard",x=80,y=242,width=180,height=47}});
            bool rejected=false;
            try{slots.ApplyWidths(app,doc,true,.75,blocked);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("S17 ")){rejected=true;}
            var partial=PlateCoordinates.All(front).Single();
            Check(rejected && !Directory.EnumerateFiles(folder,"*.pdf").Any(),"guardBlocked");
            facts["blocked"]="S17";
            void Align(IDisplayDimension width){
                var ann=(IAnnotation)width.GetAnnotation();
                var pos=(double[])ann.GetPosition();
                Check(ann.SetPosition2(pos[0],.252,pos[2]),"alignGuard");
                doc.ForceRebuild3(false);
            }
            Align(partial);
            Check(slots.ApplyWidths(app,doc,true,.75)==2,"guardFill");
            var all=PlateCoordinates.All(front).ToArray();
            Check(all.Length==3 && SheetReview.Read((IDrawingDoc)doc,null,.75).Findings.Count==0,"staggeredClean");
            var shifted=all.Single(d=>Math.Abs(((double[])((IAnnotation)d.GetAnnotation()).GetPosition())[1]-.252)>.001);
            Align(shifted);
            var before=Signature(front);
            var review=SheetReview.Read((IDrawingDoc)doc,null,.75);
            int index=review.Findings.FindIndex(f=>f.StartsWith("S16 "));
            Check(index>=0 && review.Targets[index].Length==2 &&
                !ReferenceEquals(review.Targets[index][0],review.Targets[index][1]),"guardTargets");
            facts["reviewTargets"]="2";
            rejected=false;
            try{slots.ApplyWidths(app,doc,true,.75);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("S16 ")){rejected=true;}
            Check(rejected && before==Signature(front),"guardPreserve");
            facts["existing"]="S16-unchanged";
            Check(!Directory.EnumerateFiles(folder,"*.pdf",SearchOption.AllDirectories).Any() &&
                  !Directory.EnumerateFiles(folder,"*.SLDDRW",SearchOption.AllDirectories).Any(),"guardOutput");
            facts["noExport"]="true";
        }
        void SlotTrial(ref IModelDoc2 doc,IView v,string folder,double x,double y,bool mixed,bool window=false,bool panel=false,bool dual=false){
            facts["fixtureId"]=Path.GetFileName(folder);
            var drawing=(IDrawingDoc)doc;
            var model=(IModelDoc2)v.ReferencedDocument;
            var names=(string[])model.GetModelViewNames();
            var side=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[4],.34,y,0);
            var iso=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[7],.34,.104,0);
            Check(side!=null && iso!=null,"slotViews");
            side.ScaleDecimal=2;iso.ScaleDecimal=.8;
            if(parallelSlot)PlateViews.ShowSideEdges(side);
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
            var seed=new SlotDimensions(v,Visible(v));
            Check(seed.Count==(tripleSlot?3:dual?2:1) && seed.IsWindow==window && seed.Stepped==panel && seed.Rear==panel,"openingType");
            doc.ClearSelection2(true);
            if(spaceTrial && !xSpace){
                Check(!PlateCoordinates.All(v).Any(),"blankBeforeSlotGuard");
            }else if(mixed)
                Check(v.SelectEntity(seed.Far[1],false) && doc.AddHorizontalDimension2(x,spaceTrial?y-.082:y+.071,0)!=null,"slotSeedWidth");
            else
                Check(v.SelectEntity(seed.Far[0],false) && doc.AddVerticalDimension2(x+.133,y,0)!=null,"slotSeedHeight");
            doc.ClearSelection2(true);
            var file=Path.Combine(folder,"demo.SLDDRW");
            Save(doc,file);
            DraftTrial(doc,v,file,folder,mixed,true,slot:true,control:dual?"dualslot":panel?"panel":window?"window":null);
            if(missingTrial || blockTrial || spaceTrial)return;
            if(window){
                app.CloseDoc(doc.GetTitle());doc=null;
                ChangeWindow(ref doc,model,folder,panel);
                return;
            }
            if(mixed){
                app.CloseDoc(doc.GetTitle());doc=null;
                ChangeSlot(ref doc,model,folder,dual);
            }
        }
        static byte[] WindowInput(string path){
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            using(var copy=new MemoryStream()){
                input.CopyTo(copy);
                return copy.ToArray();
            }
        }
        void ChangeWindow(ref IModelDoc2 doc,IModelDoc2 model,string folder,bool panel,bool fromPart=false){
            var source=Path.Combine(folder,"demo.SLDDRW");
            var file=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            int err=0,warn=0;
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(err==0 && model.GetPathName()==Path.Combine(folder,"demo.SLDPRT") &&
                app.IActiveDoc2.GetPathName()==model.GetPathName() && app.GetDocumentCount()==1,"ownedWindowFixture");
            Check(!fromPart || !File.Exists(source),"windowPartOnly");
            var inputPath=fromPart?model.GetPathName():source;
            var input=WindowInput(inputPath);
            var delivery=File.ReadAllBytes(file);
            var profile=(IFeature)model.FirstFeature();
            while(profile!=null && profile.GetTypeName2()!="ProfileFeature")profile=(IFeature)profile.GetNextFeature();
            Check(profile!=null && profile.Select2(false,0),"windowSketch");
            model.EditSketch();
            var sm=model.SketchManager;
            try{
                var elements=(object[])sm.ActiveSketch.GetSketchSegments();
                var arcs=elements.OfType<ISketchArc>().Where(a=>Math.Abs(a.GetRadius()-.004)<1e-8).ToArray();
                Check(arcs.Length==4,"windowSketchCorners");
                foreach(var arc in arcs)Check(arc.SetRadius(.005),"setWindowRadius");
                int moved=0;
                foreach(var line in elements.OfType<ISketchLine>()){
                    foreach(var pt in new[]{(ISketchPoint)line.GetStartPoint2(),(ISketchPoint)line.GetEndPoint2()}){
                        if(Math.Abs(pt.X)>.02 || Math.Abs(pt.Y)>.02)continue;
                        var x=Math.Abs(pt.X)>.012?.015:.010;
                        var y=Math.Abs(pt.Y)>.014?.017:.012;
                        Check(pt.SetCoords(Math.Sign(pt.X)*x,Math.Sign(pt.Y)*y,0),"resizeWindowSides");
                        moved++;
                    }
                }
                Check(moved==8,"windowSketchSides");
            }finally{sm.InsertSketch(true);}
            model.ForceRebuild3(false);
            if(!fromPart)Check(model.Save3(1,ref err,ref warn) && err==0 && warn==0,"windowModelSave");
            doc=app.OpenDoc6(file,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && doc.GetPathName()==file,"windowChangedOpen");
            doc.ForceRebuild3(false);
            var layout=new PlateViews((IDrawingDoc)doc);
            var updated=new SlotDimensions(layout.Main,Visible(layout.Main));
            Check(updated.IsWindow && updated.Stepped==panel && updated.Ends.All(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[6]-.005)<1e-8),"changedRounds");
            Check(!updated.Width(app,doc,false),"windowLinkedRadius");
            for(int k=0;k<2;k++){
                var axis=string.Join(",",PlateCoordinates.Axis(layout.Main,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3)));
                facts["changedAxis"+k]=axis;
                Check(axis==(k==0?"0,15,25,55,65":panel?"0,8,15,25,35,42,50":"0,8,35,42,50") &&
                    PlateCoordinates.MatchesAxis(app,layout.Main,k,updated.Datum[k],updated.Locations(k),updated.Datum,updated.Far),"windowLinkedAxis"+k);
            }
            var review=SheetReview.Read((IDrawingDoc)doc);
            if(panel){
                PlateViews.CheckRearEdges(layout.Main);
                BoreNotes.Verify(layout.Main,true,updated);
            }
            Check(review.Findings.Count==0 && review.Count==(panel?18:14) && !layout.Thickness(doc,false),"windowChangedSheet");
            Save(doc,Path.Combine(folder,"window-R5.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            Check((!fromPart || !File.Exists(source)) && input.SequenceEqual(WindowInput(inputPath)) &&
                delivery.SequenceEqual(File.ReadAllBytes(file)),"windowDrawingsUnchanged");
            facts["windowSource"]="unchanged";
            facts["linkedWindow"]="R4->R5";
        }
        void ChangeSlot(ref IModelDoc2 doc,IModelDoc2 model,string folder,bool dual,bool fromPart=false){
            var part=Path.Combine(folder,"demo.SLDPRT");
            var source=Path.Combine(folder,"demo.SLDDRW");
            var file=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            int err=0,warn=0;
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(err==0 && model.GetPathName()==part && app.IActiveDoc2.GetPathName()==part &&
                app.GetDocumentCount()==1,"ownedSlotFixture");
            Check(!fromPart || !File.Exists(source),"slotPartOnly");
            var input=fromPart?null:File.ReadAllBytes(source);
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
            if(offsetSlot){
                var body=(IBody2)((object[])((IPartDoc)model).GetBodies2(0,false)).Single();
                var arcs=((object[])body.GetEdges()).Cast<IEdge>().Select(e=>(ICurve)e.GetCurve())
                    .Where(c=>c.IsCircle()).Select(c=>(double[])c.CircleParams).Where(c=>Math.Abs(c[6]-.006)<1e-8).ToArray();
                facts["offsetModel"]=string.Join("|",arcs.Select(c=>string.Format(System.Globalization.CultureInfo.InvariantCulture,"{0:F3},{1:F3}",1000*c[0],1000*c[1])));
                foreach(double y in new[]{-.010,.010})
                    Check(arcs.Count(c=>Math.Abs(c[0]-.015)<1e-8 && Math.Abs(c[1]-y)<1e-8)==2,"offsetModelCenters");
            }
            if(!fromPart)Check(model.Save3(1,ref err,ref warn) && err==0 && warn==0,"slotModelSave");
            doc=app.OpenDoc6(file,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && doc.GetPathName()==file,"slotChangedOpen");
            doc.ForceRebuild3(false);
            var layout=new PlateViews((IDrawingDoc)doc);
            var updated=new SlotDimensions(layout.Main,Visible(layout.Main));
            Check(updated.Count==(tripleSlot?3:dual?2:1) && updated.Ends.All(e=>{
                var c=(double[])((ICurve)e.GetCurve()).CircleParams;
                return Math.Abs(c[6]-(tripleSlot && c[0]>.025?.004:dual && c[0]<-.010?.005:.006))<1e-8;
            }),"slotChangedEnds");
            if(dual){
                var centers=updated.Ends.Select(e=>(double[])((ICurve)e.GetCurve()).CircleParams).ToArray();
                foreach(var xy in new[]{new[]{parallelSlot?-13:-25,parallelSlot?10:-10},new[]{-13,-10},new[]{offsetSlot?15:0,-10},new[]{offsetSlot?15:0,10}})
                    Check(centers.Count(c=>Math.Abs(c[0]*1000-xy[0])<1e-6 &&
                        Math.Abs(c[1]*1000-xy[1])<1e-6)==1,"fixedCenters");
                if(tripleSlot){
                    foreach(int y in new[]{-10,10})
                        Check(centers.Count(c=>Math.Abs(c[0]-RightSlotX)<1e-8 && Math.Abs(c[1]*1000-y)<1e-6)==1,"rightCenters");
                    facts["fixedRight"]="8";
                }
                facts[parallelSlot?"fixedLeft":"fixedHorizontal"]="10";
            }
            Check(!updated.Width(app,doc,false),"slotLinkedWidth");
            VerifySlot(doc,layout.Main,true);
            Check(!layout.Thickness(doc,false) && layout.Iso.GetDisplayMode2()==1,"slotSidePreserved");
            Save(doc,Path.Combine(folder,"wider.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            if(fromPart){
                using(var stream=new FileStream(part,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using(var buf=new MemoryStream()){
                    stream.CopyTo(buf);
                    Check(!File.Exists(source) && buf.ToArray().SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"initial.SLDPRT"))),"slotPartIntact");
                }
                facts["slotSource"]="unchanged";
            }else Check(input.SequenceEqual(File.ReadAllBytes(source)),"slotInputUnchanged");
            Check(delivery.SequenceEqual(File.ReadAllBytes(file)),"slotDrawingsUnchanged");
            facts["linkedSlot"]="10->12";
        }
        void VerifySlot(IModelDoc2 doc,IView read,bool mixed){
            var before=Signature(read);
            var dirty=doc.GetSaveFlag();
            var after=new SlotDimensions(read,Visible(read).ToArray());
            Check(!after.Width(app,doc,true),"repeatWidth");
            for(int k=0;k<2;k++){
                facts["axis"+k]=String.Join(",",PlateCoordinates.Axis(read,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3)));
                Check(PlateCoordinates.MatchesAxis(app,read,k,after.Datum[k],after.Locations(k),after.Datum,after.Far),"slotRecheck"+k);
            }
            var report=SheetReview.Read((IDrawingDoc)doc);
            if(mixed){
                if(after.Stepped){
                    PlateViews.CheckRearEdges(read);
                    BoreNotes.Verify(read,true,after);
                    Check(BoreNotes.Fill(doc,read,(double[])read.GetOutline(),.42,.297,.75,opening:after)==0,"repeatPanel");
                    var labels=PlateCoordinates.All(read).Where(d=>d.IsHoleCallout()).Select(d=>
                        BoreNotes.Label(d).Replace("贯穿","THRU").Replace("反面","REAR")).ToArray();
                    Check(labels.Length==3 && after.Holes.Length==5 && after.Rear,"panelNotes");
                    facts["panelNotes"]=string.Join("|",labels);
                }else{
                    var group=new ThroughHoles(read,after.Holes,after);
                    group.Verify(true);
                    Check(group.Fill(doc,(double[])read.GetOutline(),.42,.297,.75)==0,"repeatSlotHoles");
                }
                if(after.IsWindow){
                    var radius=PlateCoordinates.All(read).Single(d=>d.Type2==(int)SolidWorks.Interop.swconst.swDimensionType_e.swRadialDimension);
                    facts["radiusStyle"]=radius.GetBrokenLeader2().ToString();
                    facts["radiusAngle"]=DisplayReader.Read(radius).Text.First().RawAngle.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    facts["windowLabel"]=string.Concat(DisplayReader.Read(radius).Text.Select(t=>t.Text)).Replace(" ","").Replace("贯穿","THRU");
                    Check(Math.Abs(radius.GetDimension2(0).SystemValue-.004)<1e-8 && facts["axis0"]=="0,15,26,54,65" &&
                        facts["axis1"]==(after.Stepped?"0,9,15,25,35,41,50":"0,9,35,41,50") && report.Count==(after.Stepped?18:14) && report.Findings.Count==0,"windowSheet");
                }else if(tripleSlot){
                    Check(after.Count==3 && facts["axis0"]==(closeSlot?"0,15,27,55,70":"0,15,27,55,73") && facts["axis1"]=="0,15,35,50" &&
                        report.Count==15 && report.Findings.Count==0,"tripleSlotSheet");
                    facts["slotCount"]="3";
                }else if(after.Count==2){
                    Check(facts["axis0"]==(offsetSlot?"0,15,27,55":"0,15,27,40") && facts["axis1"]=="0,15,35,50" &&
                        report.Count==13 && report.Findings.Count==0,"dualSlotSheet");
                    facts["slotCount"]="2";
                }else Check(facts["axis0"]=="0,15,40,65" && facts["axis1"]=="0,15,35,50" &&
                    report.Count==12 && report.Findings.Count==0,"mixedSlotSheet");
                var note=PlateCoordinates.All(read).Single(d=>d.IsHoleCallout() && (!after.Stepped || BoreNotes.Label(d)=="<MOD-DIAM>6贯穿"));
                facts["slotHoles"]=BoreNotes.Label(note).Replace("贯穿","THRU");
                var ann=(IAnnotation)note.GetAnnotation();
                var edge=((object[])ann.GetAttachedEntities3()).OfType<IEdge>().Single();
                var anchor=(double[])((ICurve)edge.GetCurve()).CircleParams;
                Check(Math.Abs(anchor[0]+.025)<1e-8 && ((double[])ann.GetPosition())[0]<.086,"slotLeader");
                facts["leaderX"]="15";
            }else Check(facts["axis0"]=="0,28,52,80" && facts["axis1"]=="0,25" && report.Count==9 && report.Findings.Count==0,"slotSheet");
            Check(dirty==doc.GetSaveFlag() && Signature(read)==before,"slotRepeat");
            facts["slotRepeat"]="unchanged";
        }
    }
}
