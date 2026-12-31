using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    internal static class WizardTap {
        // A view may hide some threads. A count alone never confirms a site.
        internal static void CheckCount(string view,int visible,int declared){
            if(visible<0 || visible>declared)
                throw new InvalidDataException($"H44 视图 {view} 装饰螺纹数 {visible}，设计清单声明 {declared} 处，请逐孔核对。");
        }

        // Main and back are normal to the plate. A cosmetic thread can be
        // rendered in several arcs. All fragments must refer to the same site.
        internal static void CheckArcs(string view,BoreGeometry[] holes,double[] m,double[][][] objects){
            void Need(bool ok,string why){
                if(!ok)throw new InvalidDataException($"H45 视图 {view} "+why);
            }
            Need(holes!=null && objects!=null && m!=null && m.Length>=13 &&
                m.Take(13).All(Point.Finite) && m[12]>0 && Math.Abs(Math.Abs(m[0])-1)<1e-8 &&
                Math.Abs(m[4]-1)<1e-8 && Math.Abs(m[8]-m[0])<1e-8 &&
                new[]{1,2,3,5,6,7}.All(i=>Math.Abs(m[i])<1e-8),"孔口投影变换无效。");
            var taps=holes.Where(b=>b.Size.Purpose==HoleDesign.Use.Thread).ToArray();
            var used=new HashSet<BoreGeometry>();
            foreach(var arcs in objects){
                Need(arcs!=null && arcs.Length>0,"装饰螺纹缺少可核对的圆弧。");
                BoreGeometry site=null;
                foreach(var arc in arcs){
                    Need(arc!=null && arc.Length==17 && arc.All(Point.Finite) &&
                        Math.Abs(Math.Abs(arc[15])-1)<1e-8 && Math.Abs(arc[13])<1e-8 &&
                        Math.Abs(arc[14])<1e-8,"装饰螺纹圆弧数据不完整。");
                    double x=(arc[10]-m[9])*1000/(m[12]*m[0]),y=(arc[11]-m[10])*1000/m[12];
                    double Diameter(int i){
                        double dx=arc[i]-arc[10],dy=arc[i+1]-arc[11];
                        return 2000*Math.Sqrt(dx*dx+dy*dy)/m[12];
                    }
                    var hits=taps.Where(b=>Math.Abs(b.X-x)<.001 && Math.Abs(b.Y-y)<.001).ToArray();
                    string location=$"X={x:0.###} Y={y:0.###} mm ";
                    Need(hits.Length==1,location+"装饰螺纹没有唯一的设计孔位。");
                    var hit=hits[0];
                    Need(site==null || site==hit,location+"同一装饰螺纹跨越多个孔位。");
                    Need(Math.Abs(Diameter(4)-hit.Size.Nominal)<.001 &&
                        Math.Abs(Diameter(7)-hit.Size.Nominal)<.001,location+"装饰螺纹大径与设计不符。");
                    site=hit;
                }
                Need(used.Add(site),$"X={site.X} Y={site.Y} mm 孔位存在重复装饰螺纹。");
            }
        }

        // A schedule describes intent. Each declared tap also needs a checked
        // native feature at that site; a same-diameter pilot elsewhere cannot count.
        internal static void CheckSites(HoleDesign.Record[] records,IEnumerable<string> verified){
            var ids=new HashSet<string>(verified,StringComparer.Ordinal);
            foreach(var record in records.Where(r=>r.Purpose==HoleDesign.Use.Thread)){
                var site=record.Site;
                if(!ids.Contains(site.Id))
                    throw new InvalidDataException($"H43 {site.Id} X={site.X} Y={site.Y} mm 缺少可核对的原生攻丝定义，请核对底孔和设计清单。");
            }
        }

        internal static bool Tap(string kind)=>kind!=null && kind.StartsWith("swTap",StringComparison.Ordinal);

        internal static void Check(string kind,string size,string grade,double nominalMm,double depthMm,
                                   HoleDesign.Record record,string location,bool? cosmeticThrough=null,double? verifiedBlindDrill=null){
            void Need(bool ok,string reason){
                if(!ok)throw new InvalidDataException("H43 "+location+" "+reason);
            }
            if(!Tap(kind)){
                Need(kind!=null && (kind.StartsWith("swHole",StringComparison.Ordinal) ||
                    kind.StartsWith("swCounter",StringComparison.Ordinal) ||
                    kind=="swSimple" || kind=="swSimpleDrilled" || kind=="swTapered" || kind=="swTaperedDrilled"),
                    "异型孔向导类型未核实，不能按普通孔交付。");
                Need(record?.Purpose!=HoleDesign.Use.Thread,"异型孔向导未声明攻丝，逐孔清单却指定螺纹。");
                return;
            }
            Need(record?.Purpose==HoleDesign.Use.Thread && record.Site?.Profile!=null &&
                !String.IsNullOrWhiteSpace(record.Basis),"异型孔向导声明攻丝，请补齐当前配置的螺纹设计依据。");
            bool full=kind=="swTapThruThreadThru";
            bool through=full || kind=="swTapThru" || kind=="swTapThruCosmeticThread";
            Need(through || kind=="swTapBlind" || kind=="swTapBlindCosmeticThread",
                "此复合攻丝类型尚未核实。");
            // TC-TAP-03. The profile has already been matched against the
            // current body and the named rim. A blind Wizard can outgrow the
            // stock. Only the *thread* depth and a full-thickness design
            // corroborate a through tap. Pilot penetration alone never does.
            var profile=record.Site.Profile;
            // 2021 SP5.1 can limit the returned cosmetic thread to the
            // exit face. Exact equality needs independent blind pilot data.
            // The API returned 10.000000000000002 mm at a 10 mm exit.
            // Limit this tolerance to arithmetic noise in the converted value.
            bool atExit=kind=="swTapBlindCosmeticThread" && Math.Abs(depthMm-profile.Thickness)<1e-9 &&
                verifiedBlindDrill.HasValue && Point.Finite(verifiedBlindDrill.Value) &&
                verifiedBlindDrill.Value>profile.Thickness+1e-6;
            bool crossesStock=!through && profile.Through && profile.Type==HoleProfile.Shape.Straight &&
                cosmeticThrough==null && Point.Finite(depthMm) && (depthMm>profile.Thickness+1e-6 || atExit) &&
                record.ThreadDepth==profile.Thickness;
            Need(profile.Through==through || crossesStock,"底孔贯穿状态与向导不符。");
            Need(Point.Finite(nominalMm) && nominalMm>0 && Math.Abs(nominalMm-record.Nominal)<1e-6 &&
                !String.IsNullOrWhiteSpace(grade) && grade==record.Tolerance,"公称直径或内螺纹等级与向导不符。");
            // A size without pitch can corroborate the diameter only. Never
            // infer a coarse pitch. The schedule and native label must agree.
            var m=Regex.Match(size??"",@"\AM([0-9]+(?:[.,][0-9]+)?)(?: *[xX×] *([0-9]+(?:[.,][0-9]+)?))?(?:-(LH|RH))?\z");
            bool Number(string s,double value)=>double.TryParse(s.Replace(',','.'),NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out var n) && n==value && n>0;
            Need(m.Success && Number(m.Groups[1].Value,record.Nominal) &&
                (!m.Groups[2].Success || Number(m.Groups[2].Value,record.Pitch)),
                "向导规格中的直径或螺距与清单不符。");
            Need(!m.Groups[3].Success || (m.Groups[3].Value=="LH")==record.LeftHand,
                "向导旋向与当前配置的逐孔设计依据不符。");
            // A through pilot may have a partial thread. Only an explicit
            // through-all thread end can explain a zero numeric depth.
            if(cosmeticThrough==true){
                Need(kind=="swTapThruCosmeticThread","装饰螺纹结束条件与孔型冲突。");
                full=true;
            }
            if(record.EntryKind!=HoleDesign.Entry.None){
                // The through Wizard measures from the original stock face.
                // Only the surviving straight cylinder can carry full threads.
                Need(full && profile.Through && profile.Walls.Length==2 &&
                    (record.EntryKind==HoleDesign.Entry.Chamfer && profile.Type==HoleProfile.Shape.Countersink ||
                     record.EntryKind==HoleDesign.Entry.Protective && profile.Type==HoleProfile.Shape.Counterbore) &&
                    Math.Abs(record.ThreadDepth-(profile.Walls[1].End-profile.Walls[1].Start))<=5.001e-7 &&
                    Point.Finite(depthMm) && (depthMm==0 || Math.Abs(depthMm-profile.Thickness)<1e-6),
                    "组合螺纹须核实贯穿向导和孔口以下的有效牙深。");
                return;
            }
            if(full)Need(Math.Abs(record.ThreadDepth-record.Site.Profile.Thickness)<1e-6,
                "贯穿螺纹与清单有效深度不符。");
            Need(Point.Finite(depthMm) && (crossesStock || full && depthMm==0 || depthMm>0 &&
                Math.Abs(depthMm-record.ThreadDepth)<1e-6),"有效螺纹深度与向导不符。");
        }
    }
}
