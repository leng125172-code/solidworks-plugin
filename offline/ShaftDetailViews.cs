using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        static IEnumerable<string> SectionLabels(PlateViews views)=>views.All
            .Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView)
            .Select(v=>((IDrSection)v.GetSection()).GetLabel());

        // Work in model millimetres measured from the projected stock corner.
        // Use the actual sketch transform in both directions, including its scale.
        Point TransformDetail(Point pt,IMathTransform transform){
            var math=(IMathUtility)application.GetMathUtility();
            var q=(IMathPoint)math.CreatePoint(new[]{pt.X*.001,pt.Y*.001,0d});
            var a=(double[])((IMathPoint)q.MultiplyTransform(transform)).ArrayData;
            return new Point(1000*a[0],1000*a[1]);
        }

        Dictionary<int,IView> ReadDetails(PlateViews views,ShaftDetail[] required,bool partial,List<DetailIndex> source=null){
            var found=new Dictionary<int,IView>();
            var labels=new HashSet<string>(SectionLabels(views).Select(s=>(s??"").Trim()),StringComparer.OrdinalIgnoreCase);
            var main=views.Main;
            var origin=LayerProject(main,LayerOrigin(main),new Point(0,0));
            var indices=main.GetDetailCircles() as object[]??Array.Empty<object>();
            Require(indices.Length==views.Details.Count,"J18 局部索引圆数量与局部视图不符。");
            foreach(var view in views.Details){
                var circle=(IDetailCircle)view.GetDetail();
                var label=circle.GetLabel();
                Require(ReferenceEquals(view.GetBaseView(),main) && !string.IsNullOrWhiteSpace(label) &&
                    indices.OfType<IDetailCircle>().Count(c=>c.GetLabel()==label && ReferenceEquals(c,circle))==1 &&
                    labels.Add(label.Trim()) && circle.GetDisplay()!=(int)swDetCircleShowType_e.swDetCircleDONTSHOW &&
                    !circle.NoOutline,"J18 局部视图母视图、索引或轮廓无效。");
                var items=circle.GetProfileItems() as object[];
                Require(items!=null && items.Length==1 && items[0] is ISketchArc &&
                    ((ISketchArc)items[0]).IsCircle()!=0,"J18 局部视图需要唯一的完整圆形范围。");
                var arc=(ISketchArc)items[0];
                var center=(ISketchPoint)arc.GetCenterPoint2();
                var pt=new Point(center.X*1000,center.Y*1000);
                var inverse=((ISketchSegment)items[0]).GetSketch().ModelToSketchTransform.IInverse();
                var sheet=TransformDetail(pt,inverse);
                var delta=TransformDetail(pt+new Point(arc.GetRadius()*1000,0),inverse)-sheet;
                int index=DetailLayout.Match(required,(sheet-origin)*(1/main.ScaleDecimal),
                    Math.Sqrt(delta.Dot(delta))/main.ScaleDecimal,view.ScaleDecimal,view.ModelToViewTransform.ArrayData as double[]);
                Require(!found.ContainsKey(index),"J18 同一槽肩出现重复放大视图。");
                found.Add(index,view);
                source?.Add(new DetailIndex(label,sheet,Math.Sqrt(delta.Dot(delta))));
            }
            Require(partial || found.Count==required.Length,"J18 局部视图缺失。");
            return found;
        }

        void AddShaftDetails(Draft d,PlateViews views,SheetZones zones,ShaftDetail[] required){
            var found=ReadDetails(views,required,true);
            if(found.Count==required.Length)return;
            var doc=d.Document;
            var drawing=(IDrawingDoc)doc;
            var main=views.Main;
            var origin=LayerOrigin(main);
            var labels=SectionLabels(views).Concat(views.Details.Select(v=>((IDetailCircle)v.GetDetail()).GetLabel())).ToList();
            var occupied=views.All.Select(v=>new ViewEnvelope(v).Box).ToList();
            foreach(var dim in views.All.SelectMany(PlateCoordinates.All)){
                var mark=new Mark(dim,DisplayReader.Read(dim));
                Require(mark.Review.Count==0,"J18 无法确认已有尺寸范围。");
                occupied.AddRange(mark.Text);occupied.AddRange(mark.Lines);
            }
            foreach(var target in required.Where(t=>!found.ContainsKey(t.Index))){
                var label=DetailLayout.NextLabel(labels);
                double size=2*target.Radius*target.Scale;
                var center=DetailLayout.Place(size,d.Profile.widthMm,d.Profile.heightMm,zones,d.Profile.clearanceMm,occupied);
                var sheet=LayerProject(main,origin,target.Local);
                Require(drawing.ActivateView(main.Name),"J18 无法激活主视图。");
                doc.ClearSelection2(true);
                try{
                    var transform=((ISketch)main.GetSketch()).ModelToSketchTransform;
                    var local=TransformDetail(sheet,transform);
                    var diff=TransformDetail(sheet+new Point(target.Radius*main.ScaleDecimal,0),transform)-local;
                    var sm=doc.SketchManager;
                    bool old=sm.AddToDB;
                    ISketchSegment circle;
                    try{
                        sm.AddToDB=true;
                        circle=sm.CreateCircleByRadius(local.X*.001,local.Y*.001,0,Math.Sqrt(diff.Dot(diff))*.001);
                    }finally{sm.AddToDB=old;}
                    doc.ClearSelection2(true);
                    Require(circle!=null && circle.Select4(false,null),"J18 局部索引圆选择失败。");
                    var view=drawing.CreateDetailViewAt4(center.X*.001,center.Y*.001,0,
                        (int)swDetViewStyle_e.swDetViewSTANDARD,target.Scale,1,label,
                        (int)swDetCircleShowType_e.swDetCircleCIRCLE,true,false,false,3) as IView;
                    Require(view!=null,"J18 局部视图创建失败。");
                    doc.ForceRebuild3(false);
                    Require(view.GetDetail() is IDetailCircle info && info.GetLabel()==label &&
                        Math.Abs(view.ScaleDecimal-target.Scale)<1e-7,"J18 局部视图标识或比例回读失败。");
                    occupied.Add(DetailLayout.Reserve(center,size));
                    occupied.Add(new ViewEnvelope(view).Box);
                    labels.Add(label);
                }finally{doc.ClearSelection2(true);drawing.ActivateView("");}
            }
        }
    }
}
