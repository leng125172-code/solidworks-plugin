using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void Advanced(ref IModelDoc2 doc,IModelDoc2 part,string partPath,string drawing,string folder,string orientation,double x,double y) {
            var path=Path.Combine(folder,"half.SLDDRW");
            doc=(IModelDoc2)app.NewDocument(drawing,0,0,0);
            Check(doc!=null,"halfDrawing");
            var dr=(IDrawingDoc)doc;
            var view=dr.CreateDrawViewFromModelView3(partPath,orientation,x,y,0);
            Check(view!=null,"halfView");
            view.ScaleDecimal=.5;
            doc.ForceRebuild3(false);
            Check(Math.Abs(view.ScaleDecimal-.5)<1e-6,"halfScale");
            var edges=(object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,(int)swViewEntityType_e.swViewEntityType_Edge);
            IEdge left=null,bottom=null,hole=null;
            foreach(IEdge e in edges) {
                var curve=(ICurve)e.GetCurve();
                if(curve.IsCircle())hole=e;
                if(!curve.IsLine())continue;
                var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                if(Math.Abs(a[0]-b[0])>.079 && a[1]<0)bottom=e;
                if(Math.Abs(a[1]-b[1])>.049 && a[0]<0)left=e;
            }
            Check(left!=null && bottom!=null && hole!=null,"halfGeometry");
            doc.ClearSelection2(true);
            Check(view.SelectEntity(hole,false),"calloutSelect");
            var callout=(IDisplayDimension)dr.AddHoleCallout2(x+.04,y+.035,0);
            Check(callout!=null && callout.IsHoleCallout(),"holeCallout");
            callout.SetText((int)swDimensionTextParts_e.swDimensionTextCalloutBelow,"TEST-THRU");
            doc.ClearSelection2(true);
            Check(view.SelectEntity(left,false) && view.SelectEntity(hole,true),"ordinateSelect");
            int code=doc.Extension.AddOrdinateDimension(3,x,y-.035,0);
            doc.SetPickMode();
            doc.ClearSelection2(true);
            facts["ordinateCode"]=code.ToString();
            Check(code==0,"ordinateCreate");
            Check(view.SelectEntity(bottom,false) && view.SelectEntity(hole,true),"verticalSelect");
            code=doc.Extension.AddOrdinateDimension(2,x+.035,y,0);
            doc.SetPickMode();
            doc.ClearSelection2(true);
            facts["verticalCode"]=code.ToString();
            Check(code==0,"verticalCreate");
            doc.ForceRebuild3(false);
            Save(doc,path);
            InspectHalf(view,10);
            app.CloseDoc(doc.GetTitle());doc=null;

            int err=0,warn=0;
            var active=(IModelDoc2)app.ActivateDoc3(part.GetTitle(),false,2,ref err);
            Check(active!=null && active.GetPathName()==partPath,"activeFixture");
            var feature=(IFeature)part.FirstFeature();
            while(feature!=null && feature.GetTypeName2()!="ProfileFeature")feature=(IFeature)feature.GetNextFeature();
            Check(feature!=null && feature.Select2(false,0),"profile");
            part.EditSketch();
            var sketch=part.SketchManager.ActiveSketch;
            Check(sketch!=null,"editProfile");
            var arcs=((object[])sketch.GetSketchSegments()).OfType<ISketchArc>().ToArray();
            Check(arcs.Length==1 && Math.Abs(arcs[0].GetRadius()-.005)<1e-7,"originalRadius");
            Check(arcs[0].SetRadius(.006),"resize");
            part.SketchManager.InsertSketch(true);
            part.ForceRebuild3(false);
            Check(part.Save3(1,ref err,ref warn) && err==0,"saveModifiedPart");
            doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"reopenHalf");
            doc.ForceRebuild3(false);
            InspectHalf(Views((IDrawingDoc)doc).Single(),12);
        }

        void InspectHalf(IView view,int diameter){
            var key="half"+diameter;
            Check(Math.Abs(view.ScaleDecimal-.5)<1e-6,"scalePersist");
            var offsets=new System.Collections.Generic.List<int>();
            int count=0;
            bool callout=false;
            for(IDisplayDimension d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5()){
                var shot=DisplayReader.Read(d);
                double mm=d.GetDimension2(0).SystemValue*1000;
                var label=key+"_"+(++count);
                facts[label]=d.Type2+" "+mm+" texts="+shot.Text.Count+" lines="+shot.Lines.Count+" "+String.Join(",",shot.Issues);
                Check(!((IAnnotation)d.GetAnnotation()).IsDangling(),"dangling");
                Check(shot.Issues.Count==0 && shot.Text.Count>0,"readHalf");
                if(d.IsHoleCallout()){
                    var first=shot.Text.Single(t=>t.Text.TrimStart().StartsWith(diameter.ToString(),StringComparison.Ordinal));
                    var second=shot.Text.Single(t=>t.Text.Trim()=="TEST-THRU");
                    double gap=(first.RawPosition[1]-second.RawPosition[1])*1000;
                    facts[key+"LineGapMm"]=Math.Round(gap,3).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    callout=Math.Abs(mm-diameter)<.001 && gap>1 && shot.Text.Any(t=>t.Text.Contains("<MOD-DIAM>"));
                }else{
                    Check((d.Type2==1 || d.Type2==7 || d.Type2==8) && Math.Abs(mm-Math.Round(mm))<.001,"ordinateType");
                    int value=(int)Math.Round(mm);
                    Check(shot.Text.Any(t=>t.Text.Trim()==value.ToString()),"ordinateText");
                    offsets.Add(value);
                }
            }
            offsets.Sort();
            facts[key+"OrdinateMm"]=String.Join(",",offsets);
            Check(count==5 && facts[key+"OrdinateMm"]=="0,0,30,50" && callout,key);
        }
    }
}
