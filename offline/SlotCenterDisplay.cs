using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    internal static class SlotCenterDisplay {
        internal static bool Matches(IAnnotation mark,Point target,double tolerance){
            if(mark==null || !(mark.GetDisplayData() is IDisplayData data))return false;
            int n=data.GetLineCount();
            return n>=4 && SlotCenterLocation.Cross(Enumerable.Range(0,n)
                .Select(i=>data.GetLineAtIndex3(i) as double[]).ToArray(),target,tolerance);
        }
    }
}
