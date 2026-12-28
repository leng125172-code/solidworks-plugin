using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal sealed class PlateViews {
        internal readonly IView Main,Side,Iso,Back,Top;
        internal readonly List<IView> Details=new List<IView>();
        internal readonly List<IView> All=new List<IView>();
        static void Check(bool ok,string message){
            if(!ok)throw new InvalidDataException(message);
        }
        internal PlateViews(IDrawingDoc drawing,bool allowBack=false,bool allowSections=false,bool allowTop=false,bool allowDetails=false){
            Check(drawing.GetSheetCount()==1,"V01 请复核多页工程图。");
            var sheet=(IView)drawing.GetFirstView();
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView()){
                var m=(double[])v.ModelToViewTransform.ArrayData;
                // In a cropped detail the full model origin can lie off the sheet.
                Check(m!=null && m.Length>=13 && m.Take(13).All(Point.Finite) && m[12]>0 &&
                    (m[9]>0 || v.Type==(int)swDrawingViewTypes_e.swDrawingDetailView) && v.ReferencedDocument is IPartDoc,"V02 需已解析的零件视图。");
                if(v.Type==(int)swDrawingViewTypes_e.swDrawingDetailView){
                    Check(allowDetails && v.GetDetail() is IDetailCircle,"V03 请核对已有局部视图与母视图。");
                    Details.Add(v);
                    All.Add(v);
                    continue;
                }
                if(v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView){
                    Check(allowSections && v.GetSection() is IDrSection,"V03 请核对已有剖视及母视图。");
                    All.Add(v);
                    continue;
                }
                if(new[]{0,4,8}.All(i=>Math.Abs(m[i]-1)<1e-8) && Main==null)Main=v;
                else if(allowTop && Top==null && Math.Abs(m[0]-1)<1e-8 && Math.Abs(Math.Abs(m[5])-1)<1e-8 && Math.Abs(m[7]+m[5])<1e-8)Top=v;
                else if(allowBack && Back==null && Math.Abs(m[0]+1)<1e-8 && Math.Abs(m[4]-1)<1e-8 && Math.Abs(m[8]+1)<1e-8)Back=v;
                else if(Math.Abs(m[4]-1)<1e-8 && Math.Abs(Math.Abs(m[6])-1)<1e-8 &&
                    Math.Abs(m[2]+m[6])<1e-8 && Side==null)Side=v;
                else if(new[]{2,5,8}.All(i=>Math.Abs(Math.Abs(m[i])-1/Math.Sqrt(3))<.002) && Iso==null)Iso=v;
                else throw new InvalidDataException("V03 视图方向重复或无法判定，请人工核对。");
                All.Add(v);
            }
            Check(Main!=null && All.All(v=>ReferenceEquals(v.ReferencedDocument,Main.ReferencedDocument) &&
                v.ReferencedConfiguration==Main.ReferencedConfiguration),"V04 主视图缺失或模型配置不同。");
        }
        internal string[] Positions()=>All.Select(v=>v.Name+"|"+
            (Details.Contains(v)?((IDetailCircle)v.GetDetail()).GetLabel()+"|":"")+String.Join(",",((double[])v.ModelToViewTransform.ArrayData)
            .Take(13).Select(n=>Math.Round(n,8)))).OrderBy(x=>x).ToArray();

        internal static void ShowSideEdges(IView side){
            int mode=(int)swDisplayMode_e.swHIDDEN_GREYED;
            if(side.GetDisplayMode2()!=mode || side.GetUseParentDisplayMode())
                Check(side.SetDisplayMode4(false,mode,false,true,false),"侧视图隐藏线设置失败。");
            Check(side.GetDisplayMode2()==mode,"侧视图隐藏线未显示。");
        }

        internal static void ShowRearEdges(IView main){
            if(main.GetDisplayMode2()!=(int)swDisplayMode_e.swHIDDEN_GREYED)
                Check(main.SetDisplayMode4(false,(int)swDisplayMode_e.swHIDDEN_GREYED,false,true,false),
                    "V15 主视图无法显示背面孔口虚线。");
            CheckRearEdges(main);
        }
        internal static void CheckRearEdges(IView main){
            Check(main.GetDisplayMode2()==(int)swDisplayMode_e.swHIDDEN_GREYED,
                "V16 背面沉孔需要在主视图显示隐藏线。");
        }

        internal static void SetIsoLines(IView iso,bool visible){
            int mode=(int)(visible?swDisplayMode_e.swHIDDEN_GREYED:swDisplayMode_e.swHIDDEN);
            if(iso.GetDisplayMode2()!=mode || iso.GetUseParentDisplayMode())
                Check(iso.SetDisplayMode4(false,mode,false,true,false),"V13 轴测图显示模式设置失败。");
            Check(iso.GetDisplayMode2()==mode,"V14 轴测图显示模式与模板不一致。");
        }

        // Only use a real, projected model edge spanning the full plate thickness.
        internal bool Thickness(IModelDoc2 doc,bool create,List<Func<IDisplayDimension,bool>> verifiedPairs=null){
            if(Side==null)return false;
            var part=(IPartDoc)Main.ReferencedDocument;
            var bodies=(object[])part.GetBodies2((int)swBodyType_e.swSolidBody,false);
            Check(bodies.Length==1 && ((IModelDoc2)part).ConfigurationManager.ActiveConfiguration.Name==Main.ReferencedConfiguration,
                "V05 请核对板件实体和配置。");
            var points=((object[])((IBody2)bodies[0]).GetVertices()).Cast<IVertex>().Select(v=>(double[])v.GetPoint()).ToArray();
            double low=points.Min(p=>p[2]),high=points.Max(p=>p[2]);
            bool Full(IEdge edge){
                if(!((ICurve)edge.GetCurve()).IsLine())return false;
                var a=(double[])((IVertex)edge.GetStartVertex()).GetPoint();
                var b=(double[])((IVertex)edge.GetEndVertex()).GetPoint();
                return Math.Abs(a[0]-b[0])<1e-8 && Math.Abs(a[1]-b[1])<1e-8 &&
                    Math.Abs(Math.Min(a[2],b[2])-low)<1e-8 && Math.Abs(Math.Max(a[2],b[2])-high)<1e-8;
            }
            var current=PlateCoordinates.All(Side);
            if(verifiedPairs?.Count>0){
                // Exclude only the exact model references and values that
                // passed the layered checks. Any other side dimension stays.
                foreach(var verified in verifiedPairs)
                    Check(current.RemoveAll(d=>verified(d))==1,"V06 未能唯一核对侧视图槽尺寸。");
            }
            if(current.Count>0){
                Check(current.Count==1,"V06 侧视图存在多项尺寸，请手工核对板厚。");
                var d=current.Single();
                var ann=(IAnnotation)d.GetAnnotation();
                var targets=ann.GetAttachedEntities3() as object[];
                Check((verifiedPairs==null || verifiedPairs.Count==0 || (!d.GetOverride() && !d.IsHoleCallout() &&
                    (d.Type2==(int)swDimensionType_e.swLinearDimension || d.Type2==(int)swDimensionType_e.swHorLinearDimension))) &&
                    !ann.IsDangling() && targets!=null && targets.OfType<IEdge>().Any(Full) &&
                    Math.Abs(d.GetDimension2(0).SystemValue-(high-low))<1e-8,"V07 已有板厚关联不明确。");
                return false;
            }
            Check(create,"V08 侧视图板厚已缺失。");
            var edges=((object[])Side.GetVisibleEntities2(Side.RootDrawingComponent.Component,
                (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().Where(Full)
                .OrderByDescending(e=>((double[])((IVertex)e.GetStartVertex()).GetPoint())[1]).ToList();
            var box=(double[])Side.GetOutline();
            if(verifiedPairs?.Count>0){
                var frame=new ViewEnvelope(Side);
                box=new[]{frame.Left*.001,frame.Bottom*.001,frame.Right*.001,frame.Top*.001};
            }
            double w=0,h=0;
            ((ISheet)((IDrawingDoc)doc).GetCurrentSheet()).GetSize(ref w,ref h);
            Check(edges.Count>0 && box[3]+.025<h,"V09 侧视图缺少厚度边或上方空间不足。");
            doc.ClearSelection2(true);
            try{
                Check(Side.SelectEntity(edges[0],false) && doc.AddHorizontalDimension2((box[0]+box[2])/2,box[3]+.016,0)!=null,
                    "V10 板厚尺寸创建失败。");
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            Thickness(doc,false,verifiedPairs);
            return true;
        }
    }
}
