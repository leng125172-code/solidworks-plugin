using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static SWOffline.Layout.BoreGeometry;
using Section=SWOffline.Layout.HoleProfile.Section;

namespace SWOffline.Layout {
    // Model-space check for the three-view plate. The caller supplies a fresh
    // solid read and the result of ModelHoleSchedule.Bind for this configuration.
    // This does not replace named-edge, thread, drawing or callout checks.
    internal static class BoreSectionAudit {
        internal sealed class Row {
            internal readonly string Id;
            internal readonly double X,Y,Remaining;
            internal readonly Side Face;
            internal readonly bool Through;
            internal readonly Section[] Segments;

            internal Row(string id,AxialProfiles axis,Spec bound){
                Id=id;X=axis.X;Y=axis.Y;Face=bound.Face;
                var p=axis.Profile;
                Through=p.Through;
                Remaining=p.Remaining;
                // HoleProfile has already reversed rear entries. Depth starts
                // at the machining face. Include the apex in the stock check.
                var segments=p.Walls.ToList();
                if(p.TipAngle>0)segments.Add(new Section(p.Depth,p.FullDepth,segments.Last().B,0));
                Segments=segments.ToArray();
            }
        }

        static void Need(bool ok,string message){
            if(!ok)throw new InvalidDataException("H31 "+message);
        }

        static HoleDesign.Record[] Parse(string stamp,string config,int count){
            Need(!String.IsNullOrWhiteSpace(stamp),"缺少逐孔设计清单。");
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var line in stamp.Split('\n')){
                int split=line.IndexOf('=');
                Need(split>0 && !fields.ContainsKey(line.Substring(0,split)),"设计字段缺失或重复。");
                fields.Add(line.Substring(0,split),line.Substring(split+1));
            }
            Need(fields.Count==count+1,"孔数与逐孔设计记录数不符。");
            return HoleSchedule.Read(k=>fields.TryGetValue(k,out var v)?v:null,config,count);
        }

        static bool SameSpec(Spec actual,Spec expected){
            // Arrays in Spec have reference equality. Compare each transition
            // explicitly, including internal steps with identical outer rims.
            return actual.Type==expected.Type && actual.Face==expected.Face &&
                actual.Pilot==expected.Pilot && actual.Outer==expected.Outer &&
                actual.Depth==expected.Depth && actual.Stock==expected.Stock &&
                actual.EntryAngle==expected.EntryAngle && actual.ShoulderAngle==expected.ShoulderAngle &&
                actual.TipHeight==expected.TipHeight && actual.TipAngle==expected.TipAngle &&
                actual.EntryKind==expected.EntryKind && actual.Purpose==expected.Purpose && actual.Basis==expected.Basis &&
                actual.Tolerance==expected.Tolerance && actual.Nominal==expected.Nominal &&
                actual.LeftHand==expected.LeftHand && actual.Pitch==expected.Pitch && actual.ThreadDepth==expected.ThreadDepth &&
                (expected.Steps==null?actual.Steps==null:
                    actual.Steps!=null && actual.Steps.SequenceEqual(expected.Steps));
        }

        internal static Row[] Check(AxialProfiles[] measured,BoreGeometry[] scheduled,
                string stamp,string configuration,double thicknessMm){
            Need(Point.Finite(thicknessMm) && thicknessMm>0,"板厚无效。");
            Need(measured!=null && measured.Length>0 && scheduled!=null &&
                scheduled.Length==measured.Length,"孔壁与绑定孔位数量不一致。");
            Need(measured.All(a=>a!=null) && scheduled.All(b=>b!=null) &&
                measured.Select(a=>(a.X,a.Y)).Distinct().Count()==measured.Length &&
                scheduled.Select(b=>(b.X,b.Y)).Distinct().Count()==scheduled.Length,
                "存在重复或缺失的孔轴。");
            var axes=measured.ToDictionary(a=>(a.X,a.Y));
            var bound=scheduled.ToDictionary(b=>(b.X,b.Y));
            HoleDesign.Record[] records;
            try{
                records=Parse(stamp,configuration,measured.Length);
                // Validate against measured, not the schedule's own profiles.
                // This also checks the derived tip, cone and shoulder depths at
                // the six-place ring precision used by BoreReader.
                var sites=records.Select(r=>{
                    var s=r.Site;
                    Need(axes.TryGetValue((s.X,s.Y),out var axis),$"{s.Id} X={s.X} Y={s.Y} 缺少实际孔轴。");
                    return new HoleDesign.Site(s.Id,axis.X,axis.Y,axis.Profile);
                }).ToArray();
                HoleDesign.Group(sites,records,configuration,records[0].Revision);
            }catch(InvalidDataException e) when(e.Message.StartsWith("H20 ")){
                throw new InvalidDataException("H31 "+e.Message,e);
            }
            return records.Select(r=>{
                var site=r.Site;
                var axis=axes[(site.X,site.Y)];
                string label=$"{site.Id} X={axis.X} Y={axis.Y} ";
                var expected=new Spec(ForCallout(axis,true).Size,r);
                Need(bound.TryGetValue((axis.X,axis.Y),out var bore) && SameSpec(bore.Size,expected),
                    label+"孔段、加工面或绑定的设计要求已变化。");
                // Compare material removed by the bound dimensions to the
                // original, front-to-back solid rings, before normalization.
                double removed=bore.Size.RemovedVolume(thicknessMm);
                Need(Point.Finite(removed) && Math.Abs(removed-axis.RemovedVolume)<=
                    Math.Max(.0001,axis.RemovedVolume*1e-8),label+"绑定尺寸与实际孔段去除体积不符。");
                var row=new Row(site.Id,axis,bore.Size);
                Need(Math.Abs(axis.Profile.Thickness-thicknessMm)<1e-9 &&
                    (row.Through?row.Remaining==0:row.Remaining>0) &&
                    Math.Abs(row.Remaining-site.Profile.Remaining)<=(axis.Profile.TipAngle>0?1.0001e-6:1e-9),
                    label+"板厚、贯穿状态或孔底余厚不符。");
                return row;
            }).ToArray();
        }
    }
}
