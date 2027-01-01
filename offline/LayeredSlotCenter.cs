using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // Locate inclined closed slots by the actual middle of their two arc
    // centres. A free sketch point at the same XY is never acceptable.
    internal sealed class LayeredSlotCenter {
        readonly ICenterMark mark;
        internal readonly Point Center;
        LayeredSlotCenter(ICenterMark mark,Point center){this.mark=mark;Center=center;}
        internal double Offset(int axis)=>(axis==0?Center.X:Center.Y)*.001;
        internal bool Select()=>mark.Select(true,null);
        internal bool Attached(object[] entities){
            var annotation=mark.GetAnnotation();
            return entities.Any(e=>ReferenceEquals(e,mark) || ReferenceEquals(e,annotation) ||
                (e is ICenterMark other && ReferenceEquals(other.GetAnnotation(),annotation)));
        }

        internal static LayeredSlotCenter Resolve(ISldWorks app,IModelDoc2 doc,IView view,LayeredPlate plate,
            LayeredLengths.Span span,double[] origin,bool create){
            string where=$"G73 {view.Name} 第 {span.Site+1} 项斜槽";
            void Need(bool ok,string reason){
                if(!ok)throw new InvalidDataException(where+reason);
            }
            Need(span.Axis=='A' && !span.Open,"缺少一对端圆。");
            var m=(double[])view.ModelToViewTransform.ArrayData;
            double x=m[9]+(origin[0]+span.Anchor.X*.001)*m[0]*m[12];
            double y=m[10]+(origin[1]+span.Anchor.Y*.001)*m[4]*m[12];
            LayeredRims Rims()=>new LayeredRims(view,origin,span.Back?0:plate.Thickness);
            ICenterMark Read(){
                var rims=Rims();
                var arcs=rims.Arc(span.First).Concat(rims.Arc(span.Second)).ToArray();
                var viewCenter=view.Position as double[];
                var target=new Point(x*1000,y*1000);
                ICenterMark match=null;
                for(var item=(ICenterMark)view.GetFirstCenterMark();item!=null;item=(ICenterMark)item.GetNext()){
                    var at=SlotCenterLocation.Find(item.IsGrouped,item.GroupCount,
                        i=>item.GetPosition(i) as double[],viewCenter,m[12],target,1e-4);
                    Need(at!=SlotCenterLocation.Match.Unreadable,"中心标记位置不可读。");
                    if(at==SlotCenterLocation.Match.Other)continue;
                    var ann=(IAnnotation)item.GetAnnotation();
                    Need(at==SlotCenterLocation.Match.Single && ann!=null,"中心标记成组或缺少注解。");
                    Need(match==null && !item.HasDetachCenterMark() && !ann.IsDangling(),
                        "中心标记重复、成组或悬空。");
                    var refs=ann.GetAttachedEntities3() as object[];
                    Need(refs!=null && refs.Length>0 && refs.All(e=>e is IEdge edge &&
                        arcs.Any(a=>app.IsSame(edge,a)==1)),"中心标记与端圆引用不一致。");
                    Need(SlotCenterDisplay.Matches(ann,target,1e-4),"十字线与槽中心不符。");
                    match=item;
                }
                return match;
            }
            var found=Read();
            if(found==null && create){
                doc.ClearSelection2(true);
                try{
                    Need(view.SelectEntity(Rims().Arc(span.First).First(),false),"无法选择端圆。");
                    var inserted=((IDrawingDoc)doc).InsertCenterMark3((int)swCenterMarkStyle_e.swCenterMark_Single,false,true);
                    Need(inserted!=null,"无法插入单独的槽中心标记。");
                }finally{doc.ClearSelection2(true);}
                doc.ForceRebuild3(false);
                found=Read();
            }
            Need(found!=null,"缺少可验证的原生槽中心标记。请核对位置、加工面及槽类型。");
            return new LayeredSlotCenter(found,span.Anchor);
        }
    }
}
