using System.IO;
using Section=SWOffline.Layout.HoleProfile.Section;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;

namespace SWOffline.Layout {
    internal static class LayeredHoleSchedule {
        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("H20 "+message);
        }

        // Reconstruct in front-to-back order. Only the measured counterbore
        // depth is relative to its own machining face.
        static HoleProfile Measured(BoreGeometry.Spec s,double thickness){
            Need(s.Pilot>0 && Point.Finite(s.Pilot) && s.TipHeight==0,"分层板孔径或孔底不符。");
            if(s.Type==Kind.Through){
                Need(s.Face==Side.Both && s.Outer==0 && s.Depth==0,"分层板通孔数据不符。");
                return new HoleProfile(thickness,new[]{new Section(0,thickness,s.Pilot,s.Pilot)});
            }
            Need(s.Type==Kind.Counterbore && (s.Face==Side.Front || s.Face==Side.Rear) &&
                s.Outer>s.Pilot && Point.Finite(s.Outer) && s.Depth>0 && s.Depth<thickness,
                "分层板仅支持通孔和正反面贯穿圆柱沉孔。");
            bool rear=s.Face==Side.Rear;
            double split=rear?thickness-s.Depth:s.Depth;
            double front=rear?s.Pilot:s.Outer,back=rear?s.Outer:s.Pilot;
            return new HoleProfile(thickness,new[]{
                new Section(0,split,front,front),new Section(split,thickness,back,back)
            });
        }

        // The caller has matched each named opening to exactly one model bore.
        // Geometry and records are in model millimetres, not sheet coordinates.
        internal static void Apply(BoreGeometry[] model,double thickness,HoleDesign.Record[] records,string config){
            Need(model!=null && model.Length>0 && records!=null && records.Length==model.Length &&
                Point.Finite(thickness) && thickness>0,"缺少分层板厚度或逐孔设计清单不完整。");
            var sites=new HoleDesign.Site[model.Length];
            for(int i=0;i<model.Length;i++){
                var bore=model[i];
                var record=records[i];
                Need(bore!=null && record?.Site!=null,"孔口或设计记录缺失。");
                Need(record.Purpose!=HoleDesign.Use.Thread || System.Math.Abs(record.ThreadDepth-thickness)<1e-9,
                    "贯穿螺纹必须覆盖全厚。");
                sites[i]=new HoleDesign.Site(record.Site.Id,bore.X,bore.Y,Measured(bore.Size,thickness));
            }
            HoleDesign.Group(sites,records,config,records[0].Revision);
            var sizes=new BoreGeometry.Spec[model.Length];
            for(int i=0;i<model.Length;i++)sizes[i]=new BoreGeometry.Spec(model[i].Size,records[i]);
            for(int i=0;i<model.Length;i++)model[i].Size=sizes[i];
        }
    }
}
