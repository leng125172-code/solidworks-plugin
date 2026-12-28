using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static IEdge[] Visible(IView v)=>((object[])v.GetVisibleEntities2(v.RootDrawingComponent.Component,
            (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().ToArray();
        static IEdge Side(IEdge[] edges,int axis,bool high=false)=>edges.Single(e=>{
            if(!((ICurve)e.GetCurve()).IsLine())return false;
            var a=(double[])((IVertex)e.GetStartVertex()).GetPoint();
            var b=(double[])((IVertex)e.GetEndVertex()).GetPoint();
            return Math.Abs(a[axis]-b[axis])<1e-8 && (high?a[axis]>0:a[axis]<0);
        });
        static IEdge[] Holes(IEdge[] edges)=>edges.Where(e=>((ICurve)e.GetCurve()).IsCircle()).ToArray();
        static string Signature(IView view)=>String.Join("|",PlateCoordinates.All(view).Select(d=>{
            var p=(double[])((IAnnotation)d.GetAnnotation()).GetPosition();
            return d.GetNameForSelection()+" "+Math.Round(d.GetDimension2(0).SystemValue,8)+" "+Math.Round(p[0],6)+" "+Math.Round(p[1],6);
        }).OrderBy(s=>s));

        void Mixed(ref IModelDoc2 doc,IView view,string path,string folder,double x,double y,double w,double h,bool withNotes,bool draftOnly,bool installedHoles){
            var edges=Visible(view);
            Check(Holes(edges).Length==7,"sevenHoles");
            doc.ClearSelection2(true);
            Check(view.SelectEntity(Side(edges,1,true),false),"selectTop");
            var offset=Math.Max(.045,.025*view.ScaleDecimal+.023);
            Check(doc.AddHorizontalDimension2(x,y+offset,0)!=null,"seedWidth");
            doc.ClearSelection2(true);
            facts["seedX"]=PlateCoordinates.Fill(app,doc,view,0,Side(edges,0),Holes(edges),x,y-offset,w*1000-10);
            Check(facts["seedX"]=="created","seedX");
            Save(doc,path);
            if(installedHoles){
                // Reject incomplete coordinates first, then use the very same drawing for full delivery.
                var count=app.GetDocumentCount();
                DraftTrial(doc,view,path,folder,false,true,control:"installedCoordinates");
                Check(ReferenceEquals(doc,app.IActiveDoc2) && app.GetDocumentCount()==count &&
                    facts["delivery"]=="absent" && facts["draftSource"]=="unchanged","coordinateDiscard");
                facts.Remove("delivery");
                facts.Remove("draftSource");
                facts["coordinateDiscard"]="original-active-no-export";
            }
            DraftTrial(doc,view,path,folder,withNotes,true);
            if(withNotes || draftOnly)return;
            app.CloseDoc(doc.GetTitle());doc=null;
            var source=File.ReadAllBytes(path);
            var copy=Path.Combine(folder,"combined.SLDDRW");
            File.Copy(path,copy);
            int err=0,warn=0;
            doc=app.OpenDoc6(copy,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"openCopy");
            view=new PlateViews((IDrawingDoc)doc).Main;
            edges=Visible(view);
            var before=Signature(view);
            facts["protected"]=PlateCoordinates.All(view).Count.ToString();
            Check(facts["protected"]=="8","existingCount");
            facts["existingX"]=PlateCoordinates.Fill(app,doc,view,0,Side(edges,0),Holes(edges),x,y-offset,w*1000-10);
            Check(facts["existingX"]=="present" && before==Signature(view),"skipExisting");
            var datum=new[]{Side(edges,0),Side(edges,1)};
            var far=new[]{Side(edges,0,true),Side(edges,1,true)};
            string FillY(IModelDoc2 drawing)=>PlateCoordinates.Fill(app,drawing,view,1,datum[1],Holes(edges),x+.111,y,h*1000-10,
                datumEdges:datum,farEdges:far);
            facts["missingY"]=FillY(doc);
            Check(facts["missingY"]=="created","fillY");
            var holes=Holes(edges);
            var unchanged=Signature(view);
            var subset=holes.Where(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[0])>1e-8);
            Check(PlateCoordinates.Fill(app,doc,view,0,Side(edges,0),subset,x,y-.045,w*1000-10)=="review" &&
                Signature(view)==unchanged,"incomplete");
            facts["mismatch"]="review";
            var after=Signature(view);
            Check(before.Split('|').All(s=>after.Split('|').Contains(s)),"preserve");
            Check(FillY(doc)=="present" && Signature(view)==after,"rerun");
            var layout=new PlateViews((IDrawingDoc)doc);
            var positions=layout.Positions();
            var notes=new ThroughHoles(view,holes);
            Check(notes.Fill(doc,(double[])view.GetOutline(),w,h,.75)==2,"addCallouts");
            Check(layout.Thickness(doc,true),"addPlateThickness");
            after=Signature(view);
            Check(before.Split('|').All(s=>after.Split('|').Contains(s)),"preserveWithHoles");
            var all=PlateCoordinates.All(view);
            Check(all.Count==18 && all.All(d=>!((IAnnotation)d.GetAnnotation()).IsDangling()),"combinedCount");
            facts["count"]=all.Count.ToString();
            facts["clear"]=OrdinateLayout.IsClear(all,.25).ToString();
            Check(facts["clear"]=="True","combinedCollision");
            Check(doc.Save3(1,ref err,ref warn) && err==0,"saveCopy");
            Save(doc,Path.Combine(folder,"combined.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            doc=app.OpenDoc6(copy,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"reopenCopy");
            view=new PlateViews((IDrawingDoc)doc).Main;
            Check(Signature(view)==after && OrdinateLayout.IsClear(PlateCoordinates.All(view),.25),"persistCombined");
            var loaded=new PlateViews((IDrawingDoc)doc);
            Check(loaded.All.Count==3 && positions.SequenceEqual(loaded.Positions()) &&
                !loaded.Thickness(doc,false) && loaded.Side.GetDisplayMode2()==1 &&
                loaded.Iso.GetDisplayMode2()==1 && PlateCoordinates.All(loaded.Iso).Count==0,"combinedViews");
            new ThroughHoles(view,Holes(Visible(view))).Verify(true);
            facts["combinedViews"]="preserved";
            var reopened=PlateCoordinates.All(view).Where(d=>d.IsHoleCallout()).ToList();
            Check(reopened.Count==2,"holeCount");
            foreach(var c in reopened){
                var parts=DisplayReader.Read(c).Text.Select(t=>t.Text).ToList();
                var value=c.GetDimension2(0).SystemValue*1000;
                var diameter=(int)Math.Round(value);
                Check(Math.Abs(diameter-value)<.001 && (diameter==3 || diameter==5),"holeValue");
                var count=Holes(Visible(view)).Count(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[6]*2000-value)<.001);
                var text=String.Concat(parts).Replace(" ","");
                Check(text.Contains("<MOD-DIAM>"+diameter) && (count==1 || text.StartsWith(count+"x",StringComparison.Ordinal)),"holeDisplay");
                facts["diameter"+diameter]=count.ToString();
            }
            Check(facts["diameter3"]=="6" && facts["diameter5"]=="1","holeGroups");
            var review=SheetReview.Read((IDrawingDoc)doc);
            facts["reviewed"]=review.Count.ToString();
            facts["findings"]=review.Findings.Count.ToString();
            Check(review.Count==19 && review.Findings.Count==0,"review");
            Check(source.SequenceEqual(File.ReadAllBytes(path)),"sourceMutation");
            facts["source"]="unchanged";
        }
    }
}
