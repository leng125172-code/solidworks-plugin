using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal static class LayeredCutCheck {
        const double Tol=.001; // sheet mm
        internal static LayeredSections[] Required(LayeredPlate plate,LayeredCutLayout[] plan){
            var cuts=LayeredSections.Read(plate);
            if(plan==null || plan.Length!=cuts.Length || plan.Any(c=>c==null))
                throw new InvalidDataException($"G64 需要 {cuts.Length} 个剖视，布局不完整。请调整比例、视图间距或纸幅。");
            return cuts;
        }
        internal static string Label(LayeredCutLayout[] plan,int index){
            if(plan[index].ExistingLabel!=null)return plan[index].ExistingLabel;
            var taken=plan.Where(p=>p.ExistingLabel!=null).Select(p=>p.ExistingLabel.Trim()).ToArray();
            int skip=plan.Take(index).Count(p=>p.ExistingLabel==null);
            var result=Enumerable.Range(0,26).Select(i=>((char)('A'+i)).ToString())
                .Where(s=>!taken.Contains(s,StringComparer.OrdinalIgnoreCase)).Skip(skip).FirstOrDefault();
            if(result==null)throw new InvalidDataException("G63 剖切标识超出单页范围。");
            return result;
        }
        static void Need(bool ok){
            if(!ok)throw new InvalidDataException("G64 剖切线数量、覆盖范围、剖面方向或比例不符。");
        }
        internal static void Orientation(LayeredSections cut,double[] m,bool horizontal,double scale){
            var u=(cut.End-cut.Start)*(1/cut.Length);
            Need(m!=null && m.Length>=13 && m.Take(13).All(Point.Finite) &&
                scale>0 && Math.Abs(m[12]-scale)<1e-7 &&
                Math.Abs(Math.Abs(-u.Y*m[2]+u.X*m[5])-1)<1e-7 &&
                Math.Abs(m[8])<1e-7 && Math.Abs(m[horizontal?6:7])<1e-7 &&
                Math.Abs(Math.Abs(m[horizontal?7:6])-1)<1e-7);
        }
        internal static Point Local(LayeredSections cut,double[] p,double[] origin){
            Need(p!=null && p.Length>=3 && p.Take(3).All(Point.Finite) &&
                origin!=null && origin.Length==3 && origin.All(Point.Finite));
            var u=(cut.End-cut.Start)*(1/cut.Length);
            var d=new Point((p[0]-origin[0])*1000,(p[1]-origin[1])*1000)-cut.Start;
            Need(Math.Abs(d.X*u.Y-d.Y*u.X)<1e-5);
            return new Point(d.Dot(u),(p[2]-origin[2])*1000);
        }

        // Map model axes to actual sections without depending on view order or A/B/C names.
        internal static int[] MatchDrills(LayeredSections[] cuts,Func<Point,Point> project,double[][] lines,string[] labels,bool allowPartial=false){
            if(cuts==null || cuts.Length==0 || project==null || lines==null || labels==null ||
                lines.Length==0 || lines.Length>cuts.Length || (!allowPartial && lines.Length!=cuts.Length) ||
                labels.Length!=lines.Length || labels.Any(string.IsNullOrWhiteSpace) ||
                labels.Select(l=>l.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=lines.Length)return null;
            var result=Enumerable.Repeat(-1,cuts.Length).ToArray();
            var used=new bool[lines.Length];
            for(int i=0;i<cuts.Length;i++){
                var a=project(cuts[i].Start);var b=project(cuts[i].End);
                for(int j=0;j<lines.Length;j++){
                    try{Line(lines[j],a,b);}
                    catch(InvalidDataException){continue;}
                    if(result[i]!=-1 || used[j])return null;
                    used[j]=true;
                    result[i]=j;
                }
            }
            return used.All(x=>x)?result:null;
        }

        // GetLineInfo coordinates belong to the parent view sketch.
        // Apply its inverse transform once, keeping metres until Line.
        internal static double[] SheetLine(double[] data,double[] inverse){
            Need(data!=null && data.Length>0 && data.Length%6==0 && data.All(Point.Finite));
            Need(inverse!=null && inverse.Length>=13 && inverse.Take(13).All(Point.Finite) && inverse[12]>0);
            var result=new double[data.Length];
            for(int i=0;i<data.Length;i+=3)
                for(int j=0;j<3;j++)
                    result[i+j]=inverse[9+j]+inverse[12]*(data[i]*inverse[j]+data[i+1]*inverse[3+j]+data[i+2]*inverse[6+j]);
            Need(result.All(Point.Finite));
            return result;
        }
        // IDrSection.GetLineInfo returns XYZ endpoint pairs for this
        // labelled section. Never match a nearby parallel cut by order.
        internal static void Line(double[] data,Point start,Point end){
            Need(data!=null && data.Length>0 && data.Length%6==0 && data.All(Point.Finite));
            var d=end-start;
            double length=Math.Sqrt(d.Dot(d));
            Need(length>Tol);
            var u=d*(1/length);
            double low=double.PositiveInfinity,high=double.NegativeInfinity;
            double Along(int i){
                var p=new Point(data[i]*1000,data[i+1]*1000)-start;
                Need(Math.Abs(p.X*u.Y-p.Y*u.X)<=Tol);
                return p.Dot(u);
            }
            for(int i=0;i<data.Length;i+=6){
                double a=Along(i),b=Along(i+3);
                Need(Math.Abs(b-a)>Tol);
                low=Math.Min(low,Math.Min(a,b));high=Math.Max(high,Math.Max(a,b));
            }
            Need(low<=Tol && high>=length-Tol);
        }
    }
}
