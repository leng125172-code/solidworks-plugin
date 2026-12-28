using System.IO;
using Section=SWOffline.Layout.HoleProfile.Section;
using Kind=SWOffline.Layout.BoreGeometry.Kind;
using Side=SWOffline.Layout.BoreGeometry.Side;

namespace SWOffline.Layout {
    internal static class LayeredHoleSchedule {
        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("H20 "+message);
        }

        // Sections use front-to-back coordinates. Depths are measured
        // from their respective machining faces.
        internal static HoleProfile Measured(BoreGeometry.Spec s,double thickness){
            Need(Point.Finite(thickness) && thickness>0,"分层板厚度无效。");
            Need(s.Pilot>0 && Point.Finite(s.Pilot) && Point.Finite(s.TipHeight) &&
                ((s.TipHeight==0 && s.TipAngle==0) ||
                 ((s.Type==Kind.Blind || s.Type==Kind.Shoulder) &&
                    s.TipHeight>0 && s.TipAngle>=0 && s.TipAngle<180)),
                "分层板孔径或钻尖数据不符。");
            Need(s.EntryAngle==0 || (s.Type==Kind.Countersink && s.EntryAngle>0 && s.EntryAngle<180),
                "沉头夹角与孔型不符。");
            if(s.Type==Kind.Through){
                Need(s.Face==Side.Both && s.Outer==0 && s.Depth==0,"分层板通孔数据不符。");
                return new HoleProfile(thickness,new[]{new Section(0,thickness,s.Pilot,s.Pilot)});
            }
            Need(s.Face==Side.Front || s.Face==Side.Rear,"分层板孔加工面不符。");
            bool rear=s.Face==Side.Rear;
            Section Orient(Section wall)=>rear?
                new Section(thickness-wall.End,thickness-wall.Start,wall.B,wall.A):wall;
            if(s.Type==Kind.Taper){
                Need(s.Outer>s.Pilot && Point.Finite(s.Outer) && System.Math.Abs(s.Depth-thickness)<1e-9,
                    "贯穿锥孔大小端直径或轴向长度不符。");
                var profile=new HoleProfile(thickness,new[]{Orient(new Section(0,thickness,s.Outer,s.Pilot))});
                Need(profile.Type==HoleProfile.Shape.Taper && profile.Through && profile.Rear==rear &&
                    Point.Finite(profile.Taper) && profile.Taper>0,"贯穿锥孔方向或锥度无效。");
                return profile;
            }
            Need(s.Depth>0 && s.Depth<thickness,"分层板孔深不符。");
            if(s.Type==Kind.Stepped){
                var w=s.Steps;
                Need(w!=null && w.Length>=3 && w[0].A==s.Outer && w[0].End==s.Depth &&
                    w[w.Length-1].A==s.Pilot && System.Math.Abs(w[w.Length-1].End-thickness)<1e-9,
                    "阶梯孔级数、孔口、末级直径或贯穿深度不符。");
                var chain=new Section[w.Length];
                for(int i=0;i<w.Length;i++){
                    var wall=w[i];
                    // Only the final stock face may differ by floating-point noise.
                    double end=i==w.Length-1?thickness:wall.End;
                    Need(wall.A==wall.B && Point.Finite(wall.A) && wall.A>0 &&
                        wall.Start==(i==0?0:w[i-1].End) && (i==0 || wall.A<w[i-1].A) &&
                        wall.Start<wall.End && wall.Start<end && end<=thickness,
                        "阶梯孔各级直径须递减，直壁须连续且累计深度递增。");
                    chain[i]=Orient(new Section(wall.Start,end,wall.A,wall.B));
                    Need(chain[i].Start<chain[i].End,"阶梯孔直段深度无法表示。");
                }
                var profile=new HoleProfile(thickness,chain);
                Need(profile.Type==HoleProfile.Shape.Stepped && profile.Through && profile.Rear==rear,
                    "阶梯孔方向或贯穿状态不符。");
                return profile;
            }
            double split=rear?thickness-s.Depth:s.Depth;
            Need(split>0 && split<thickness,"分层板孔深或余厚无法表示。");
            if(s.Type==Kind.Shoulder){
                // Spec.Steps contains the three measured walls from the opening
                // inward. The drill point is stored separately from these walls.
                var w=s.Steps;
                double apex=s.Depth+s.TipHeight;
                Need(w!=null && w.Length==3 && s.Outer>s.Pilot && Point.Finite(s.Outer) &&
                    apex>s.Depth && apex<thickness && w[0].Start==0 && w[0].End==w[1].Start &&
                    w[1].End==w[2].Start && w[2].End==s.Depth &&
                    w[0].A==s.Outer && w[0].B==s.Outer && w[1].A==s.Outer &&
                    w[1].B==s.Pilot && w[2].A==s.Pilot && w[2].B==s.Pilot,
                    "锥底台肩孔的直壁、锥段或钻尖数据不完整。");
                HoleProfile profile;
                try{
                    profile=new HoleProfile(thickness,new[]{Orient(w[0]),Orient(w[1]),Orient(w[2]),
                        Orient(new Section(s.Depth,apex,s.Pilot,0))});
                }catch(InvalidDataException e){
                    throw new InvalidDataException("H20 锥底台肩孔实测剖面不连续。",e);
                }
                Need(profile.Type==HoleProfile.Shape.ConicalShoulder && !profile.Through &&
                    profile.Rear==rear && profile.ShoulderAngle>0 && profile.ShoulderAngle<180 &&
                    profile.TipAngle>0 && profile.TipAngle<180 &&
                    (s.TipAngle==0 || System.Math.Abs(profile.TipAngle-s.TipAngle)<.0001),
                    "锥底台肩孔加工面、锥角或钻尖不符。");
                return profile;
            }
            if(s.Type==Kind.Blind){
                Need(s.Outer==0,"分层板盲孔不能包含台肩。");
                var wall=new Section(rear?split:0,rear?thickness:split,s.Pilot,s.Pilot);
                if(s.TipHeight==0)return new HoleProfile(thickness,new[]{wall});
                double apex=rear?split-s.TipHeight:split+s.TipHeight;
                Need(rear?apex>0 && apex<split:apex>split && apex<thickness,
                    "钻尖未保留余厚或锥高无法表示。");
                var tip=rear?new Section(apex,split,0,s.Pilot):new Section(split,apex,s.Pilot,0);
                var profile=new HoleProfile(thickness,new[]{wall,tip});
                // Raw measurements have no angle. Rebinding an annotated bore
                // must also agree with the angle already attached to it.
                Need(profile.TipAngle>0 && profile.TipAngle<180 &&
                    (s.TipAngle==0 || System.Math.Abs(profile.TipAngle-s.TipAngle)<.0001),
                    "钻尖夹角与实测锥高不符。");
                return profile;
            }
            Need((s.Type==Kind.Counterbore || s.Type==Kind.Countersink) &&
                s.Outer>s.Pilot && Point.Finite(s.Outer),"分层板沉孔类型或大径不符。");
            if(s.Type==Kind.Countersink){
                var cone=rear?new Section(split,thickness,s.Pilot,s.Outer):
                    new Section(0,split,s.Outer,s.Pilot);
                var pilot=rear?new Section(0,split,s.Pilot,s.Pilot):
                    new Section(split,thickness,s.Pilot,s.Pilot);
                var profile=new HoleProfile(thickness,new[]{cone,pilot});
                Need(profile.Type==HoleProfile.Shape.Countersink && profile.Through && profile.Rear==rear &&
                    profile.EntryAngle>0 && profile.EntryAngle<180 &&
                    (s.EntryAngle==0 || System.Math.Abs(profile.EntryAngle-s.EntryAngle)<.0001),
                    "沉头夹角与实测锥深不符。");
                return profile;
            }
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
                var profile=Measured(bore.Size,thickness);
                // Group verifies positive effective depth against the actual blind wall.
                Need(record.Purpose!=HoleDesign.Use.Thread || !profile.Through ||
                    System.Math.Abs(record.ThreadDepth-thickness)<1e-9,
                    "贯穿螺纹必须覆盖全厚。");
                sites[i]=new HoleDesign.Site(record.Site.Id,bore.X,bore.Y,profile);
            }
            HoleDesign.Group(sites,records,config,records[0].Revision);
            var sizes=new BoreGeometry.Spec[model.Length];
            for(int i=0;i<model.Length;i++)sizes[i]=new BoreGeometry.Spec(model[i].Size,records[i]);
            for(int i=0;i<model.Length;i++)model[i].Size=sizes[i];
        }
    }
}
