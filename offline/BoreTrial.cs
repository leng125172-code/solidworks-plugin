using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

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
        void CutBores(IModelDoc2 part){
            void Cut(int sign,double depth,params double[][] circles){
                part.ClearSelection2(true);
                var body=(IBody2)((object[])((IPartDoc)part).GetBodies2(0,false))[0];
                var face=((object[])body.GetFaces()).Cast<IFace2>()
                    .Where(f=>((ISurface)f.GetSurface()).IsPlane() && ((double[])f.Normal)[2]*sign>.999)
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
                        var point=(IMathPoint)math.CreatePoint(new[]{c[0]*.001,c[1]*.001,sign>0?.008:0});
                        var p=(double[])((IMathPoint)point.MultiplyTransform(transform)).ArrayData;
                        Check(Math.Abs(p[2])<1e-8 && sm.CreateCircleByRadius(p[0],p[1],0,c[2]*.0005)!=null,"cutCircle"+sign);
                    }
                }finally{sm.AddToDB=old;}
                sm.InsertSketch(true);
                var cut=part.FeatureManager.FeatureCut3(true,false,false,0,0,depth*.001,0,
                    false,false,false,false,0,0,false,false,false,false,false,true,true,false,false,false,0,0,false);
                Check(cut!=null,"cut"+sign+"x"+depth);
            }
            Cut(1,3,new double[]{-27,13,8},new double[]{-10,13,8},new double[]{-27,-13,10},new double[]{10,-13,4});
            Cut(1,4,new double[]{27,13,8});
            Cut(-1,3,new double[]{10,13,8});
            part.ForceRebuild3(false);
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
                facts["note"+i++]=BoreNotes.Label(note).Replace("反面","REAR").Replace("贯穿","THRU");
            }
            Check(true,"verify");
            BoreNotes.Verify(v);
            var report=SheetReview.Read(drawing);
            facts["issues"]=report.Findings.Count.ToString();
            Check(report.Count==7 && report.Findings.Count==0,"reviewBores");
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
            facts["changedPair"]="4->5";
        }
    }
}
