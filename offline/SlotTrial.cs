using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void SeedSlot(ISketchManager sm){
            var old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                Check(sm.CreateLine(-.012,.005,0,.012,.005,0)!=null &&
                    sm.Create3PointArc(.012,.005,0,.012,-.005,0,.017,0,0)!=null &&
                    sm.CreateLine(.012,-.005,0,-.012,-.005,0)!=null &&
                    sm.Create3PointArc(-.012,-.005,0,-.012,.005,0,-.017,0,0)!=null,"slotSeed");
            }finally{sm.AddToDB=old;}
        }
        void SlotTrial(ref IModelDoc2 doc,IView v,string folder,double x,double y){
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
            foreach(var edge in Visible(v).Where(e=>((ICurve)e.GetCurve()).IsCircle())){
                var cp=edge.GetCurveParams3();
                var c=(double[])((ICurve)edge.GetCurve()).CircleParams;
                var mid=(double[])edge.Evaluate2((cp.UMinValue+cp.UMaxValue)/2,0);
                var ax=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                var bx=(double[])((IVertex)edge.GetEndVertex()).GetPoint();
                facts["arc"+Math.Sign(c[0])]=string.Join(",",new[]{ax[0],ax[1],bx[0],bx[1],c[0],c[1],mid[0],mid[1],cp.UMinValue,cp.UMaxValue});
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
            DraftTrial(doc,v,file,folder,false,true,slot:true);
        }
        void VerifySlot(IModelDoc2 doc,IView read){
            var before=Signature(read);
            var dirty=doc.GetSaveFlag();
            var after=new SlotDimensions(read,Visible(read).ToArray());
            Check(!after.Width(app,doc,true),"repeatWidth");
            for(int k=0;k<2;k++){
                facts["axis"+k]=String.Join(",",PlateCoordinates.Axis(read,k).Select(d=>Math.Round(d.GetDimension2(0).SystemValue*1000,3)));
                Check(PlateCoordinates.MatchesAxis(app,read,k,after.Datum[k],after.Ends),"slotRecheck"+k);
            }
            var report=SheetReview.Read((IDrawingDoc)doc);
            Check(facts["axis0"]=="0,28,52" && facts["axis1"]=="0,25" && report.Count==8 && report.Findings.Count==0,"slotSheet");
            Check(dirty==doc.GetSaveFlag() && Signature(read)==before,"slotRepeat");
            facts["slotRepeat"]="unchanged";
        }
    }
}
