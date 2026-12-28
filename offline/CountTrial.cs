using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Add a seventh small hole sharing existing X and Y values. A check
        // based on ordinate count alone would miss this change.
        void CountChange(IModelDoc2 part,string folder){
            var file=Path.Combine(folder,"demo-复核","demo-复核.SLDDRW");
            var bytes=File.ReadAllBytes(file);
            int err=0,warn=0;
            app.ActivateDoc3(part.GetTitle(),false,2,ref err);
            Check(app.IActiveDoc2.GetPathName()==Path.Combine(folder,"demo.SLDPRT"),"ownedPart");
            var feature=(IFeature)part.FirstFeature();
            while(feature!=null && feature.GetTypeName2()!="ProfileFeature")feature=(IFeature)feature.GetNextFeature();
            Check(feature!=null && feature.Select2(false,0),"selectPlateSketch");
            part.EditSketch();
            var sketch=part.SketchManager;
            Check(sketch.ActiveSketch!=null,"activePlateSketch");
            var old=sketch.AddToDB;
            try{
                sketch.AddToDB=true;
                Check(sketch.CreateCircleByRadius(-.015,.015,0,.0015)!=null,"addSharedHole");
            }finally{sketch.AddToDB=old;}
            sketch.InsertSketch(true);
            part.ForceRebuild3(false);
            Check(part.Save3(1,ref err,ref warn) && err==0,"saveAddedHole");
            var doc=app.OpenDoc6(file,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"readChangedModel");
            try{
                doc.ForceRebuild3(false);
                var layout=new PlateViews((IDrawingDoc)doc);
                var v=layout.Main;
                Check(layout.All.Count==3 && layout.Side!=null && layout.Iso!=null &&
                    Math.Abs(v.ScaleDecimal-2)<1e-8 && Math.Abs(layout.Side.ScaleDecimal-2)<1e-8 &&
                    Math.Abs(layout.Iso.ScaleDecimal-.8)<1e-8 && layout.Iso.GetDisplayMode2()==1 &&
                    !layout.Thickness(doc,false),"changedHoleViews");
                facts["holeScales"]="2/2/0.8";
                var edges=Visible(v);
                var holes=Holes(edges);
                Check(holes.Length==8 && holes.Count(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[6]-.0015)<1e-8)==7,"newCount");
                var datum=new[]{Side(edges,0),Side(edges,1)};
                var far=new[]{Side(edges,0,true),Side(edges,1,true)};
                for(int k=0;k<2;k++)Check(PlateCoordinates.MatchesAxis(app,v,k,datum[k],holes,datum,far),"sameCoordinates");
                var groups=new ThroughHoles(v,holes);
                bool refused=false;
                try{groups.Verify(true);}
                catch(InvalidDataException ex){refused=ex.Message.Contains("7 个孔");}
                Check(refused,"staleQuantityBlocked");
                facts["countChange"]="6->7 rejected";
                var before=Signature(v);
                var dirty=doc.GetSaveFlag();
                DispatchReview("关闭",staleCount:true);
                Check(before==Signature(v) && dirty==doc.GetSaveFlag(),"countMenuReadonly");
                facts["countReview"]="H10 7 readonly";
            }finally{app.CloseDoc(doc.GetTitle());}
            Check(bytes.SequenceEqual(File.ReadAllBytes(file)),"noStaleWrite");
            facts["changedDrawing"]="unchanged";
        }
    }
}
