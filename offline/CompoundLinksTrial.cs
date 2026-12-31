using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        // Failure evidence only. After the installed command has returned to
        // our clean, isolated test part, query the raw CAD API on the same
        // solid. No second delivery, no edits to the part or saved drawing.
        void InspectCompoundLinks(IModelDoc2 part,string path,string template){
            bool Enabled()=>IsWindowEnabled(new IntPtr(((IFrame)app.Frame()).GetHWndx64()));
            if(!Enabled() || app.GetDocumentCount()!=1 || !ReferenceEquals(part,app.IActiveDoc2) ||
               part.GetPathName()!=path || part.GetSaveFlag() || part.ConfigurationManager.ActiveConfiguration.Name!="Plate" ||
               !facts.TryGetValue("partHash",out var hash) || LayeredHash(path)!=hash ||
               !facts.TryGetValue("fixtureId",out var id) || !Guid.TryParseExact(id,"N",out _) ||
               Path.GetFileName(Path.GetDirectoryName(path))!=id)return;
            var names=(string[])part.GetModelViewNames();
            var doc=app.NewDocument(template,0,0,0) as IModelDoc2;
            bool Owned()=>doc is IDrawingDoc && Enabled() && app.GetDocumentCount()==2 &&
                ReferenceEquals(doc,app.IActiveDoc2) && String.IsNullOrEmpty(doc.GetPathName()) &&
                ReferenceEquals(app.GetOpenDocumentByName(path),part);
            if(doc==null)return;
            try{
                if(!Owned() || Views((IDrawingDoc)doc).Any())return;
                var view=((IDrawingDoc)doc).CreateDrawViewFromModelView3(path,names[1],.15,.15,0);
                if(view==null || !ReferenceEquals(view.ReferencedDocument,part) || view.ReferencedConfiguration!="Plate")return;
                view.ScaleDecimal=.5;
                doc.ForceRebuild3(false);
                string Num(double x)=>BoreGeometry.Mm(x).ToString("0.######",CultureInfo.InvariantCulture);
                string Field(string value){
                    value=(value??"").Replace("完全贯穿","THRU").Replace("贯穿","THRU").Replace("深度","DEPTH")
                        .Replace("×","X").Replace("°","deg").Replace(" ","");
                    // Never persist arbitrary annotations, paths or feature names.
                    return Regex.IsMatch(value,@"\A(?:<[a-zA-Z0-9-]+>|[0-9.XMxH+-]|THRU|DEPTH|deg)*\z") &&
                        value.Length<=160?value:"other";
                }
                var solid=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
                var bores=BoreReader.ReadProfiles(solid).Select(a=>BoreGeometry.ForCallout(a,true)).ToArray();
                ModelHoleSchedule.Bind(part,"Plate",bores,null,out _);
                foreach(int x in new[]{35,90}){
                    var spec=bores.Single(b=>b.X==x && b.Y==30).Size;
                    IDisplayDimension mouth=null;
                    foreach(bool outer in new[]{true,false}){
                        if(!Owned())return;
                        var key="bm02Link"+(x==35?"T01":"T02")+(outer?"Mouth":"Pilot");
                        int z=outer?15:x==35?14:10;
                        int diameter=outer?(x==35?7:10):5;
                        bool Match(IEdge edge){
                            var curve=(ICurve)edge.GetCurve();
                            if(!curve.IsCircle() || edge.GetStartVertex()!=null)return false;
                            var c=(double[])curve.CircleParams;
                            return BoreGeometry.Mm(c[0])==x && BoreGeometry.Mm(c[1])==30 &&
                                BoreGeometry.Mm(c[2])==z && BoreGeometry.Mm(c[6]*2)==diameter;
                        }
                        var body=((object[])((IPartDoc)part).GetBodies2((int)swBodyType_e.swSolidBody,false)).Cast<IBody2>().Single();
                        var rim=((object[])body.GetEdges()).Cast<IEdge>().Single(Match);
                        var owners=((object[])rim.GetTwoAdjacentFaces2()).Cast<IFace2>().Select(f=>{
                            var feature=f.GetFeature() as IFeature;
                            var type=feature?.GetTypeName2();
                            if(type=="ICE")type=feature.GetTypeName();
                            return type=="HoleWzd"?"wizard":type=="Cut"||type=="CutExtrude"?"cut":"other";
                        });
                        facts[key+"Owners"]=String.Join("+",owners.OrderBy(o=>o));
                        doc.ClearSelection2(true);
                        IDisplayDimension note;
                        try{
                            if(!view.SelectEntity(rim,false)){facts[key]="not-selectable";continue;}
                            note=((IDrawingDoc)doc).AddHoleCallout2(x==35?.045:.26,outer?.225:.06,0) as IDisplayDimension;
                        }finally{doc.ClearSelection2(true);}
                        if(note==null){facts[key]="no-callout";continue;}
                        doc.ForceRebuild3(false);
                        var ann=(IAnnotation)note.GetAnnotation();
                        var refs=ann.GetAttachedEntities3() as object[];
                        facts[key]=!ann.IsDangling() && !note.GetOverride() && note.IsHoleCallout() &&
                            refs?.Length==1 && refs[0] is IEdge e && Match(e)?"linked":"wrong-reference";
                        string Text(swDimensionTextParts_e slot)=>Field(note.GetText((int)slot));
                        facts[key+"Rows"]=String.Join("|",Text(swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition),
                            Text(swDimensionTextParts_e.swDimensionTextPrefixDefinition),Text(swDimensionTextParts_e.swDimensionTextSuffixDefinition),
                            Text(swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition));
                        var variables=note.GetHoleCalloutVariables() as object[] ?? Array.Empty<object>();
                        facts[key+"Vars"]=String.Join(";",variables.Cast<ICalloutVariable>().Select(v=>
                            (Regex.IsMatch(v.VariableName??"",@"\A<?hw-[a-zA-Z0-9-]+>?\z")?v.VariableName:"other")+
                            ":"+v.Type+":"+v.VariableType+":"+(v is ICalloutLengthVariable l?Num(l.Length):"-")));
                        facts[key+"Base"]=Num(note.GetDimension2(0).SystemValue);
                        facts[key+"Display"]=Field(String.Concat(DisplayReader.Read(note).Text.Select(t=>t.Text)));
                        string Raw(swDimensionTextParts_e slot)=>note.GetText((int)slot)??"";
                        var head=Raw(swDimensionTextParts_e.swDimensionTextCalloutAboveDefinition);
                        var bottom=Raw(swDimensionTextParts_e.swDimensionTextCalloutBelowDefinition);
                        var label=BoreNotes.Label(note);
                        bool verified=facts[key]=="linked" && !note.ShowParenthesis &&
                            (outer?BoreNotes.ReadCut(note,(IEdge)refs[0],head,bottom).CompoundSource(spec,head,bottom,label):
                            BoreGeometry.CompoundPilotSource(spec,BoreGeometry.Mm(note.GetDimension2(0).SystemValue),head,
                                Raw(swDimensionTextParts_e.swDimensionTextPrefixDefinition),
                                Raw(swDimensionTextParts_e.swDimensionTextSuffixDefinition),bottom,label));
                        facts[key+"Verified"]=verified?"verified":"rejected";
                        if(!verified)continue;
                        if(outer){mouth=note;continue;}
                        if(mouth==null || facts[key]!="linked")continue;
                        var tag="bm02Pair"+(x==35?"T01":"T02");
                        const int row=(int)swDimensionTextParts_e.swDimensionTextCalloutAbove;
                        const int prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                        // Check whether a single native note can consume both
                        // *live* sources and retain the thread when hidden.
                        note.SetText(row,"");
                        note.SetText(prefix,"<hw-threaddesc>");
                        mouth.SetText(row,"");
                        if(spec.EntryKind==HoleDesign.Entry.Protective)
                            mouth.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix,"");
                        doc.ForceRebuild3(false);
                        string Display(IDisplayDimension d)=>Field(String.Concat(DisplayReader.Read(d).Text.Select(t=>t.Text)));
                        facts[tag+"Sources"]=Display(note)+"|"+Display(mouth);
                        var outerAnn=(IAnnotation)mouth.GetAnnotation();
                        var innerAnn=(IAnnotation)note.GetAnnotation();
                        var outerEdge=(IEdge)((object[])outerAnn.GetAttachedEntities3()).Single();
                        var owner=((object[])outerEdge.GetTwoAdjacentFaces2()).Cast<IFace2>()
                            .Single(f=>!((ISurface)f.GetSurface()).IsPlane()).GetFeature() as IFeature;
                        var dims=new System.Collections.Generic.List<(string name,double value,bool angular)>();
                        if(owner==null){facts[tag]="no-owner";continue;}
                        for(var d=owner.GetFirstDisplayDimension() as IDisplayDimension;d!=null;
                            d=owner.GetNextDisplayDimension(d) as IDisplayDimension){
                            var dim=d.GetDimension2(0);
                            if(dim==null || dims.Count>=2){dims.Clear();break;}
                            dims.Add((dim.FullName,dim.SystemValue,d.Type2==(int)swDimensionType_e.swAngularDimension));
                        }
                        var expr=BoreGeometry.CompoundExpression(spec,note.GetNameForSelection(),
                            mouth.GetNameForSelection(),dims.ToArray());
                        if(expr==null){facts[tag]="invalid-cut-references";continue;}
                        doc.ClearSelection2(true);
                        if(!view.SelectEntity(outerEdge,false)){facts[tag]="not-selectable";continue;}
                        var pair=doc.InsertNote(expr) as INote;
                        doc.ClearSelection2(true);
                        if(pair==null){facts[tag]="no-note";continue;}
                        pair.IncludeDimPrefixSuffixTolerance=true;
                        var combined=(IAnnotation)pair.GetAnnotation();
                        combined.SetPosition2(x==35?.043:.252,.21,0);
                        innerAnn.Visible=(int)swAnnotationVisibilityState_e.swAnnotationHidden;
                        outerAnn.Visible=(int)swAnnotationVisibilityState_e.swAnnotationHidden;
                        doc.ForceRebuild3(false);
                        var targets=combined.GetAttachedEntities3() as object[];
                        bool same=targets?.Length==1 && targets[0] is IEdge target && app.IsSame(target,outerEdge)==1;
                        var data=combined.GetDisplayData() as IDisplayData;
                        string[] fragments=data==null?Array.Empty<string>():Enumerable.Range(0,data.GetTextCount())
                            .Select(i=>data.GetTextAtIndex(i)).ToArray();
                        facts[tag+"Rim"]=same?"same":"other";
                        facts[tag+"Leaders"]=combined.GetLeaderCount().ToString();
                        facts[tag+"Fragments"]=String.Join("|",fragments.Select(Field));
                        facts[tag]=same && !combined.IsDangling() && combined.GetLeaderCount()==1 &&
                            innerAnn.Visible==(int)swAnnotationVisibilityState_e.swAnnotationHidden &&
                            outerAnn.Visible==(int)swAnnotationVisibilityState_e.swAnnotationHidden &&
                            BoreGeometry.CompoundLinked(spec,expr,pair.PropertyLinkedText,fragments)?
                            "linked":"rejected";
                    }
                }
            }finally{
                if(Owned())app.CloseDoc(doc.GetTitle());
            }
        }
    }
}
