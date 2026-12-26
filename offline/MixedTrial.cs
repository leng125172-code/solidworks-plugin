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

        void Mixed(ref IModelDoc2 doc,IView view,string path,string folder,double x,double y,double w,double h,bool withNotes,bool multiple,bool draftOnly){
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
            DraftTrial(doc,view,path,folder,withNotes,multiple);
            if(withNotes || draftOnly)return;
            app.CloseDoc(doc.GetTitle());doc=null;
            var source=File.ReadAllBytes(path);
            var copy=Path.Combine(folder,"combined.SLDDRW");
            File.Copy(path,copy);
            int err=0,warn=0;
            doc=app.OpenDoc6(copy,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"openCopy");
            view=Views((IDrawingDoc)doc).Single();
            edges=Visible(view);
            var before=Signature(view);
            facts["protected"]=PlateCoordinates.All(view).Count.ToString();
            Check(facts["protected"]=="8","existingCount");
            facts["existingX"]=PlateCoordinates.Fill(app,doc,view,0,Side(edges,0),Holes(edges),x,y-offset,w*1000-10);
            Check(facts["existingX"]=="present" && before==Signature(view),"skipExisting");
            facts["missingY"]=PlateCoordinates.Fill(app,doc,view,1,Side(edges,1),Holes(edges),x+.05,y,h*1000-10);
            Check(facts["missingY"]=="created","fillY");
            var holes=Holes(edges);
            var unchanged=Signature(view);
            var subset=holes.Where(e=>Math.Abs(((double[])((ICurve)e.GetCurve()).CircleParams)[0])>1e-8);
            Check(PlateCoordinates.Fill(app,doc,view,0,Side(edges,0),subset,x,y-.045,w*1000-10)=="review" &&
                Signature(view)==unchanged,"incomplete");
            facts["mismatch"]="review";
            var after=Signature(view);
            Check(before.Split('|').All(s=>after.Split('|').Contains(s)),"preserve");
            Check(PlateCoordinates.Fill(app,doc,view,1,Side(edges,1),Holes(edges),x+.05,y,h*1000-10)=="present" && Signature(view)==after,"rerun");
            foreach(var hole in holes.OrderByDescending(e=>((double[])((ICurve)e.GetCurve()).CircleParams)[6])
                .GroupBy(e=>Math.Round(((double[])((ICurve)e.GetCurve()).CircleParams)[6],6))){
                var edge=hole.OrderBy(e=>((double[])((ICurve)e.GetCurve()).CircleParams)[1]).First();
                doc.ClearSelection2(true);
                Check(view.SelectEntity(edge,false),"selectCallout");
                var callout=(IDisplayDimension)((IDrawingDoc)doc).AddHoleCallout2(x-.053,y+(hole.Count()==1?.027:-.015),0);
                Check(callout!=null && callout.IsHoleCallout(),"addCallout");
                doc.ClearSelection2(true);
                doc.ForceRebuild3(false);
                if(hole.Count()>1){
                    int prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                    callout.SetText(prefix,hole.Count()+" x "+callout.GetText(prefix));
                    doc.ForceRebuild3(false);
                }
                facts["hole"+hole.Count()]=String.Join("/",DisplayReader.Read(callout).Text.Select(t=>t.Text));
            }
            after=Signature(view);
            Check(before.Split('|').All(s=>after.Split('|').Contains(s)),"preserveWithHoles");
            var all=PlateCoordinates.All(view);
            Check(all.Count==17 && all.All(d=>!((IAnnotation)d.GetAnnotation()).IsDangling()),"combinedCount");
            facts["count"]=all.Count.ToString();
            facts["clear"]=OrdinateLayout.IsClear(all,.25).ToString();
            Check(facts["clear"]=="True","combinedCollision");
            Check(doc.Save3(1,ref err,ref warn) && err==0,"saveCopy");
            Save(doc,Path.Combine(folder,"combined.pdf"));
            app.CloseDoc(doc.GetTitle());doc=null;
            doc=app.OpenDoc6(copy,3,1,"",ref err,ref warn);
            Check(doc!=null && err==0,"reopenCopy");
            view=Views((IDrawingDoc)doc).Single();
            Check(Signature(view)==after && OrdinateLayout.IsClear(PlateCoordinates.All(view),.25),"persistCombined");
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
            Check(review.Count==17 && review.Findings.Count==0,"review");
            Check(source.SequenceEqual(File.ReadAllBytes(path)),"sourceMutation");
            facts["source"]="unchanged";
        }
    }
}
