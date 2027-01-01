using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SWOffline.Layout {
    // Input IDs are persistent references within the resolved part. The caller
    // must resolve the actual design source before creating a Record.
    internal static class HoleDesign {
        internal enum Use { Plain, Pin, Thread }
        internal enum Entry { None, Chamfer, Protective }

        internal sealed class Site {
            internal readonly string Id;
            internal readonly double X,Y;
            internal readonly HoleProfile Profile;
            internal Site(string id,double x,double y,HoleProfile profile){
                Id=id;X=x;Y=y;Profile=profile;
            }
        }

        internal sealed class Record {
            internal readonly Site Site;
            internal readonly string Configuration,Revision,Basis,Tolerance;
            internal readonly Use Purpose;
            internal readonly double Nominal,Pitch,ThreadDepth;
            internal readonly bool LeftHand;
            internal readonly Entry EntryKind;
            internal Record(Site site,string config,string revision,Use use,string basis,
                            string tolerance="",double nominal=0,double pitch=0,double threadDepth=0,bool leftHand=false,
                            Entry entryKind=Entry.None){
                Site=site;Configuration=config;Revision=revision;Purpose=use;Basis=basis;
                Tolerance=tolerance;Nominal=nominal;Pitch=pitch;ThreadDepth=threadDepth;
                LeftHand=leftHand;EntryKind=entryKind;
            }
        }

        static void Require(bool ok,string reason,Site site=null){
            if(!ok)throw new InvalidDataException("H20 "+reason+
                (site==null?"":$"（孔中心 X={site.X}，Y={site.Y} mm）"));
        }
        static bool Present(string value)=>!String.IsNullOrWhiteSpace(value);
        static bool Same(HoleProfile a,HoleProfile b)=>
            a.Type==b.Type && a.Through==b.Through && a.Rear==b.Rear &&
            Math.Abs(a.Thickness-b.Thickness)<1e-9 && (a.TipAngle>0)==(b.TipAngle>0) &&
            Math.Abs(a.FullDepth-b.FullDepth)<=(a.TipAngle>0?1.0001e-6:1e-9) &&
            Math.Abs(a.TipAngle-b.TipAngle)<.0001 && a.Walls.Length==b.Walls.Length &&
            SameWalls(a,b);

        static bool SameWalls(HoleProfile a,HoleProfile b){
            bool sink=a.Type==HoleProfile.Shape.Countersink;
            bool shoulder=a.Type==HoleProfile.Shape.ConicalShoulder;
            if(sink && !(Math.Abs(a.EntryAngle-b.EntryAngle)<.0001))return false;
            if(shoulder && !(Math.Abs(a.ShoulderAngle-b.ShoulderAngle)<.0001))return false;
            int transition=sink?1:shoulder?2:-1;
            for(int i=0;i<a.Walls.Length;i++){
                var x=a.Walls[i];var y=b.Walls[i];
                // Only the internal cone/cylinder boundary is a derived depth.
                // The two rings are read at six-place model precision.
                if(x.A!=y.A || x.B!=y.B ||
                    Math.Abs(x.Start-y.Start)>=(i==transition?1.0001e-6:1e-9) ||
                    Math.Abs(x.End-y.End)>=(i+1==transition?1.0001e-6:1e-9))return false;
            }
            return true;
        }

        // Punctuation-only placeholders cannot identify a design or revision.
        internal static bool DesignBasis(string basis)=>Present(basis) && basis.Any(Char.IsLetterOrDigit);

        // Fit syntax and a site-specific design reference are both required.
        // Neither diameter nor a Wizard template establishes a fit.
        internal static bool PinFit(string basis,string tolerance,double nominal,double diameter,double pitch,double threadDepth)=>
            DesignBasis(basis) && Present(tolerance) &&
            Regex.IsMatch(tolerance,@"\A[A-Z]{1,2}[0-9]{1,2}\z") && Point.Finite(diameter) &&
            diameter>0 && nominal==diameter && pitch==0 && threadDepth==0;

        static void Validate(Site site,Record r){
            var p=site.Profile;
            Require(r.Site.X==site.X && r.Site.Y==site.Y && r.Site.Profile!=null &&
                    Same(p,r.Site.Profile),"孔位、厚度或孔型已变化，请重新核对设计。",site);
            Require(Present(r.Basis) && Point.Finite(r.Nominal) && Point.Finite(r.Pitch) &&
                    Point.Finite(r.ThreadDepth),"孔设计依据或参数缺失。",site);
            Require(!r.LeftHand || r.Purpose==Use.Thread,"仅螺纹孔允许指定左旋。",site);
            var wall=p.Walls[0];
            if(r.EntryKind!=Entry.None){
                bool chamfer=r.EntryKind==Entry.Chamfer && p.Type==HoleProfile.Shape.Countersink;
                bool protective=r.EntryKind==Entry.Protective && p.Type==HoleProfile.Shape.Counterbore;
                Require(r.Purpose==Use.Thread && DesignBasis(r.Basis) && p.Through && (chamfer || protective) &&
                    wall.A>r.Nominal,"螺纹孔口用途、设计依据、入口直径或贯穿孔型不符。",site);
                // Walls start at the machining face, including for rear entries.
                // A derived cone junction may need rounding to six decimal places.
                wall=p.Walls[1];
                Require(r.ThreadDepth<p.Thickness && Math.Abs(r.ThreadDepth-(wall.End-wall.Start))<=(chamfer?5.001e-7:1e-9),
                    "贯穿螺纹必须覆盖孔口以下的全部直壁。",site);
            }
            if(r.Purpose==Use.Plain){
                Require(p.Type!=HoleProfile.Shape.Countersink || DesignBasis(r.Basis),
                        "孔口锥面缺少沉头设计依据。",site);
                Require(r.Tolerance=="" && r.Nominal==0 && r.Pitch==0 && r.ThreadDepth==0,
                        "普通孔含有未解析的特殊要求。",site);
                return;
            }
            Require((p.Type==HoleProfile.Shape.Straight || r.EntryKind!=Entry.None) && Present(r.Tolerance),
                    "孔型或设计公差不匹配。",site);
            double diameter=wall.A;
            if(r.Purpose==Use.Pin){
                Require(PinFit(r.Basis,r.Tolerance,r.Nominal,diameter,r.Pitch,r.ThreadDepth),
                        "销孔设计依据、直径或配合信息不匹配。",site);
            }else{
                // Syntax/geometry checks only. No standard or pitch is inferred
                // from a pilot, and no thread depth can extend into a drill tip.
                Require(r.Purpose==Use.Thread && DesignBasis(r.Basis) && Regex.IsMatch(r.Tolerance,@"\A[0-9][A-Z]\z") &&
                        r.Nominal>diameter && r.Pitch>0 && r.Pitch<r.Nominal &&
                        r.ThreadDepth>0 && r.ThreadDepth<=p.Depth,
                        "内螺纹规格、等级或有效深度不匹配。",site);
            }
        }

        internal static Site[][] Group(Site[] actual,Record[] design,string config,string revision){
            Require(Present(config) && DesignBasis(revision) && actual!=null && actual.Length>0 &&
                    design!=null,"缺少配置、修订或孔设计清单。");
            var byId=new Dictionary<string,Record>(StringComparer.Ordinal);
            foreach(var r in design){
                Require(r?.Site!=null && Present(r.Site.Id) && r.Configuration==config &&
                        r.Revision==revision && !byId.ContainsKey(r.Site.Id),
                        "设计清单重复或配置、修订不符。",r?.Site);
                byId.Add(r.Site.Id,r);
            }
            var centers=new HashSet<(double,double)>();
            var groups=new List<List<Site>>();
            var keys=new List<Record>();
            foreach(var s in actual){
                Require(s!=null && Present(s.Id) && s.Profile!=null && Point.Finite(s.X) &&
                        Point.Finite(s.Y) && centers.Add((s.X,s.Y)) && byId.ContainsKey(s.Id),
                        "缺少逐孔设计依据，或同轴孔链尚未解析。",s);
                var r=byId[s.Id];
                byId.Remove(s.Id);
                Validate(s,r);
                int index=keys.FindIndex(k=>k.Basis==r.Basis && k.Purpose==r.Purpose && k.EntryKind==r.EntryKind &&
                    k.Tolerance==r.Tolerance &&
                    k.Nominal==r.Nominal && k.Pitch==r.Pitch && k.ThreadDepth==r.ThreadDepth && k.LeftHand==r.LeftHand &&
                    Math.Abs(k.Site.Profile.EntryAngle-r.Site.Profile.EntryAngle)<1e-7 &&
                    Math.Abs(k.Site.Profile.ShoulderAngle-r.Site.Profile.ShoulderAngle)<1e-7 &&
                    Math.Abs(k.Site.Profile.TipAngle-r.Site.Profile.TipAngle)<1e-7 &&
                    Same(k.Site.Profile,s.Profile));
                if(index<0){
                    index=groups.Count;
                    keys.Add(r);
                    groups.Add(new List<Site>());
                }
                groups[index].Add(s);
            }
            Require(byId.Count==0,"设计清单含失效的孔引用。");
            return groups.Select(g=>g.ToArray()).ToArray();
        }
    }
}
