using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;
using SolidWorks.Interop.swconst;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void SeedBores(ISketchManager sm){
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                foreach(int x in new[]{-27,-10,10,27})
                    Check(sm.CreateCircleByRadius(x*.001,.013,0,.002)!=null,"upper");
                foreach(int x in new[]{-27,-10})
                    Check(sm.CreateCircleByRadius(x*.001,-.013,0,.002)!=null,"lower");
            }finally{sm.AddToDB=old;}
        }
        void CutBores(IModelDoc2 part,bool panel=false,bool axial=false,bool twelve=false){
            double draft=0,ledge=0;
            void Cut(int sign,double depth,params double[][] circles){
                part.ClearSelection2(true);
                var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false))[0];
                var face=((object[])body.GetFaces()).Cast<IFace2>()
                    .Where(f=>((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]*sign>.999)
                    .Where(f=>ledge==0 || Math.Abs(((double[])((ISurface)f.GetSurface()).PlaneParams)[5]-ledge)<1e-8)
                    .OrderByDescending(f=>f.GetArea()).First();
                Check(((IEntity)face).Select4(false,null),"selectFace"+sign);
                var sm=part.SketchManager;
                sm.InsertSketch(true);
                Check(sm.ActiveSketch!=null,"activeFace");
                var transform=sm.ActiveSketch.ModelToSketchTransform;
                var math=(IMathUtility)app.GetMathUtility();
                var old=sm.AddToDB;
                try{
                    sm.AddToDB=true;
                    foreach(var c in circles){
                        var point=(IMathPoint)math.CreatePoint(new[]{c[0]*.001,c[1]*.001,sign>0?(ledge>0?ledge:twelve?.020:.008):0});
                        var p=(double[])((IMathPoint)point.MultiplyTransform(transform)).ArrayData;
                        Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,c[2]*.0005)!=null,"cutCircle"+sign);
                    }
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                var cut=part.FeatureManager.FeatureCut3(true,false,false,0,0,depth*.001,0,
                    draft>0,false,false,false,draft,0,false,false,false,false,false,true,true,false,false,false,0,0,false);
                Check(cut!=null,"cut"+sign+"x"+depth);
            }
            if(twelve){
                Cut(1,21,new double[]{15,75,8},new double[]{105,75,7},new double[]{15,45,7},
                    new double[]{45,45,7},new double[]{75,45,6},new double[]{15,15,8});
                Cut(1,12,new double[]{45,75,10},new double[]{75,75,8});
                Cut(1,14,new double[]{105,15,8});
                draft=59*Math.PI/180;
                ledge=.008;
                Cut(1,4/Math.Tan(draft),new double[]{75,75,8});
                ledge=.006;
                Cut(1,4/Math.Tan(draft),new double[]{105,15,8});
                ledge=0;draft=0;
                Cut(1,5,new double[]{105,75,13});
                Cut(-1,5,new double[]{15,45,13});
                Cut(1,10,new double[]{75,45,10});
                Cut(1,4,new double[]{75,45,15},new double[]{105,15,14});
                draft=Math.PI/4;
                Cut(1,3.5,new double[]{45,45,14});
                ledge=.016;
                Cut(1,3,new double[]{105,15,14});
                ledge=0;
                draft=Math.Atan(.05);
                Cut(1,21,new double[]{105,45,10});
                return;
            }
            if(axial){
                // In memory only, on the owned part after closing the association test.
                Cut(1,1,new double[]{27,13,12});
                draft=Math.PI/4;
                Cut(1,2.5,new double[]{-10,-13,8});
                part.ForceRebuild3(false);
                return;
            }
            if(panel){
                Cut(1,3,new double[]{-25,10,10},new double[]{-25,-10,10});
                Cut(-1,3,new double[]{25,10,10},new double[]{25,-10,10});
                part.ForceRebuild3(false);
                return;
            }
            Cut(1,3,new double[]{-27,13,8},new double[]{-10,13,8},new double[]{-27,-13,10},new double[]{10,-13,4});
            Cut(1,4,new double[]{27,13,8});
            Cut(-1,3,new double[]{10,13,8});
            part.ForceRebuild3(false);
        }
        void CheckNeighbor(IModelDoc2 doc,PlateViews layout,IDisplayDimension note,string folder){
            var drawing=(IDrawingDoc)doc;
            var neighbors=ViewEnvelope.Others(layout,layout.Main);
            var side=neighbors.Single(e=>e.Name==layout.Side.Name);
            var iso=neighbors.Single(e=>e.Name==layout.Iso.Name);
            var own=new ViewEnvelope(layout.Main);
            Check(Math.Abs(side.Right-side.Left-8)<.01 && Math.Abs(side.Top-side.Bottom-50)<.01 &&
                Math.Abs((side.Left+side.Right)/2-284.4)<.01 && Math.Abs(own.Right-own.Left-80)<.01,
                "projectSolid");
            var ann=(IAnnotation)note.GetAnnotation();
            var origin=(double[])ann.GetPosition();
            var label=BoreNotes.Label(note);
            var name=note.GetNameForSelection();
            var fixedItems=layout.All.SelectMany(PlateCoordinates.All).Where(d=>d.GetNameForSelection()!=name).ToList();
            Check(fixedItems.Count==6,"neighborObstacles");
            void Move(double x,double y){
                Check(ann.SetPosition2(x/1000,y/1000,origin[2]),"neighborMove");
                doc.ForceRebuild3(false);
            }
            void Over(ViewEnvelope e){
                Move((e.Left+e.Right)/2,(e.Bottom+e.Top)/2);
                var shot=DisplayReader.Read(note);
                var t=shot.Text.First();
                var pos=(double[])ann.GetPosition();
                Move(pos[0]*1000+(e.Left+e.Right)/2-1000*(t.RawPosition[0]+t.RawWidth/2),
                     pos[1]*1000+(e.Bottom+e.Top)/2-1000*(t.RawPosition[1]+t.RawHeight/2));
                var report=SheetReview.Read(drawing);
                var i=report.Findings.FindIndex(f=>f.Contains(name) && f.EndsWith(" → "+e.Name,StringComparison.Ordinal));
                Check(report.ForeignText==1 && i>=0 && report.Targets[i].Length==1 &&
                    ((IDisplayDimension)report.Targets[i][0].GetSpecificAnnotation()).GetNameForSelection()==name,
                    "locateForeignText");
            }
            Over(iso);
            facts["isoConflict"]="located";
            Move(side.Right+16,(side.Top+side.Bottom)/2);
            var crossed=SheetReview.Read(drawing);
            Check(crossed.ForeignLines==1 && crossed.ForeignText==0,"foreignLineOnly");
            facts["sideLine"]="located";
            Over(side);
            Save(doc,Path.Combine(folder,"neighbor-hit.pdf"));
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            var before=(double[])ann.GetPosition();
            var blocked=new SheetZones(w*1000,h*1000,0,new[]{new ReservedArea{name="test",width=w*1000,height=h*1000}});
            Check(CalloutPlacement.TryPlace(doc,note,fixedItems,own.Box,w*1000,h*1000,.5,out int attempts,blocked,neighbors)
                ==CalloutPlacement.Result.NeedsReview && attempts==20,"neighborNoRoom");
            var back=(double[])ann.GetPosition();
            Check(Math.Abs(back[0]-before[0])<1e-6 && Math.Abs(back[1]-before[1])<1e-6 &&
                SheetReview.Read(drawing).ForeignText==1,"neighborRollback");
            facts["neighborNoRoom"]="restored";
            Check(CalloutPlacement.TryPlace(doc,note,fixedItems,own.Box,w*1000,h*1000,.5,out attempts,null,neighbors)
                ==CalloutPlacement.Result.Placed,"neighborPlace");
            var clear=SheetReview.Read(drawing,null,.5);
            Check(clear.Findings.Count==0 && BoreNotes.Label(note)==label,"neighborClear");
            var adjusted=(double[])ann.GetPosition();
            double moved=1000*Math.Sqrt(Math.Pow(adjusted[0]-before[0],2)+Math.Pow(adjusted[1]-before[1],2));
            facts["neighborMoveMm"]=Math.Round(moved,3).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Check(moved>0 && moved<29.99,"neighborShorterMove");
            Save(doc,Path.Combine(folder,"neighbor-clear.pdf"));
            facts["sideConflict"]="resolved";
            Move(origin[0]*1000,origin[1]*1000);
            Check(SheetReview.Read(drawing).Findings.Count==0,"restoreNote");
        }
        void BoreTrial(ref IModelDoc2 doc,IView v,string folder,double x,double y,string mode){
            bool menu=mode!="bores";
            facts["fixtureId"]=Path.GetFileName(folder);
            var items=BoreReader.Read(v);
            facts["classified"]=String.Join(";",items.OrderByDescending(b=>b.Y).ThenBy(b=>b.X)
                .Select(b=>string.Join(",",b.X,b.Y,b.Size.Type,b.Size.Face,b.Size.Pilot,b.Size.Outer,b.Size.Depth)));
            Check(items.Length==7 && items.GroupBy(b=>b.Size).Count()==6,"readGroups");
            var model=(IModelDoc2)v.ReferencedDocument;
            var names=(string[])model.GetModelViewNames();
            var drawing=(IDrawingDoc)doc;
            var elevation=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[4],menu ? .353 : x+.15,y,0);
            var iso=drawing.CreateDrawViewFromModelView3(model.GetPathName(),names[7],menu ? .353 : x+.15,menu ? .104 : y-.068,0);
            Check(elevation!=null && iso!=null,"views");
            elevation.ScaleDecimal=v.ScaleDecimal;iso.ScaleDecimal=menu ? .8 : .5;
            // Seed the installed fixture before saving the engineer's original.
            if(product!=null && mode=="stepped")PlateViews.ShowSideEdges(elevation);
            ConfigureNewIso(iso);
            doc.ForceRebuild3(false);
            var layout=new PlateViews(drawing);
            if(menu){
                var source=Path.Combine(folder,"demo.SLDDRW");
                doc.ClearSelection2(true);
                Check(v.SelectEntity(Side(Visible(v),1,true),false),"topEdge");
                Check(doc.AddHorizontalDimension2(x,y+.082,0)!=null,"seedWidth");
                doc.ClearSelection2(true);
                var common=items.Single(b=>b.Size.Type==BoreGeometry.Kind.Through);
                BoreNotes.Add(doc,v,common,1,x-.125,y-.092);
                Save(doc,source);
                facts["protected"]=PlateCoordinates.All(v).Count.ToString();
                if(mode=="stepcontrol" || mode=="stepload"){
                    Check(facts["protected"]=="2" && layout.All.Count==3 &&
                        File.Exists(source) && !doc.GetSaveFlag() &&
                        !Directory.Exists(Path.Combine(folder,"demo-复核")) &&
                        !Directory.GetFiles(folder,"*.pdf",SearchOption.AllDirectories).Any(),"seedOnly");
                    facts["seedOnly"]="three views, no command";
                    return;
                }
                DraftTrial(doc,v,source,folder,mode!="stepcoords",true,true,previewOnly:mode=="stepdrain" || mode=="steppending" || mode=="stepnotes" || mode=="steppreview" || mode=="stepcoords",control:mode);
                return;
            }
            PlateViews.ShowRearEdges(v);
            doc.ForceRebuild3(false);
            Check(layout.Thickness(doc,true),"sideThickness");
            var positions=layout.Positions();
            int i=0;
            foreach(var group in items.GroupBy(b=>b.Size)){
                var b=group.OrderBy(q=>q.X).First();
                var dx=b.X<0?-.087:.085;
                var dy=b.Y>0?.036:-.037;
                if(b.Size.Face==BoreGeometry.Side.Rear){dx=.027;dy=.070;}
                if(b.Size.Type==BoreGeometry.Kind.Through){dx=-.025;dy=-.068;}
                Check(true,"label"+b.Size.Face+b.Size.Type);
                var note=BoreNotes.Add(doc,v,b,group.Count(),x+dx,y+dy);
                // Generated fixture only. Keep row definitions separate from display values.
                string Text(swDimensionTextParts_e part)=>(note.GetText((int)part)??"").Replace("反面","REAR").Replace("贯穿","THRU");
                facts["definition"+i]=Text(swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition)+"|"+
                    Text(swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                facts["affixes"+i]=Text(swDimensionTextParts_e.swDimensionTextPrefixDefinition)+"|"+
                    Text(swDimensionTextParts_e.swDimensionTextSuffixDefinition);
                var vars=note.GetHoleCalloutVariables() as object[] ?? Array.Empty<object>();
                facts["variables"+i]=String.Join(";",vars.Cast<ICalloutVariable>().Select(variable=>
                    variable.VariableName+":"+variable.Type+":"+variable.VariableType+":"+
                    (variable is ICalloutLengthVariable l?l.Length.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"-")));
                facts["base"+i]=note.GetDimension2(0).SystemValue.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
                var edge=((object[])((IAnnotation)note.GetAnnotation()).GetAttachedEntities3()).OfType<IEdge>().Single();
                var walls=((object[])edge.GetTwoAdjacentFaces2()).OfType<IFace2>().Where(f=>((ISurface)f.GetSurface()).IsCylinder());
                facts["wall"+i]=String.Join(",",walls.Select(f=>(f.GetFeature() as IFeature)?.GetTypeName2()??"unknown"));
                facts["match"+i]=BoreNotes.ReadCut(note,edge,
                    note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition),
                    note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition))
                    .Matches(b.Size,group.Count(),BoreNotes.Label(note),
                        note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition),
                        note.GetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition)).ToString();
                facts["note"+i++]=BoreNotes.Label(note).Replace("反面","REAR").Replace("贯穿","THRU");
            }
            Check(true,"verify");
            BoreNotes.Verify(v);
            var report=SheetReview.Read(drawing);
            facts["issues"]=report.Findings.Count.ToString();
            Check(report.Count==7 && report.Findings.Count==0,"reviewBores");
            CheckNeighbor(doc,layout,PlateCoordinates.All(v).Single(n=>BoreNotes.Label(n).EndsWith("<HOLE-DEPTH>3") &&
                !BoreNotes.Label(n).Contains("<HOLE-SPOT>")),folder);
            var path=Path.Combine(folder,"bores.SLDDRW");
            Save(doc,path);
            Save(doc,Path.Combine(folder,"bores.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            int err=0,warn=0;
            doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0 && warn==0,"reopenBores");
            var after=new PlateViews((IDrawingDoc)doc);
            Check(positions.SequenceEqual(after.Positions()) && PlateCoordinates.All(after.Iso).Count==0,"viewsKept");
            facts["isoReopened"]=after.Iso.GetDisplayMode2().ToString();
            Check(facts["isoReopened"]=="1","isoHidden");
            PlateViews.CheckRearEdges(after.Main);
            Check(!after.Thickness(doc,false),"thicknessKept");
            BoreNotes.Verify(after.Main);
            Check(SheetReview.Read((IDrawingDoc)doc).Findings.Count==0,"afterRead");
            facts["reopened"]="6+1+0";
            app.CloseDoc(doc.GetTitle());doc=null;
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(model.GetPathName()==Path.Combine(folder,"demo.SLDPRT") &&
                app.IActiveDoc2.GetPathName()==model.GetPathName(),"ownedBoreFixture");
            // Preserve the actual saved part before Save3 changes the pilot pair.
            // Archive beside the drawing under its original basename on the host.
            string partPath=model.GetPathName();
            string before=Path.Combine(folder,"before");
            Check(!Directory.Exists(before) && !model.GetSaveFlag(),"beforeBoreSnapshot");
            Directory.CreateDirectory(before);
            var snapshot=Path.Combine(before,"demo.SLDPRT");
            File.Copy(partPath,snapshot);
            facts["beforePartHash"]=LayeredHash(snapshot);
            Check(LayeredHash(partPath)==facts["beforePartHash"],"beforePartBytes");
            facts["beforeDrawingHash"]=LayeredHash(path);
            facts["beforePdfHash"]=LayeredHash(Path.Combine(folder,"bores.pdf"));
            facts["hitPdfHash"]=LayeredHash(Path.Combine(folder,"neighbor-hit.pdf"));
            facts["clearPdfHash"]=LayeredHash(Path.Combine(folder,"neighbor-clear.pdf"));
            var feature=(IFeature)model.FirstFeature();
            while(feature!=null && feature.GetTypeName2()!="ProfileFeature")feature=(IFeature)feature.GetNextFeature();
            Check(feature!=null && feature.Select2(false,0),"pilotProfile");
            model.EditSketch();
            var arcs=((object[])model.SketchManager.ActiveSketch.GetSketchSegments()).OfType<ISketchArc>().Where(a=>{
                var center=(ISketchPoint)a.GetCenterPoint2();
                return center.X<0 && center.Y>0 && Math.Abs(a.GetRadius()-.002)<1e-8;
            }).ToArray();
            Check(arcs.Length==2 && arcs.All(a=>a.SetRadius(.0025)),"resizePair");
            model.SketchManager.InsertSketch(true);
            model.ForceRebuild3(false);
            Check(model.Save3(1,ref err,ref warn) && err==0,"savePair");
            doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"reopenPair");
            doc.ForceRebuild3(false);
            var changed=new PlateViews((IDrawingDoc)doc);
            var notes=PlateCoordinates.All(changed.Main).Select(BoreNotes.Label).ToList();
            Check(notes.Count(n=>n.StartsWith("2X<MOD-DIAM>5贯穿",StringComparison.Ordinal))==1,"linkedPilot");
            BoreNotes.Verify(changed.Main);
            Check(ReferenceEquals(changed.Main.ReferencedDocument,model) &&
                SheetReview.Read((IDrawingDoc)doc).Findings.Count==0,"changedBoreReview");
            Save(doc,Path.Combine(folder,"updated.SLDDRW"));
            Save(doc,Path.Combine(folder,"updated.pdf"));
            facts["afterPartHash"]=LayeredHash(partPath);
            facts["afterDrawingHash"]=LayeredHash(Path.Combine(folder,"updated.SLDDRW"));
            facts["afterPdfHash"]=LayeredHash(Path.Combine(folder,"updated.pdf"));
            Check(facts["afterPartHash"]!=facts["beforePartHash"] &&
                facts["afterDrawingHash"]!=facts["beforeDrawingHash"] &&
                facts["afterPdfHash"]!=facts["beforePdfHash"] &&
                LayeredHash(path)==facts["beforeDrawingHash"],"changedBoreBytes");
            facts["changedPair"]="4->5";
            app.CloseDoc(doc.GetTitle());doc=null;
            app.ActivateDoc3(model.GetTitle(),false,2,ref err);
            Check(ReferenceEquals(app.IActiveDoc2,model) && model.GetPathName()==Path.Combine(folder,"demo.SLDPRT"),"ownedAxial");
            CutBores(model,axial:true);
            var body=(IBody2)((object[])((IPartDoc)model).GetBodies2(0,false))[0];
            var axes= BoreReader.ReadProfiles(body);
            var step=axes.Single(a=>a.X==27 && a.Y==13);
            var cone=axes.Single(a=>a.X==-10 && a.Y==-13);
            var s=step.Profile;var c=cone.Profile;
            Check(axes.Length==7 && s.Type==HoleProfile.Shape.Stepped && !s.Rear && s.Through &&
                s.Walls.Select(a=>a.A).SequenceEqual(new double[]{12,8,4}) &&
                s.Walls.Select(a=>a.End).SequenceEqual(new double[]{1,4,8}),"stepProfile");
            Check(c.Type==HoleProfile.Shape.Countersink && c.Through && !c.Rear &&
                c.Walls[0].A==8 && c.Walls[0].B==4 && c.Walls[0].End==2 &&
                Math.Abs(c.EntryAngle-90)<.001,"coneProfile");
            foreach(var axis in new[]{step,cone}){
                try{BoreGeometry.ForCallout(axis);Check(false,"unsafeSimplification");}
                catch(InvalidDataException ex) when(ex.Message.StartsWith("H25 ",StringComparison.Ordinal)){}
            }
            facts["axialStep"]="12/8/4@1/4/8";
            facts["axialCone"]="8/4@90";
            facts["axialGuard"]="H25x2";
        }
    }
}
