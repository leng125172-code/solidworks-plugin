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
        bool ConfirmChannel(ChannelProfile profile,string config,string record){
            string info=record==null?"缺少 SWP_Channel 设计记录，仅可预览和放弃。":ChannelDesign.Verify(profile,config,record);
            return Ask(profile.Review()+"\r\n"+info+"\r\n确认坐标最小端为基准，生成临时图。请核对孔用途和入口端。","预览尺寸")==DialogResult.OK;
        }

        void ExistingChannel(IModelDoc2 doc,string source,PlateViews original,ChannelProfile profile,DrawingProfile settings){
            var zones=MatchZones((IDrawingDoc)doc,settings);
            Require(zones!=null,"C37 请匹配当前图框及禁放区后再补剖视图。");
            double scale=original.Main.ScaleDecimal;
            Require(Math.Abs(original.Side.ScaleDecimal-scale)<1e-7,"C37 请核对主侧视比例。");
            var plan=ChannelSheet.Choose(profile,settings.widthMm,settings.heightMm,zones,false,scale);
            string config=original.Main.ReferencedConfiguration;
            string record=ReadChannelRecord((IModelDoc2)original.Main.ReferencedDocument,config,profile);
            if(DesignValue(doc,"",ChannelKey)!=null)ChannelSeal(doc,record,false);
            OpenPreviewCopy(doc,source,original,settings,null,()=>ConfirmChannel(profile,config,record),
                (draft,views)=>PopulateChannel(draft,views,profile,plan,zones,record));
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
            var views=new PlateViews((IDrawingDoc)copy,layers!=null || axial!=null,layers!=null || axial!=null || shaft!=null || groove!=null || draft.ChannelPreview,allowTop:draft.ChannelPreview,allowDetails:shaft!=null);
            Require(ReferenceEquals(original.Main.ReferencedDocument,views.Main.ReferencedDocument) &&
                original.Main.ReferencedConfiguration==views.Main.ReferencedConfiguration &&
                positions.SequenceEqual(views.Positions()) && marks.SequenceEqual(AllSignatures(views,path)),
                "C38 工程图副本的引用、位置或标注变化。");
            populate(draft,views);
        }

        void PopulateChannel(Draft draft,PlateViews views,ChannelProfile profile,ChannelSheet plan,SheetZones zones,string record){
            var doc=draft.Document;
            var drawing=(IDrawingDoc)doc;
            var part=(IModelDoc2)views.Main.ReferencedDocument;
            draft.PartSource=part.GetPathName();
            draft.PartConfiguration=views.Main.ReferencedConfiguration;
            draft.ChannelRecord=record;
            Require(record==ReadChannelRecord(part,draft.PartConfiguration,profile),"C46 预览前通道设计已改变。");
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
            if(views.Iso==null)PlateViews.SetIsoLines(Add(7,plan.Iso,plan.IsoScale),draft.Profile.isoHiddenLines);
            IView top=views.Top;
            Require(top==null || plan.NeedsTop,"C39 请核对额外俯视图。");
            if(plan.NeedsTop){
                if(top==null)top=Add(5,new Pt(mainX,mainY+plan.Top.Y-plan.Main.Y),plan.Scale);
                Require(Math.Abs(Math.Abs(((double[])top.ModelToViewTransform.ArrayData)[5])-1)<1e-8,
                    "C39 请核对俯视方向。");
            }
            doc.ForceRebuild3(false);
            var target=plan.NeedsTop?new Pt(sideX+plan.Section.X-plan.Side.X,sideY):
                new Pt(mainX,mainY+plan.Section.Y-plan.Main.Y);
            var parent=plan.NeedsTop?views.Side:views.Main;
            var existing=views.All.Where(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView).ToArray();
            Require(existing.Length<=1 && existing.All(v=>ReferenceEquals(v.GetBaseView(),parent)),
                "C45 已有通道剖视或母视图不唯一。");
            var section=existing.SingleOrDefault();
            if(section==null){
                section=CutChannel(doc,parent,profile,target,plan.Scale);
                all.Add(section);
            }
            var boxes=all.Select(v=>new ViewEnvelope(v).Box).ToArray();
            for(int i=0;i<boxes.Length;i++)
                Require(boxes[i].Inside(w*1000,h*1000,5) && zones.Conflict(new[]{boxes[i]},5)==null &&
                    !boxes.Skip(i+1).Any(other=>boxes[i].Conflicts(other,5)),"C40 剖面或投影跨区，请调整纸幅及视图间距。");
            CheckChannelCut(section);
            var fresh=ChannelMarks.Add(doc,views.Main,views.Side,top,profile,true,record);
            doc.ForceRebuild3(false);
            var complete=new PlateViews(drawing,allowSections:true,allowTop:true);
            draft.ExpectedLabels=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
            AllSignatures(complete,draft.Work,draft.ExpectedLabels);
            ChannelMarks.Arrange(doc,fresh,zones,draft.Profile.clearanceMm,draft.ExpectedLabels);
            ChannelMarks.Add(doc,views.Main,views.Side,top,profile,false,record);
            CheckChannelCut(section);
            Require(draft.Positions.SequenceEqual(views.Positions()) &&
                !draft.Protected.Except(AllSignatures(views,draft.Work)).Any(),"C41 原有标注或视图已变化。");
            var check=SheetReview.Read(drawing,zones,draft.Profile.clearanceMm,draft.ExpectedLabels);
            Require(check.ViewCount==all.Count && check.Count==draft.ExpectedLabels.Count,"C41 需核对新增视图及标注数量。");
            draft.Positions=complete.Positions();
            draft.IsoMode=complete.Iso.GetDisplayMode2();
            draft.Count=check.Count;
            draft.Ready=true;
        }

        internal static double[] CutLineOnSheet(IView parent){
            var sketch=(ISketch)parent.GetSketch();
            return ChannelSheet.ProjectCutLine(parent.GetSectionLineInfo2() as double[],
                sketch.ModelToSketchTransform.IInverse().ArrayData as double[]);
        }

        internal static ChannelSection.Face[] CheckChannelCut(IView section){
            var parent=section.GetBaseView() as IView;
            if(parent==null || !(section.GetSection() is IDrSection))
                throw new InvalidDataException("C45 剖视或母视图关联缺失。");
            var box=new ViewEnvelope(parent);
            var part=(IPartDoc)parent.ReferencedDocument;
            var bodies=(object[])part.GetBodies2((int)swBodyType_e.swSolidBody,false);
            var profile=ChannelReader.Read((IModelDoc2)part,(IBody2)bodies.Single());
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
            ChannelSheet.CheckCutLine(CutLineOnSheet(parent),vertical,at,
                vertical?box.Bottom:box.Left,vertical?box.Top:box.Right);
            return ChannelHatches.Verify(section,profile);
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
