using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;

namespace SWOffline.Layout {
    internal sealed class ShaftProfile {
        internal readonly struct Band {
            internal readonly double Start,End,Diameter;
            internal double Width=>End-Start;
            internal Band(double start,double end,double diameter){Start=start;End=end;Diameter=diameter;}
        }
        internal readonly struct Dimension {
            internal readonly double X,D,End,EndD;
            internal readonly string Role;
            internal bool Radial=>D==EndD && X==End;
            internal double Value=>Radial?D:End-X;
            internal Dimension(string role,Band band,bool diameter){
                Role=role;X=band.Start;D=EndD=band.Diameter;End=diameter?X:band.End;
            }
            internal Dimension(string role,Band first,Band last){
                Role=role;X=first.Start;D=first.Diameter;End=last.End;EndD=last.Diameter;
            }
        }
        internal readonly double Length;
        internal readonly Band[] Bands,Grooves;
        internal readonly double Pitch;
        static void Need(bool ok,string reason){
            if(!ok)throw new InvalidDataException("J01 "+reason);
        }
        static bool Close(double a,double b)=>Math.Abs(a-b)<1e-6;
        internal ShaftProfile(double length,double volume,Band[] bands){
            Need(bands!=null && bands.Length>=3 && bands.Length%2==1 &&
                Point.Finite(length) && length>0 && Point.Finite(volume) && volume>0,"轴段或体积缺失。");
            Length=length;
            Bands=bands.OrderBy(b=>b.Start).ToArray();
            double at=0,sum=0;
            for(int i=0;i<Bands.Length;i++){
                var b=Bands[i];
                Need(Close(b.Start,at) && b.Width>1e-6 && b.Diameter>1e-6 &&
                    (i==0 || (i%2==1?Bands[i-1].Diameter-b.Diameter:b.Diameter-Bands[i-1].Diameter)>1e-6),
                    "轴段不连续或无法确认环槽两侧台肩。");
                sum+=Math.PI*.25*b.Diameter*b.Diameter*b.Width;
                at=b.End;
            }
            Need(Close(at,length) && Point.Finite(sum) && Math.Abs(sum-volume)<=Math.Max(.00001,volume*1e-7),
                "轴长或体积不符，检查内孔、倒角或复合切除。");
            Grooves=Bands.Where((b,i)=>i%2==1).ToArray();
            if(Grooves.Length>1){
                Pitch=Grooves[1].Start-Grooves[0].Start;
                Need(Grooves.Select((g,i)=>Close(g.Start,Grooves[0].Start+i*Pitch) &&
                    Close(g.Width,Grooves[0].Width) && Close(g.Diameter,Grooves[0].Diameter)).All(x=>x)
                    && Bands.Where((b,i)=>i%2==0).All(b=>Close(b.Diameter,Bands[0].Diameter)),
                    "多环槽节距、宽度、槽底或轴径不一致。");
            }
        }

        // Literal design record on the active configuration. Verify every
        // station, not only the nominal groove width or the number of rings.
        internal string Bind(string config,string record){
            var fields=(record??"").Split('|');
            Need(fields.Length==5 && fields[0]=="V1" && !String.IsNullOrWhiteSpace(config) &&
                fields[1]==config && fields[2].Length>0 && fields[2].Trim()==fields[2] &&
                !record.Any(char.IsControl),"请提供当前配置的 SWP_Shaft 设计依据及版本。");
            var stations=fields[4].Split(';');
            Need(stations.Length==Bands.Length,"设计轴段数与实体不符。");
            bool Number(string s,double expected)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out double value) && Close(value,expected);
            for(int i=0;i<Bands.Length;i++){
                var row=stations[i].Split(',');
                Need(row.Length==2 && Number(row[0],Bands[i].End) && Number(row[1],Bands[i].Diameter),
                    $"第 {i+1} 段终点或直径与设计不符。");
            }
            bool shoulder=!Close(Bands.First().Diameter,Bands.Last().Diameter);
            switch(fields[3]){
                case "CLIP":Need(!shoulder && Grooves.Length==1,"外卡簧槽须为等径轴单槽。");return "外卡簧槽";
                case "RELIEF":Need(shoulder && Grooves.Length==1,"退刀槽缺少轴肩。");return "轴肩退刀槽";
                case "OIL":Need(!shoulder,"油槽轴径不一致。");return "环形油槽";
                default:throw new InvalidDataException("J01 缺少受支持的环槽用途。");
            }
        }
        // A shoulder has two concentric rims at the same axial station. Either
        // rim witnesses a length, but never substitute it for a band diameter.
        internal Func<T[],bool> Witness<T>(Dimension spec,Func<double,double,T> ring,Func<T,T,bool> same){
            if(spec.Radial){
                var band=Bands.Single(b=>b.Start==spec.X && b.Diameter==spec.D);
                var a=ring(band.Start,band.Diameter);
                var bEnd=ring(band.End,band.Diameter);
                return refs=>refs!=null && refs.Length==1 && (same(a,refs[0]) || same(bEnd,refs[0]));
            }
            T[] At(double x)=>Bands.Where(b=>Close(b.Start,x) || Close(b.End,x))
                .Select(b=>ring(Close(b.Start,x)?b.Start:b.End,b.Diameter)).ToArray();
            var left=At(spec.X);
            var right=At(spec.End);
            bool Pair(T a,T b)=>left.Any(e=>same(e,a)) && right.Any(e=>same(e,b));
            return refs=>refs!=null && refs.Length==2 && !same(refs[0],refs[1]) &&
                (Pair(refs[0],refs[1]) || Pair(refs[1],refs[0]));
        }

        internal static bool UseDetail(string role,bool needsDetail,int mainCount,int localCount,int otherCount){
            if(otherCount!=0 || mainCount+localCount>1 || (!needsDetail && localCount!=0))
                throw new InvalidDataException("J05 "+role+" 存在重复标注或视图不符，请核对主视及局部图。");
            return needsDetail && mainCount==0;
        }

        internal IEnumerable<Dimension> Dimensions(){
            yield return new Dimension("总长",Bands.First(),Bands.Last());
            yield return new Dimension("轴径",Bands.First(),true);
            if(!Close(Bands.First().Diameter,Bands.Last().Diameter))
                yield return new Dimension("另一端轴径",Bands.Last(),true);
            if(Grooves.Length==1 && Close(Bands.First().Diameter,Bands.Last().Diameter))
                yield return new Dimension("右端留边",Bands.Last(),false);
            else yield return new Dimension("左端定位",Bands.First(),false);
            for(int i=0;i<Grooves.Length;i++){
                var g=Grooves[i];
                yield return new Dimension($"槽 {i+1} 宽",g,false);
                yield return new Dimension($"槽 {i+1} 底径",g,true);
                if(i>0)yield return new Dimension($"节距 {i}",Grooves[i-1],
                    new Band(g.Start,g.Start,g.Diameter));
            }
        }
    }
}
