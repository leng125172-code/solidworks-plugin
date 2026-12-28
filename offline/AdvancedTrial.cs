using System;
using System.IO;
using SWOffline.Layout;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        void Advanced(ref IModelDoc2 doc,IModelDoc2 part,string partPath,string drawing,string folder,string orientation,double x,double y,string format) {
            var path=Path.Combine(folder,"half.SLDDRW");
            doc=(IModelDoc2)app.NewDocument(drawing,0,0,0);
            Check(doc!=null,"halfDrawing");
            var dr=(IDrawingDoc)doc;
            var sheet=(ISheet)dr.GetCurrentSheet();
            sheet.SetTemplateName(format);
            Check(sheet.ReloadTemplate(false)==0,"halfFormat");
            facts["fixtureId"]=Path.GetFileName(folder);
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
            Save(doc,Path.Combine(folder,"half.pdf"));
            TestOverlap(doc,view,folder);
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

        void TestOverlap(IModelDoc2 doc,IView view,string folder){
            IDisplayDimension callout=null,target=null;
            var others=new System.Collections.Generic.List<IDisplayDimension>();
            for(var d=view.GetFirstDisplayDimension5() as IDisplayDimension;d!=null;d=d.GetNext5()){
                if(d.IsHoleCallout())callout=d;
                else {
                    others.Add(d);
                    if(Math.Abs(d.GetDimension2(0).SystemValue-.03)<1e-6)target=d;
                }
            }
            Check(callout!=null && target!=null,"layoutTargets");
            var ann=(IAnnotation)callout.GetAnnotation();
            var start=(double[])ann.GetPosition();
            var text=DisplayReader.Read(callout).Text.Single(t=>t.Text.Contains("TEST-THRU"));
            var other=DisplayReader.Read(target).Text.Single();
            var deltaX=other.RawPosition[0]-text.RawPosition[0];
            var deltaY=other.RawPosition[1]-text.RawPosition[1];
            int Hits(string label){
                var mark=new Mark(DisplayReader.Read(callout));
                var obstacles=others.Select(o=>new Mark(DisplayReader.Read(o))).ToList();
                Check(mark.Review.Count==0 && obstacles.All(m=>m.Review.Count==0),"readFootprints");
                int hits=obstacles.Count(m=>mark.TextHits(m,0));
                facts[label+"Text"]=hits.ToString();
                facts[label+"Lines"]=obstacles.Count(m=>mark.Crosses(m,0)||m.Crosses(mark,0)).ToString();
                return hits;
            }
            Check(Hits("clear")==0,"clearPair");
            Check(ann.SetPosition2(start[0]+deltaX,start[1]+deltaY,start[2]),"moveIntoOverlap");
            doc.ForceRebuild3(false);
            Check(Hits("overlap")>0,"detectOverlap");
            Save(doc,Path.Combine(folder,"overlap.pdf"));
            var bounds=(double[])view.GetOutline();
            var keepOut=new Footprint(new Point((bounds[0]+bounds[2])*500,(bounds[1]+bounds[3])*500),
                (bounds[2]-bounds[0])*1000,(bounds[3]-bounds[1])*1000,0);
            double w=0,h=0;
            ((ISheet)((IDrawingDoc)doc).GetCurrentSheet()).GetSize(ref w,ref h);
            int steps;
            var state=CalloutPlacement.TryPlace(doc,callout,others,keepOut,w*1000,h*1000,.5,out steps);
            facts["placement"]=state.ToString();
            facts["attempts"]=steps.ToString();
            Check(state==CalloutPlacement.Result.Placed && Hits("resolved")==0,"resolve");
            Save(doc,Path.Combine(folder,"resolved.pdf"));
            Check(CalloutPlacement.TryPlace(doc,callout,others,keepOut,w*1000,h*1000,.5,out steps)
                ==CalloutPlacement.Result.Unchanged && steps==0,"idempotent");
            var before=(double[])ann.GetPosition();
            Check(CalloutPlacement.TryPlace(doc,callout,others,keepOut,1,1,.5,out steps)
                ==CalloutPlacement.Result.NeedsReview && steps==10,"noRoom");
            var after=(double[])ann.GetPosition();
            Check(Math.Abs(before[1]-after[1])<1e-6 && Math.Abs(before[0]-after[0])<1e-6,"rollback");
            facts["noRoom"]="rolled-back";
            Check(SheetReview.Read((IDrawingDoc)doc).OutsideSheet==0,"initialSheetBounds");
            var drawing=(IDrawingDoc)doc;
            var seed=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline","templates.json");
            var profiles=new Profiles.ProfileStore(Probe.ProfilePath()).Load(seed);
            var profile=profiles.profiles.Single(p=>p.name==profiles.Default);
            var zones=Probe.MatchZones(drawing,profile);
            if(profile.name=="GB-A3"){
                Check(zones!=null,"matchFrame");
                // Place a local test obstacle halfway along an actual leader, clear of all text.
                // The drawing and the user's profile remain untouched by this check.
                var snapshot=DisplayReader.Read(callout);
                var textBoxes=others.Concat(new[]{callout}).SelectMany(d=>new Mark(DisplayReader.Read(d)).Text).ToArray();
                var middle=snapshot.Lines.Where(l=>l.Length==10)
                    .OrderByDescending(l=>Math.Pow(l[7]-l[4],2)+Math.Pow(l[8]-l[5],2))
                    .Select(l=>new Point((l[4]+l[7])*500,(l[5]+l[8])*500))
                    .Where(pt=>pt.X>1 && pt.Y>1 && pt.X<w*1000-1 && pt.Y<h*1000-1 &&
                        textBoxes.All(t=>!t.Conflicts(new Footprint(pt,1,1,0),profile.clearanceMm))).Take(1).ToArray();
                Check(middle.Length==1,"findLeaderProbe");
                var obstacle=new ReservedArea{name="引线测试区",x=middle[0].X-.5,y=middle[0].Y-.5,width=1,height=1};
                var lineZones=new SheetZones(w*1000,h*1000,0,new[]{obstacle});
                var lineReview=SheetReview.Read(drawing,lineZones,profile.clearanceMm);
                var key=SheetReview.Label(view,callout.GetNameForSelection());
                Check(lineReview.Findings.Any(s=>s.StartsWith("尺寸线或引线进入") &&
                    s.Contains(obstacle.name) && s.EndsWith(key,StringComparison.Ordinal)),"detectLeaderOnly");
                facts["leaderZone"]="line-only-detected";
                Check(Probe.MatchZones(drawing,profiles.profiles.Single(p=>p.name=="GB-A4"))==null,"rejectWrongFrame");
                Check(ann.SetPosition2(.300,.063,start[2]),"moveIntoTitle");
                doc.ForceRebuild3(false);
                var hit=SheetReview.Read(drawing,zones,profile.clearanceMm);
                Check(hit.ZoneHits==1 && hit.Findings.Any(s=>s.Contains("标题栏")),"detectTitle");
                Save(doc,Path.Combine(folder,"title-hit.pdf"));
                var result=CalloutPlacement.TryPlace(doc,callout,others,keepOut,w*1000,h*1000,profile.clearanceMm,out steps,zones);
                Check(result==CalloutPlacement.Result.Placed && SheetReview.Read(drawing,zones,profile.clearanceMm).ZoneHits==0,"avoidTitle");
                Save(doc,Path.Combine(folder,"title-clear.pdf"));
                facts["titleAvoidance"]="detected-and-placed";
            }
            Check(ann.SetPosition2(start[0],h+.015,start[2]),"moveOutsideSheet");
            doc.ForceRebuild3(false);
            var outside=SheetReview.Read((IDrawingDoc)doc);
            var index=outside.Findings.FindIndex(s=>s.StartsWith("尺寸文字超出纸边",StringComparison.Ordinal));
            Check(outside.OutsideSheet==1 && index>=0 && outside.Targets[index].Length==1 &&
                ((IDisplayDimension)outside.Targets[index][0].GetSpecificAnnotation()).GetNameForSelection()
                ==callout.GetNameForSelection(),"locateOutsideSheet");
            facts["outsideSheet"]="one-callout";
            Check(ann.SetPosition2(start[0],start[1],start[2]),"restorePosition");
            doc.ForceRebuild3(false);
            Check(Hits("restored")==0,"checkRestore");
            Check(SheetReview.Read((IDrawingDoc)doc).OutsideSheet==0,"restoreSheetBounds");
            facts["sheetBoundsRestored"]="yes";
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
