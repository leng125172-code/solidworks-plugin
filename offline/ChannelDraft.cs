using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class Probe {
        bool ConfirmChannel(ChannelProfile profile){
            return Ask(profile.Review()+"\r\n确认板件坐标最小端为基准，在临时图上生成原生剖视和尺寸预览。请复核入口面、螺纹及配合。本轮仅可预览和放弃。","确认基准并预览")==DialogResult.OK;
        }

        void ExistingChannel(IModelDoc2 doc,string source,PlateViews original,ChannelProfile profile,DrawingProfile settings){
            var zones=MatchZones((IDrawingDoc)doc,settings);
            Require(zones!=null,"C37 请匹配当前图框及禁放区后再补剖视图。");
            double scale=original.Main.ScaleDecimal;
            Require(Math.Abs(original.Side.ScaleDecimal-scale)<1e-7,"C37 请核对主侧视比例。");
            var plan=ChannelSheet.Choose(profile,settings.widthMm,settings.heightMm,zones,false,scale);
            OpenPreviewCopy(doc,source,original,settings,null,()=>ConfirmChannel(profile),
                (draft,views)=>PopulateChannel(draft,views,profile,plan,zones));
        }

        void OpenPreviewCopy(IModelDoc2 doc,string source,PlateViews original,DrawingProfile settings,
                             UndercutProfile groove,Func<bool> confirm,Action<Draft,PlateViews> populate,LayeredPlate layers=null,ShaftJob shaft=null,AxialJob axial=null){
            var positions=original.Positions();
            var marks=AllSignatures(original,source);
            if(!confirm())return;
            Require(ReferenceEquals(application.IActiveDoc2,doc) && !doc.GetSaveFlag() && doc.GetPathName()==source,
                "原工程图已变化。");
            string path=Path.Combine(Path.GetDirectoryName(source),"SWDraft-"+Guid.NewGuid().ToString("N")+".SLDDRW");
            CopyOpenFile(source,path);
            var draft=pending=new Draft{Work=path,Profile=settings,
                Output=Path.Combine(Path.GetDirectoryName(source),Path.GetFileNameWithoutExtension(source)+"-复核"),Protected=marks,Positions=positions,Axial=axial,Shaft=shaft,ChannelPreview=axial==null && shaft==null && groove==null && layers==null,Groove=groove,Layers=layers};
            int err=0,warn=0;
            var copy=draft.Document=application.OpenDoc6(path,3,1,"",ref err,ref warn);
            Require(copy!=null && err==0 && warn==0 && IsCurrent(draft),"C38 预览副本打开失败。");
            var views=new PlateViews((IDrawingDoc)copy,layers!=null || axial!=null,layers!=null);
            Require(ReferenceEquals(original.Main.ReferencedDocument,views.Main.ReferencedDocument) &&
                original.Main.ReferencedConfiguration==views.Main.ReferencedConfiguration &&
                positions.SequenceEqual(views.Positions()) && marks.SequenceEqual(AllSignatures(views,path)),
                "C38 工程图副本的引用、位置或标注变化。");
            populate(draft,views);
        }

        void PopulateChannel(Draft draft,PlateViews views,ChannelProfile profile,ChannelSheet plan,SheetZones zones){
            var doc=draft.Document;
            var drawing=(IDrawingDoc)doc;
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            var names=(string[])part.GetModelViewNames();
            var all=views.All.ToList();
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            var front=new ViewEnvelope(views.Main);
            var side=new ViewEnvelope(views.Side);
            double mainX=(front.Left+front.Right)/2,mainY=(front.Top+front.Bottom)/2;
            double sideX=(side.Left+side.Right)/2,sideY=(side.Top+side.Bottom)/2;
            IView Add(int index,Pt pos,double scale){
                var view=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],pos.X*.001,pos.Y*.001,0);
                Require(view!=null && ReferenceEquals(view.ReferencedDocument,part) &&
                    view.ReferencedConfiguration==views.Main.ReferencedConfiguration,"C39 投影视图的引用不一致。");
                view.ScaleDecimal=scale;
                Require(Math.Abs(view.ScaleDecimal-scale)<1e-7,"C39 视图比例不一致。");
                all.Add(view);return view;
            }
            if(views.Iso==null)PlateViews.SetIsoLines(Add(7,plan.Iso,plan.IsoScale),true);
            IView top=null;
            if(plan.NeedsTop){
                top=Add(5,new Pt(mainX,mainY+plan.Top.Y-plan.Main.Y),plan.Scale);
                Require(Math.Abs(Math.Abs(((double[])top.ModelToViewTransform.ArrayData)[5])-1)<1e-8,
                    "C39 请核对俯视方向。");
            }
            doc.ForceRebuild3(false);
            var target=plan.NeedsTop?new Pt(sideX+plan.Section.X-plan.Side.X,sideY):
                new Pt(mainX,mainY+plan.Section.Y-plan.Main.Y);
            var section=CutChannel(doc,plan.NeedsTop?views.Side:views.Main,profile,target,plan.Scale);
            all.Add(section);
            var boxes=all.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(w*1000,h*1000,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(other=>boxes[i].Conflicts(other,5)),"C40 剖面或投影跨区，请调整纸幅及视图间距。");
            CheckChannelCut(section);
            ChannelMarks.Add(doc,views.Main,views.Side,top,profile);
            doc.ForceRebuild3(false);
            CheckChannelCut(section);
            Require(draft.Positions.SequenceEqual(views.Positions()) &&
                !draft.Protected.Except(AllSignatures(views,draft.Work)).Any(),"C41 原有标注或视图已变化。");
            var check=SheetReview.Read(drawing,zones,draft.Profile.clearanceMm);
            Require(check.ViewCount==all.Count,"C41 需核对新增视图数量。");
            draft.Count=check.Count;
            draft.Ready=true;
        }

        internal static ChannelSection.Face[] CheckChannelCut(IView section){
            var parent=section.GetBaseView() as IView;
            if(parent==null || !(section.GetSection() is IDrSection))
                throw new InvalidDataException("C45 剖视或母视图关联缺失。");
            var box=new ViewEnvelope(parent);
            var part=(IPartDoc)parent.ReferencedDocument;
            var bodies=(object[])part.GetBodies2((int)swBodyType_e.swSolidBody,false);
            var profile=ChannelReader.Read((IBody2)bodies.Single());
            if(profile==null || profile.Channels[0].Axis!=0 ||
               (profile.Channels.Length==2 && profile.Channels[1].Axis!=1))
                throw new InvalidDataException("C45 当前母视图的孔轴不符合剖切要求。");
            bool vertical=profile.Channels.Length==2;
            var m=(double[])parent.ModelToViewTransform.ArrayData;
            double at=ChannelSheet.CutCoordinate(profile,m,parent.ScaleDecimal);
            var cut=(double[])section.ModelToViewTransform.ArrayData;
            if(Math.Abs(Math.Abs(cut[3*profile.SectionNormal+2])-1)>1e-7 ||
                Math.Abs(section.ScaleDecimal-parent.ScaleDecimal)>1e-7)
                throw new InvalidDataException("C45 剖视方向或比例已变化。");
            ChannelSheet.CheckCutLine(parent.GetSectionLineInfo2() as double[],vertical,at,
                vertical?box.Bottom:box.Left,vertical?box.Top:box.Right);
            return ChannelHatches.Verify(section,profile);
        }

        static string ReviewChannel(Draft d){
            try{
                if(!d.Ready)throw new InvalidDataException("C45 预览未完成，请放弃副本后重试。");
                var drawing=(IDrawingDoc)d.Document;
                var sheet=(IView)drawing.GetFirstView();
                IView section=null;
                for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView()){
                    if(v.Type!=(int)swDrawingViewTypes_e.swDrawingSectionView)continue;
                    if(section!=null)throw new InvalidDataException("C45 当前副本存在多个剖视，请核对。");
                    section=v;
                }
                if(section==null)throw new InvalidDataException("C45 通道剖视已缺失。");
                var faces=CheckChannelCut(section);
                var check=SheetReview.Read(drawing,d.Profile.Zones(),d.Profile.clearanceMm);
                return $"共 {check.ViewCount} 个视图、{check.Count} 项尺寸。剖切线已核对。材料区域 {faces.Length} 块，合计 {faces.Sum(f=>f.Area):0.###} mm²。请复核加工面与关联。\r\n"+
                    String.Join("\r\n",check.Findings.Take(3));
            }catch(InvalidDataException ex){return ex.Message;}
            catch(Exception){return "C45 无法读取当前通道预览，请核对或放弃副本。";}
        }

        IView CutChannel(IModelDoc2 doc,IView parent,ChannelProfile p,Pt target,double scale){
            bool vertical=p.Channels.Length==2;
            double at=ChannelSheet.CutCoordinate(p,(double[])parent.ModelToViewTransform.ArrayData,scale);
            return CutStraight(doc,parent,target,scale,vertical,at,p.SectionNormal);
        }
        IView CutStraight(IModelDoc2 doc,IView parent,Pt target,double scale,bool vertical,double at,int normal){
            var drawing=(IDrawingDoc)doc;
            var box=new ViewEnvelope(parent);
            Require(vertical?at>box.Left && at<box.Right:at>box.Bottom && at<box.Top,"C42 剖切位置越界。");
            Require(drawing.ActivateView(parent.Name),"C42 无法激活剖切母视图。");
            doc.ClearSelection2(true);
            try{
                var sketch=(ISketch)parent.GetSketch();
                var transform=sketch.ModelToSketchTransform;
                var math=(IMathUtility)application.GetMathUtility();
                double[] Local(double x,double y){
                    var point=(IMathPoint)math.CreatePoint(new[]{x*.001,y*.001,0d});
                    return (double[])((IMathPoint)point.MultiplyTransform(transform)).ArrayData;
                }
                var a=vertical?Local(at,box.Bottom-5):Local(box.Left-5,at);
                var b=vertical?Local(at,box.Top+5):Local(box.Right+5,at);
                var sm=doc.SketchManager;
                bool old=sm.AddToDB;
                ISketchSegment line;
                try{sm.AddToDB=true;line=sm.CreateLine(a[0],a[1],0,b[0],b[1],0);}
                finally{sm.AddToDB=old;}
                doc.ClearSelection2(true);
                Require(line!=null && line.Select4(false,null),"C42 不能选择剖切线。");
                var cut=drawing.CreateSectionViewAt5(target.X*.001,target.Y*.001,0,"A",0,null,0);
                Require(cut!=null && cut.GetSection() is IDrSection && ReferenceEquals(cut.GetBaseView(),parent),
                    "C43 原生剖视图创建或母视图关联失败。");
                doc.ForceRebuild3(false);
                var matrix=(double[])cut.ModelToViewTransform.ArrayData;
                Require(Math.Abs(cut.ScaleDecimal-scale)<1e-7 &&
                    Math.Abs(Math.Abs(matrix[3*normal+2])-1)<1e-7,
                    "C43 剖视方向或比例与孔轴不符。");
                return cut;
            }finally{doc.ClearSelection2(true);drawing.ActivateView("");}
        }
    }
}
