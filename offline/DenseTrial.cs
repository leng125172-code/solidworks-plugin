using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        List<IDisplayDimension> Group(IView view){
            var all=new List<IDisplayDimension>();
            for(IDisplayDimension d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5())all.Add(d);
            return all.OrderBy(d=>d.GetDimension2(0).SystemValue).ToList();
        }

        void InspectRow(IView view,string label,int axis){
            var dims=Group(view);
            var marks=dims.Select(d=>new Mark(DisplayReader.Read(d))).ToList();
            var vals=dims.Select(d=>d.GetDimension2(0).SystemValue*1000).ToArray();
            facts[label+"Values"]=String.Join(",",vals.Select(v=>Math.Round(v,3)));
            Check(vals.Length==7 && vals.Select((v,i)=>Math.Abs(v-(i==0?0:15+5*i))<.001).All(ok=>ok),"rowValues");
            Check(dims.All(d=>!((IAnnotation)d.GetAnnotation()).IsDangling()),"rowAssociation");
            Check(marks.All(m=>m.Review.Count==0),"rowMarks");
            int hits=0,lines=0;
            for(int i=0;i<marks.Count;i++)
                for(int j=0;j<i;j++){
                    if(marks[i].TextHits(marks[j],.25))hits++;
                    if(marks[i].Crosses(marks[j],0)||marks[j].Crosses(marks[i],0))lines++;
                }
            facts[label+"Hits"]=hits.ToString();
            facts[label+"Lines"]=lines.ToString();
            facts[label+"Jogs"]=dims.Count(d=>d.Jogged).ToString();
            facts[label+"Positions"]=String.Join(",",dims.Select(d=>Math.Round(((double[])((IAnnotation)d.GetAnnotation()).GetPosition())[axis]*1000,2)));
        }

        void Dense(ref IModelDoc2 doc,string path,string folder,double x,double y,int axis){
            var prefix=axis==0?"":"y-";
            int err=0,warn=0;
            var source=File.ReadAllBytes(path);
            doc=app.OpenDoc6(path,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"openExisting");
            var view=Views((IDrawingDoc)doc).Single();
            var edges=(object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,(int)swViewEntityType_e.swViewEntityType_Edge);
            IEdge datum=null;
            var circles=new SortedDictionary<double,IEdge>();
            foreach(IEdge e in edges){
                var curve=(ICurve)e.GetCurve();
                if(curve.IsCircle())circles.Add(((double[])curve.CircleParams)[axis],e);
                if(!curve.IsLine())continue;
                var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
                if(Math.Abs(a[1-axis]-b[1-axis])>.049 && a[axis]<0)datum=e;
            }
            Check(datum!=null && circles.Count==6,"denseGeometry");
            doc.ClearSelection2(true);
            Check(view.SelectEntity(datum,false),"rowDatum");
            foreach(var hole in circles.Values)Check(view.SelectEntity(hole,true),"rowSelect");
            int code=doc.Extension.AddOrdinateDimension(axis==0?3:2,axis==0?x:x+.050,axis==0?y-.045:y,0);
            doc.SetPickMode();
            doc.ClearSelection2(true);
            facts[prefix+"rowCode"]=code.ToString();
            Check(code==0,"createRow");
            doc.ForceRebuild3(false);
            InspectRow(view,prefix+"native",axis);
            var dims=Group(view);
            foreach(var dim in dims.Skip(1))dim.Jogged=false;
            doc.ForceRebuild3(false);
            InspectRow(view,prefix+"tight",axis);
            Save(doc,Path.Combine(folder,prefix+"tight.pdf"));
            facts[prefix+"autoJog"]=dims[1].AutoJogOrdinate().ToString();
            doc.ForceRebuild3(false);
            InspectRow(view,prefix+"auto",axis);
            Save(doc,Path.Combine(folder,prefix+"auto.pdf"));
            var sheet=(ISheet)((IDrawingDoc)doc).GetCurrentSheet();
            double w=0,h=0;
            sheet.GetSize(ref w,ref h);
            Check(OrdinateLayout.Spread(doc,dims,axis,1,.75)=="review","noRoom");
            var state=OrdinateLayout.Spread(doc,dims,axis,(axis==0?w:h)*1000-10,.75);
            facts[prefix+"spread"]=state;
            InspectRow(view,prefix+"final",axis);
            Check(state=="adjusted" && OrdinateLayout.Spread(doc,dims,axis,(axis==0?w:h)*1000-10,.75)=="unchanged","spreadCheck");
            Save(doc,Path.Combine(folder,prefix+"spaced.pdf"));
            var output=Path.Combine(folder,prefix+"adjusted.SLDDRW");
            Save(doc,output);
            app.CloseDoc(doc.GetTitle());doc=null;
            doc=app.OpenDoc6(output,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"reopenAdjusted");
            InspectRow(Views((IDrawingDoc)doc).Single(),prefix+"reopen",axis);
            Check(source.SequenceEqual(File.ReadAllBytes(path)),"sourceChanged");
            facts[prefix+"source"]="unchanged";
            Check(facts[prefix+"tightHits"]!="0" && facts[prefix+"finalPositions"]==facts[prefix+"reopenPositions"],"rowPersistence");
            Check(facts[prefix+"reopenHits"]=="0" && facts[prefix+"reopenLines"]=="0","rowCollision");
        }
    }
}
