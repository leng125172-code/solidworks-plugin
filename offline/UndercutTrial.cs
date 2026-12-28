using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool GrooveMode(string mode)=>mode=="teeslot" || mode=="partteeslot" ||
            mode=="dovetail" || mode=="partdovetail";

        void BuildUndercut(IModelDoc2 part,bool tee){
            Check(part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) && String.IsNullOrEmpty(part.GetPathName()) &&
                ((((IPartDoc)part).GetBodies2(0,false) as object[])?.Length??0)==0,"grooveBlank");
            int planes=0;
            var plane=(IFeature)part.FirstFeature();
            while(plane!=null){
                if(plane.GetTypeName2()=="RefPlane" && ++planes==3)break;
                plane=(IFeature)plane.GetNextFeature();
            }
            Check(plane!=null && plane.Select2(false,0),"grooveRightPlane");
            var sm=part.SketchManager;
            sm.InsertSketch(true);
            var transform=sm.ActiveSketch.ModelToSketchTransform;
            var math=(IMathUtility)app.GetMathUtility();
            double[] Local(double y,double z){
                var v=(IMathPoint)math.CreatePoint(new[]{0d,y*.001,z*.001});
                var a=(double[])((IMathPoint)v.MultiplyTransform(transform)).ArrayData;
                Check(Math.Abs(a[2])<1e-8,"groovePlane");
                return a;
            }
            double d=6+8/Math.Sqrt(3);
            var points=new List<double[]>{Local(-20,0),Local(-20,16)};
            points.AddRange(tee?
                new[]{Local(-5,16),Local(-5,10),Local(-10,10),Local(-10,5),Local(10,5),Local(10,10),Local(5,10),Local(5,16)}:
                new[]{Local(-6,16),Local(-d,8),Local(d,8),Local(6,16)});
            points.Add(Local(20,16));points.Add(Local(20,0));
            bool old=sm.AddToDB;
            try{
                sm.AddToDB=true;
                for(int i=0;i<points.Count;i++){
                    var a=points[i];var b=points[(i+1)%points.Count];
                    Check(sm.CreateLine(a[0],a[1],0,b[0],b[1],0)!=null,"grooveLine");
                }
            }finally{sm.AddToDB=old;}
            sm.InsertSketch(true);
            Check(part.FeatureManager.FeatureExtrusion2(true,false,false,0,0,.066,0,false,false,false,false,
                0,0,false,false,false,false,true,true,true,0,0,false)!=null,"grooveExtrude");
            part.ClearSelection2(true);
            var bodies=(object[])((IPartDoc)part).GetBodies2(0,false);
            var p=UndercutReader.Read((IBody2)bodies.Single());
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-5;
            Check(p!=null && p.Tee==tee && Near(p.X1-p.X0,66) && Near(p.Y0,-20) && Near(p.Y1,20) &&
                Near(p.Z0,0) && Near(p.Z1,16) && Near(p.Center,0) && Near(p.Opening,tee?10:12) &&
                Near(p.Bottom,tee?20:2*d) && Near(p.Depth,tee?11:8) && Near(p.NeckDepth,tee?6:0) &&
                Near(p.Angle,tee?0:60),"grooveProfile");
            facts["grooveModel"]=tee?"G02":"G03";
        }

        void CheckUndercutPreview(IModelDoc2 original,string folder,bool tee){
            var doc=app.IActiveDoc2;
            Check(doc is IDrawingDoc && !ReferenceEquals(original,doc) &&
                Directory.GetFiles(folder,"SWDraft-*.SLDDRW").Single()==doc.GetPathName(),"grooveCopy");
            var drawing=(IDrawingDoc)doc;
            var views=new PlateViews(drawing,allowSections:true);
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            Check(Math.Abs(w-.420)<1e-6 && Math.Abs(h-.297)<1e-6 && views.All.Count==4 &&
                views.Iso!=null && views.Side!=null && Math.Abs(views.Main.ScaleDecimal-2)<1e-7 &&
                Math.Abs(views.Side.ScaleDecimal-2)<1e-7 && views.All.All(v=>
                ((IModelDoc2)v.ReferencedDocument).GetPathName()==Path.Combine(folder,"demo.SLDPRT")),"grooveViews");
            int angles=0;
            string Values(IView v,params int[] expected){
                var lengths=new List<int>();
                foreach(var mark in PlateCoordinates.All(v)){
                    var ann=(IAnnotation)mark.GetAnnotation();
                    Check(!ann.IsDangling() && ann.GetAttachedEntities3() is object[] refs &&
                        refs.Length>0 && refs.All(e=>e is IEdge),"grooveReferences");
                    double value=mark.GetDimension2(0).SystemValue;
                    if(mark.Type2==(int)swDimensionType_e.swAngularDimension){
                        Check(!tee && ReferenceEquals(v,views.Side) && Math.Abs(value-Math.PI/3)<1e-7,"grooveAcuteAngle");
                        angles++;
                    }else{
                        double mm=value*1000;
                        Check(Math.Abs(mm-Math.Round(mm))<1e-5,"grooveLength");
                        lengths.Add((int)Math.Round(mm));
                    }
                }
                lengths.Sort();
                Check(lengths.SequenceEqual(expected),"grooveValues");
                return String.Join(",",lengths);
            }
            facts["grooveFront"]=Values(views.Main,tee?10:12,tee?15:14,40,66);
            facts["grooveSide"]=Values(views.Side,tee?new[]{6,11,16,20}:new[]{8,16});
            Values(views.Iso);
            var model=(IPartDoc)views.Main.ReferencedDocument;
            var groove=UndercutReader.Read((IBody2)((object[])model.GetBodies2(0,false)).Single());
            var area=Probe.VerifyGrooveCut(views,groove);
            Check(Math.Abs(area-(tee?480:640-96-64/Math.Sqrt(3)))<1e-5,"grooveSection");
            facts["grooveSectionMm2"]=area.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture);
            Check(angles==(tee?0:1),"grooveAngles");
            facts["grooveAngle"]=angles==0?"none":"60";
            facts["grooveViews"]=views.All.Count.ToString();
            facts["grooveAssociations"]="checked";
        }
    }
}
