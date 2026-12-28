using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static bool ChannelMode(string mode)=>mode=="deepchannel" || mode=="partdeepchannel" ||
            mode=="crosschannel" || mode=="partcrosschannel";

        IView SeedChannel(IModelDoc2 doc,IModelDoc2 part,string format,bool cross){
            var drawing=(IDrawingDoc)doc;
            var sheet=(ISheet)drawing.GetCurrentSheet();
            sheet.SetTemplateName(format);
            Check(sheet.ReloadTemplate(false)==0,"channelTemplate");
            var names=(string[])part.GetModelViewNames();
            IView Add(int index,double x){
                var v=drawing.CreateDrawViewFromModelView3(part.GetPathName(),names[index],x,.2079,0);
                Check(v!=null,"channelSeed");
                v.ScaleDecimal=2;
                return v;
            }
            var main=Add(1,cross?.09776:.13576);
            PlateViews.ShowSideEdges(Add(4,cross?.218:.31608));
            doc.ForceRebuild3(false);
            return main;
        }

        void CheckChannelPreview(IModelDoc2 original,string folder,bool cross){
            var doc=app.IActiveDoc2;
            Check(doc is IDrawingDoc && !ReferenceEquals(doc,original) &&
                Directory.GetFiles(folder,"SWDraft-*.SLDDRW").Single()==doc.GetPathName(),"channelCopy");
            var drawing=(IDrawingDoc)doc;
            double w=0,h=0;
            ((ISheet)drawing.GetCurrentSheet()).GetSize(ref w,ref h);
            Check(drawing.GetSheetCount()==1 && Math.Abs(w-.420)<1e-6 && Math.Abs(h-.297)<1e-6,"channelPaper");
            var all=new List<IView>();
            var sheet=(IView)drawing.GetFirstView();
            for(var v=(IView)sheet.GetNextView();v!=null;v=(IView)v.GetNextView())all.Add(v);
            Check(all.Count==(cross?5:4),"channelViews");
            double Normal(IView v,int axis)=>Math.Abs(((double[])v.ModelToViewTransform.ArrayData)[3*axis+2]);
            bool Along(IView v,int axis)=>Math.Abs(Normal(v,axis)-1)<1e-7;
            var section=all.Single(v=>v.Type==(int)swDrawingViewTypes_e.swDrawingSectionView);
            var others=all.Where(v=>v!=section).ToArray();
            var main=others.Single(v=>Along(v,2));
            var side=others.Single(v=>Along(v,0));
            var iso=others.Single(v=>Enumerable.Range(0,3).All(i=>Math.Abs(Normal(v,i)-1/Math.Sqrt(3))<1e-6));
            Check(section.GetSection() is IDrSection && Along(section,cross?2:1) &&
                ReferenceEquals(section.GetBaseView(),cross?side:main),"channelParent");
            var regions=Probe.CheckChannelCut(section);
            Check(regions.Length==(cross?4:2) && regions.All(f=>Math.Abs(f.Area-(cross?540:396))<.0001),
                "channelSectionAreas");
            facts["channelAreasMm2"]=String.Join(",",regions.Select(f=>Math.Round(f.Area).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            facts["channelCut"]="axis";
            Check(all.All(v=>Math.Abs(v.ScaleDecimal-(v==iso?1:2))<1e-7 &&
                ((IModelDoc2)v.ReferencedDocument).GetPathName()==Path.Combine(folder,"demo.SLDPRT")),"channelReference");
            void Values(IView view,params int[] expected){
                var values=new List<int>();
                for(var d=view.GetFirstDisplayDimension5();d!=null;d=d.GetNext5()){
                    var a=(IAnnotation)d.GetAnnotation();
                    var mm=d.GetDimension2(0).SystemValue*1000;
                    Check(!a.IsDangling() && a.GetAttachedEntities3() is object[] refs && refs.OfType<IEdge>().Any()
                        && Math.Abs(mm-Math.Round(mm))<1e-5,"channelDimension");
                    values.Add((int)Math.Round(mm));
                }
                Check(values.OrderBy(x=>x).SequenceEqual(expected),"channelValues");
            }
            Values(main,40,66);Values(side,4,8,16,20);Values(iso);Values(section);
            if(cross)Values(others.Single(v=>Along(v,1)),6,8,33);
            facts["channelViews"]=all.Count.ToString();
            facts["channelSectionPlane"]=cross?"XY":"XZ";
            facts["channelValues"]=cross?"40,66|4,8,16,20|6,8,33":"40,66|4,8,16,20";
        }
    }
}
