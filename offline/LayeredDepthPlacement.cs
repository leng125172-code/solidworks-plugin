using System;
using System.Collections.Generic;
using System.Linq;

namespace SWOffline.Layout {
    // Signed sheet distances from cut.Start in the direction of cut.End.
    // A column is usable only when the entire depth is clear of other voids.
    internal static class LayeredDepthPlacement {
        const double Margin=3,Pitch=6,Reach=30,Tol=1e-6;

        internal static string StepRole(int index)=>"step"+index;
        sealed class Mouth {
            internal readonly int Site;
            internal readonly double Left,Right;
            internal readonly string[] Roles;
            internal Mouth(int site,LayeredSections.Band[] bands,double scale){
                Site=site;
                Left=bands.Min(b=>Math.Min(b.Left,b.TopLeft))*scale;
                Right=bands.Max(b=>Math.Max(b.Right,b.TopRight))*scale;
                if(site<0 && bands.Length>=3 && bands.All(b=>b.Left==b.TopLeft))
                    Roles=Enumerable.Range(0,bands.Length-1).Select(StepRole).ToArray();
                else if(site<0 && bands.Length==1 && bands[0].Left!=bands[0].TopLeft)
                    Roles=Array.Empty<string>(); // two end diameters, no depth
                else if(site<0 && bands.Length==4)
                    Roles=new[]{"land","pilot","web"};
                else if(site<0 && bands.Length==2 && (bands[0].Left==bands[0].Right ||
                    bands[1].TopLeft==bands[1].TopRight))
                    Roles=new[]{"web"};
                else if(site<0 && bands.Length==2 && bands.Any(b=>b.Left!=b.TopLeft))
                    Roles=new[]{"sink"};
                else if(bands.Length==1)
                    Roles=new[]{bands[0].Low==0?"rear":"front","web"};
                else if(bands[0].High<bands[1].Low)
                    Roles=new[]{"front","rear","web"};
                else if(bands[0].Low==0)
                    Roles=new[]{"shoulder"};
                else
                    Roles=new[]{"front","neck","web"};
            }
        }

        static IEnumerable<double> Columns(Mouth target,Mouth[] all,double end,string role){
            // Stop at the nearest material boundary, including wider hidden
            // layers and tapered feet. Do not jump across an unrelated cut.
            double lo=0,hi=end;
            foreach(var other in all){
                if(other==target)continue;
                if(other.Right<=target.Left)lo=Math.Max(lo,other.Right);
                else if(other.Left>=target.Right)hi=Math.Min(hi,other.Left);
                else yield break;
            }
            bool fixedSide=role.StartsWith("step",StringComparison.Ordinal) || role=="sink" || role=="land" || role=="pilot";
            bool right=(fixedSide && target.Left+target.Right>end) || role=="rear" || role=="neck" || (role=="web" && target.Roles[0]=="front" && target.Roles.Length==2);
            for(double offset=Margin;offset<=Reach;offset+=Pitch){
                double a=target.Left-offset,b=target.Right+offset;
                if(right && b<=hi-Margin+Tol)yield return b;
                if(fixedSide){
                    // Stay on the side of the selected pilot junction.
                    if(!right && a>=lo+Margin-Tol)yield return a;
                    continue;
                }
                if(a>=lo+Margin-Tol)yield return a;
                if(!right && b<=hi-Margin+Tol)yield return b;
            }
            // Keep outside dimensions close to the associated mouth. Only
            // the two endmost features may use their adjacent stock ends.
            if(fixedSide){
                if(right && hi==end && end-target.Right+Margin<=Reach)yield return end+Margin;
                if(!right && lo==0 && target.Left+Margin<=Reach)yield return -Margin;
                yield break;
            }
            bool leftEnd=lo==0 && target.Left+Margin<=Reach;
            bool rightEnd=hi==end && end-target.Right+Margin<=Reach;
            if(rightEnd && (!leftEnd || end-target.Right<target.Left))yield return end+Margin;
            if(leftEnd)yield return -Margin;
            if(rightEnd && leftEnd && end-target.Right>=target.Left)yield return end+Margin;
        }

        internal static bool Fits(LayeredSections cut,double scale){
            if(!(scale>0 && Point.Finite(scale)))return false;
            foreach(int i in cut.MixedAxialBores){
                if(StepWitness.IsTaper(cut,i)){
                    var b=cut.Voids.Single(v=>v.Site==~i);
                    double a=b.Right-b.Left,d=b.TopRight-b.TopLeft;
                    if(Math.Min(a,d)*scale<3 || Math.Abs(a-d)*scale<1)return false;
                }
                if(StepWitness.IsStep(cut,i)){
                    var steps=cut.Voids.Where(v=>v.Site==~i).OrderByDescending(v=>v.Right-v.Left).ToArray();
                    double previous=double.PositiveInfinity;
                    foreach(var b in steps){
                        double diameter=b.Right-b.Left;
                        if((previous-diameter)*scale<2 || diameter*scale<3 || (b.High-b.Low)*scale<1)return false;
                        previous=diameter;
                    }
                }
                if(!StepWitness.IsShoulder(cut,i))continue;
                var walls=cut.Voids.Where(v=>v.Site==~i).ToArray();
                if(walls.Any(v=>(v.High-v.Low)*scale<1) ||
                    walls.Where(v=>v.Left==v.TopLeft).Any(v=>(v.Right-v.Left)*scale<3))return false;
            }
            foreach(int id in cut.Targets){
                var bands=cut.Voids.Where(v=>v.Site==id).OrderBy(v=>v.Low).ToArray();
                if(bands.Length==0)return false;
                foreach(string key in new Mouth(id,bands,scale).Roles)
                    if(Plan(cut,id,key,scale).Length==0)return false;
            }
            return true;
        }

        internal static double[] Plan(LayeredSections cut,int site,string role,double scale){
            if(cut==null || !Point.Finite(scale) || scale<=0 || !Point.Finite(cut.Length*scale) ||
                !cut.Targets.Contains(site))return Array.Empty<double>();
            var all=cut.Voids.GroupBy(v=>v.Site).Select(g=>new Mouth(g.Key,
                g.OrderBy(b=>b.Low).ToArray(),scale)).OrderBy(m=>m.Left).ToArray();
            // Allocate the first choices together, so independently requested
            // front, rear and web dimensions cannot all claim the same gap.
            var occupied=new List<double>();
            double? selected=null;
            double[] candidates=null;
            foreach(var mouth in all.Where(m=>cut.Targets.Contains(m.Site))){
                foreach(var key in mouth.Roles){
                    var options=Columns(mouth,all,cut.Length*scale,key).ToArray();
                    var first=options.Where(c=>occupied.All(o=>Math.Abs(c-o)>=Pitch-Tol))
                        .Select(c=>(double?)c).FirstOrDefault();
                    if(first.HasValue)occupied.Add(first.Value);
                    if(mouth.Site==site && key==role){
                        selected=first;
                        candidates=options;
                    }
                }
            }
            if(!selected.HasValue)return Array.Empty<double>();
            return new[]{selected.Value}.Concat(candidates.Where(c=>occupied.All(o=>
                Math.Abs(c-o)>=Pitch-Tol))).ToArray();
        }
    }
}
