using System;
using System.Linq;
using System.Globalization;
using Kind=SWOffline.Layout.SlotProfile.Kind;
using Layer=SWOffline.Layout.SlotProfile.Layer;

namespace SWOffline.Layout {
    internal sealed class LayeredReview {
        internal readonly string Form,Location,Size,Faces,Web,Section;
        static string N(double n)=>n.ToString("0.######",CultureInfo.InvariantCulture);
        static string SizeOf(Layer a){
            if(a.Open)return "向内 "+N(a.Length)+"，宽 "+N(a.Width);
            string text=N(a.Length)+" × "+N(a.Width);
            if(a.Window!=null && !a.Window.Uniform)
                return text+"，正视左上起顺时针 "+string.Join(" / ",a.Window.Radii.Select(r=>"R"+N(r)));
            if(a.Arcs==4)return text+"，4 × R"+N(a.Radius);
            if(a.Arcs==2)return text+"，圆心距 "+N(a.Pitch)+"，"+N(a.Degrees)+"°";
            return text;
        }
        internal LayeredReview(ArcSlotProfile slot){
            if(slot.Type!=Kind.Through)throw new System.IO.InvalidDataException("G52 请核对圆弧槽贯穿状态。");
            Form="圆弧槽";
            Location="圆心 "+N(slot.Center.X)+" / "+N(slot.Center.Y);
            Size="分布 R"+N(slot.Radius)+"，槽宽 "+N(slot.Width)+"\r\n起角 "+
                N(LayerRecord.Bearing(slot.StartDegrees))+"°，逆时针 "+N(slot.Degrees)+
                "°，终角 "+N(LayerRecord.Bearing(slot.StartDegrees+slot.Degrees))+"°";
            Faces="贯穿，板厚 "+N(slot.Depth);
            Web="—";
            Section="主视、侧视";
        }
        internal LayeredReview(SlotProfile site){
            var lower=site.Layers.First();var upper=site.Layers.Last();
            bool rectangular=upper.Window!=null || (upper.Arcs==0 &&
                (site.Type==Kind.Through || site.Type==Kind.FrontBlind || site.Type==Kind.RearBlind));
            Location=rectangular?"左下边 "+N(upper.Center.X-upper.Length/2)+" / "+N(upper.Center.Y-upper.Width/2):
                (lower.Open?"圆心 ":"中心 ")+N(lower.Center.X)+" / "+N(lower.Center.Y);
            Size=SizeOf(upper);
            Form=upper.Open?(upper.Exit.X>0?"右侧":upper.Exit.X<0?"左侧":upper.Exit.Y>0?"上侧":"下侧")+"开口槽":
                upper.Arcs==4?"圆角矩形":upper.Arcs==0?"矩形轮廓":"腰形槽";
            Web=N(site.Web);
            Section="主视";
            switch(site.Type){
                case Kind.Through:
                    Faces="贯穿";Web="—";break;
                case Kind.FrontBlind:
                    Faces="正深 "+N(site.Depth);Section="主视、横剖";break;
                case Kind.RearBlind:
                    Faces="背深 "+N(site.Depth);Section="背视、横剖";break;
                case Kind.Opposed:
                    Form="相向盲槽";
                    Size="正 "+SizeOf(upper)+"\r\n背 "+SizeOf(lower);
                    Faces="正深 "+N(upper.High-upper.Low)+"，背深 "+N(lower.High-lower.Low);
                    Section="主、背视及同轴横剖";break;
                case Kind.Stepped:
                    Form="阶梯槽";
                    Size="上 "+SizeOf(upper)+"\r\n下 "+SizeOf(lower);
                    Faces="正深 "+N(site.Depth)+"，下层贯穿";Web="—";Section="主视、台肩横剖";break;
                case Kind.Dovetail:
                    Form="燕尾槽";
                    Size="口宽 "+N(upper.Width)+"，斜面 "+N(site.FlankAngle)+"°";
                    Faces="双端开口，正深 "+N(site.Depth);Web=N(lower.Low);Section="端视";break;
                case Kind.Tee:
                    Form="T 形槽";Size="口宽 "+N(upper.Width)+"，底宽 "+N(lower.Width);
                    Faces="颈深 "+N(upper.High-upper.Low)+"，总深 "+N(site.Depth);Section="端视";break;
                default:throw new System.IO.InvalidDataException("G52 槽层类型未能确认。");
            }
        }
    }
}
