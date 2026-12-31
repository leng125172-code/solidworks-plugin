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
                foreach(int x in new[]{35,90}){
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
                    }
                }
            }finally{
                if(Owned())app.CloseDoc(doc.GetTitle());
            }
        }
    }
}
