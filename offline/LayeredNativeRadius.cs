using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static class LayeredNativeRadius {
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("G68 "+reason);
        }

        internal static bool Apply(ISldWorks app,IModelDoc2 doc,PlateViews views,LayeredRadius group,
            LayeredRims rims,double[] origin,bool create,SheetZones zones,double gap){
            var view=group.Back?views.Back:views.Main;
            var arcs=group.Corners.SelectMany(e=>rims.Arc(e)).ToArray();
            bool Member(IEdge edge)=>arcs.Any(a=>app.IsSame(a,edge)==1);
            bool Present(){
                bool found=false;
                foreach(var d in PlateCoordinates.All(view)){
                    var ann=(IAnnotation)d.GetAnnotation();
                    var refs=ann.GetAttachedEntities3() as object[];
                    if(d.Type2==(int)swDimensionType_e.swRadialDimension)
                        Need(!ann.IsDangling() && refs!=null && refs.Length==1 && refs[0] is IEdge,
                            "已有半径关联不明确，请检查 "+view.Name);
                    if(refs==null || !refs.OfType<IEdge>().Any(Member))continue;
                    Need(!found && refs.Length==1 && !ann.IsDangling() && !d.GetOverride() &&
                        !d.IsHoleCallout() && !d.ShowParenthesis &&
                        d.Type2==(int)swDimensionType_e.swRadialDimension &&
                        Math.Abs(d.GetDimension2(0).SystemValue*1000-group.Radius)<1e-6,
                        "圆角尺寸重复或与模型不符，请检查 "+view.Name);
                    var snapshot=DisplayReader.Read(d);
                    Need(snapshot.Issues.Count==0 && group.Matches(string.Concat(snapshot.Text.Select(t=>t.Text))),
                        "圆角数量、半径或贯穿说明与模型不符。");
                    found=true;
                }
                return found;
            }
            if(Present())return true;
            Need(create,"缺少关联圆角半径。");
            var marks=views.All.SelectMany(v=>PlateCoordinates.All(v))
                .Select(d=>new Mark(d,DisplayReader.Read(d))).ToArray();
            var matrix=(double[])view.ModelToViewTransform.ArrayData;
            double x=matrix[9]*1000+(origin[0]*1000+group.Center.X)*matrix[0]*matrix[12];
            double y=matrix[10]*1000+(origin[1]*1000+group.Center.Y)*matrix[4]*matrix[12];
            var center=new Point(x,y);
            var region=group.TextRegion(center,matrix[12]);
            x=region.Center.X;y=region.Center.Y;
            IDisplayDimension dim;
            doc.ClearSelection2(true);
            try{
                Need(view.SelectEntity(arcs[0],false),"无法选择窗口的圆角边。");
                dim=(IDisplayDimension)doc.AddRadialDimension2(x*.001,y*.001,0);
                Need(dim!=null,"无法生成窗口半径。");
                dim.ArcExtensionLineOrOppositeSide=false;
                int prefix=(int)swDimensionTextParts_e.swDimensionTextPrefix;
                if(!group.Individual)dim.SetText(prefix,"4-"+dim.GetText(prefix));
                if(group.Through && !group.Individual)dim.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
                dim.SetBrokenLeader2(false,(int)swDisplayDimensionLeaderText_e.swBrokenLeaderHorizontalText);
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            bool clear=LayeredMarks.Arrange(doc,dim,marks,ViewEnvelope.Others(views,view),zones,gap,
                new Point(0,1),new[]{2d,-2,4,-4,6,-6,8,-8},inside:m=>m.Text.Any() && m.Text.All(t=>t.Inside(region.Center,region.W,region.H,gap)));
            Need(Present(),"排版后窗口半径关联丢失。");
            return clear;
        }
    }
}
