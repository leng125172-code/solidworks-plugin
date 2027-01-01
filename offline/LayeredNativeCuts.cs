using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        // Normalize every section against its own parent sketch, including retained cuts.
        internal static double[] SectionLineOnSheet(IView main,IDrSection section)=>LayeredCutCheck.SheetLine(
            section.GetLineInfo() as double[],((ISketch)main.GetSketch()).ModelToSketchTransform.IInverse().ArrayData as double[]);

        static double[] LayerOrigin(IView main){
            var part=(IPartDoc)main.ReferencedDocument;
            return LayeredReader.Bounds((IBody2)((object[])part.GetBodies2(0,false)).Single(),-1);
        }

        static Point LayerProject(IView main,double[] origin,Point local){
            var m=(double[])main.ModelToViewTransform.ArrayData;
            return new Point(m[9]*1000+(origin[0]*1000+local.X)*m[12],
                m[10]*1000+(origin[1]*1000+local.Y)*m[12]);
        }

        static LayeredCutLayout[] ExistingLayerCuts(PlateViews views,LayeredPlate plate){
            var actual=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            if(actual.Length==0)return null;
            var origin=LayerOrigin(views.Main);
            var cuts=LayeredSections.Read(plate);
            var pinned=new LayeredCutLayout[cuts.Length];
            foreach(var v in actual){
                var section=(IDrSection)v.GetSection();
                var data=SectionLineOnSheet(views.Main,section);
                bool Match(LayeredSections c){
                    try{
                        LayeredCutCheck.Line(data,LayerProject(views.Main,origin,c.Start),LayerProject(views.Main,origin,c.End));
                        return true;
                    }catch(System.IO.InvalidDataException){return false;}
                }
                var hits=Enumerable.Range(0,cuts.Length).Where(i=>Match(cuts[i])).ToArray();
                Require(ReferenceEquals(v.GetBaseView(),views.Main) && hits.Length==1 && pinned[hits[0]]==null,
                    "G64 已有剖视无法唯一对应主视图剖切线，请核对 "+v.Name);
                int index=hits[0];
                var m=(double[])v.ModelToViewTransform.ArrayData;
                bool horizontal=Math.Abs(m[7])>.5;
                LayeredCutCheck.Orientation(cuts[index],m,horizontal,v.ScaleDecimal);
                LayeredHatches.Verify(v,cuts[index],plate.Thickness,origin);
                var box=new ViewEnvelope(v);
                pinned[index]=LayeredCutLayout.Pinned(new Point((box.Left+box.Right)/2,(box.Top+box.Bottom)/2),
                    v.ScaleDecimal,horizontal,section.GetLabel());
            }
            return pinned;
        }

        void AddLayerCuts(IModelDoc2 doc,IView main,LayeredPlate plate,LayeredCutLayout[] plan){
            var cuts=LayeredCutCheck.Required(plate,plan);
            AddNativeCuts(doc,main,cuts,plan);
        }

        void AddNativeCuts(IModelDoc2 doc,IView main,LayeredSections[] cuts,LayeredCutLayout[] plan,string singleLabel=null){
            if(cuts.Length==0)return;
            Require(cuts.Length==plan.Length && cuts.Length<=26 && (singleLabel==null || cuts.Length==1),"G63 横剖布局与切面数不符。");
            var drawing=(IDrawingDoc)doc;
            var origin=LayerOrigin(main);
            var math=(IMathUtility)application.GetMathUtility();
            for(int i=0;i<cuts.Length;i++){
                var cut=cuts[i];var target=plan[i];
                if(target.ExistingLabel!=null)continue;
                var u=(cut.End-cut.Start)*(1/cut.Length);
                var start=LayerProject(main,origin,cut.Start)-u*5;
                var end=LayerProject(main,origin,cut.End)+u*5;
                Require(drawing.ActivateView(main.Name),"G63 无法激活剖切母视图。");
                doc.ClearSelection2(true);
                try{
                    var transform=((ISketch)main.GetSketch()).ModelToSketchTransform;
                    double[] Local(Point sheetPoint){
                        var q=(IMathPoint)math.CreatePoint(new[]{sheetPoint.X*.001,sheetPoint.Y*.001,0d});
                        return (double[])((IMathPoint)q.MultiplyTransform(transform)).ArrayData;
                    }
                    var a=Local(start);var b=Local(end);
                    var sm=doc.SketchManager;
                    bool old=sm.AddToDB;
                    ISketchSegment line;
                    try{sm.AddToDB=true;line=sm.CreateLine(a[0],a[1],0,b[0],b[1],0);}
                    finally{sm.AddToDB=old;}
                    doc.ClearSelection2(true);
                    Require(line!=null && line.Select4(false,null),"G63 不能选择剖切线。");
                    var v=drawing.CreateSectionViewAt5(target.Center.X*.001,target.Center.Y*.001,0,singleLabel??LayeredCutCheck.Label(plan,i),0,null,0);
                    Require(v!=null && v.GetSection() is IDrSection && ReferenceEquals(v.GetBaseView(),main),
                        "G63 原生剖视创建或母视图关联失败。");
                    v.RemoveAlignment();
                    v.UseParentScale=false;v.UseSheetScale=0;v.ScaleDecimal=target.Scale;
                    doc.ForceRebuild3(false);
                    var m=(double[])v.ModelToViewTransform.ArrayData;
                    // Rotate the projected cut axis onto the planned paper axis.
                    double current=Math.Atan2(u.X*m[1]+u.Y*m[4],u.X*m[0]+u.Y*m[3]);
                    double turn=(target.Horizontal?0:Math.PI/2)-current;
                    if(Math.Abs(turn)>1e-7)v.Angle+=turn;
                    doc.ForceRebuild3(false);
                    var box=new ViewEnvelope(v);
                    var p=(double[])v.Position;
                    p[0]+=(target.Center.X-(box.Left+box.Right)/2)*.001;
                    p[1]+=(target.Center.Y-(box.Top+box.Bottom)/2)*.001;
                    v.Position=p;
                    doc.ForceRebuild3(false);
                    LayeredCutCheck.Orientation(cut,(double[])v.ModelToViewTransform.ArrayData,target.Horizontal,target.Scale);
                }finally{doc.ClearSelection2(true);drawing.ActivateView("");}
            }
        }

        static int CheckLayerCuts(PlateViews views,LayeredPlate plate,LayeredCutLayout[] plan,
            Draft draft=null,bool create=false){
            int warnings=0;
            var main=views.Main;
            var actual=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            var cuts=LayeredCutCheck.Required(plate,plan);
            Require(actual.Length==cuts.Length,"G64 剖视数量已变化。");
            if(cuts.Length==0)return 0;
            var origin=LayerOrigin(main);
            for(int i=0;i<cuts.Length;i++){
                var hits=actual.Where(v=>v.GetSection() is IDrSection section && section.GetLabel()==LayeredCutCheck.Label(plan,i)).ToArray();
                Require(hits.Length==1 && ReferenceEquals(hits[0].GetBaseView(),main),"G64 剖视标识或母视图关联已变化。");
                var view=hits[0];var target=plan[i];
                LayeredCutCheck.Line(SectionLineOnSheet(main,(IDrSection)view.GetSection()),
                    LayerProject(main,origin,cuts[i].Start),LayerProject(main,origin,cuts[i].End));
                LayeredCutCheck.Orientation(cuts[i],(double[])view.ModelToViewTransform.ArrayData,target.Horizontal,target.Scale);
                var box=new ViewEnvelope(view);
                Require(Math.Abs((box.Left+box.Right)/2-target.Center.X)<.05 &&
                    Math.Abs((box.Top+box.Bottom)/2-target.Center.Y)<.05,"G64 剖视偏离预留区域。");
                if(draft==null)LayeredHatches.Verify(view,cuts[i],plate.Thickness,origin);
                else warnings+=LayeredNativeDepths.Apply(draft.Document,views,view,plate,cuts[i],target,
                    origin,create,draft.Profile.Zones(),draft.Profile.clearanceMm,draft.Profile.decimals);
            }
            return warnings;
        }
    }
}
