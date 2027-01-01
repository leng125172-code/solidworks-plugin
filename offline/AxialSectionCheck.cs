using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal static class AxialSectionCheck {
        // Model X or Y is normal to the cut, model Z is in the drawing plane.
        // Accept either viewing direction, but never a mirrored or skew basis.
        internal static void Verify(bool vertical,string label,double[] m,double mainScale,double cutScale,
                                    double[] line,double at,double low,double high){
            const double tol=1e-7;
            bool Unit(int i)=>Math.Abs(Math.Abs(m[i])-1)<tol;
            if(string.IsNullOrWhiteSpace(label) || m==null || m.Length<13 || !m.Take(13).All(Point.Finite) ||
               !(mainScale>0 && cutScale>0 && Point.Finite(mainScale) && Point.Finite(cutScale)) ||
               Math.Abs(mainScale-cutScale)>=tol || Math.Abs(m[12]-cutScale)>=tol ||
               !Unit(vertical?2:5) || !Unit(vertical?4:0) || !Unit(vertical?6:7) ||
               Enumerable.Range(0,9).Count(i=>Math.Abs(m[i])>=tol)!=3 ||
               Math.Abs(1+(vertical?m[2]*m[4]*m[6]:m[0]*m[5]*m[7]))>3*tol)
                throw new InvalidDataException("J14 剖视标识、方向或比例不符。");
            try{ChannelSheet.CheckCutLine(line,vertical,at,low,high);}
            catch(InvalidDataException e){
                // Show sheet coordinates only, never file names or model properties.
                string N(double v)=>Point.Finite(v) && Math.Abs(v)<10000?
                    v.ToString("0.0000",System.Globalization.CultureInfo.InvariantCulture):"?";
                string P(int i)=>line!=null && line.Length>i?N(line[i]*1000):"?";
                int last=line!=null && line.Length>=35?line.Length-35:0;
                string ends=$"{P(4)},{P(5)} / {P(7)},{P(8)} / {P(last+4)},{P(last+5)} / {P(last+7)},{P(last+8)}";
                string detail=$"纸面 mm，{(vertical?"X":"Y")} = {N(at)}，须覆盖 {N(low)} 至 {N(high)}。"+
                    $"\r\n首末段端点 {ends}。数据长度 {line?.Length??0}。";
                throw new InvalidDataException("J14 "+e.Message.Substring(4)+"\r\n"+detail,e);
            }
        }
    }
}
