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
            catch(InvalidDataException e){throw new InvalidDataException("J14 主视图剖切线偏离设计位置或未覆盖工件。",e);}
        }
    }
}
