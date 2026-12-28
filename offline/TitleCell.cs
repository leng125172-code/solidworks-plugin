using System;
using System.IO;
using System.Runtime.Serialization;

namespace SWOffline.Layout {
    // Usable text area in sheet millimetres, measured from the bottom left.
    [DataContract]
    internal sealed class TitleCell {
        [DataMember] public double x,y,width,height;
        internal TitleCell Copy()=>(TitleCell)MemberwiseClone();
        internal void Validate(double w,double h,string target){
            if(!(x>=0 && y>=0 && width>0 && height>0 && x+width<=w && y+height<=h))
                throw new InvalidDataException("标题栏文字区应完整填写且位于纸幅内，请检查 "+target);
        }
        internal bool Overlaps(TitleCell b)=>
            Math.Min(x+width,b.x+b.width)-Math.Max(x,b.x)>1e-8 &&
            Math.Min(y+height,b.y+b.height)-Math.Max(y,b.y)>1e-8;
        internal bool Contains(double left,double bottom,double right,double top)=>
            left<right && bottom<top && left>=x && bottom>=y && right<=x+width && top<=y+height;
    }
}
