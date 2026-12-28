using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // Only a single, confirmed group on an isolated working copy. The first
    // dimension is the fixed datum. Callers discard the copy on any failed check.
    internal static class OrdinateLayout {
        static double[] Position(IDisplayDimension d)=>
            (double[])((IAnnotation)d.GetAnnotation()).GetPosition();

        public static bool IsClear(IList<IDisplayDimension> group,double gap){
            var marks=group.Select(d=>new Mark(DisplayReader.Read(d))).ToList();
            if(marks.Count<2 || marks.Any(m=>m.Review.Count!=0))return false;
            for(int i=0;i<marks.Count;i++)
                for(int j=0;j<i;j++)
                    if(marks[i].TextHits(marks[j],gap)||marks[i].Crosses(marks[j],0)||
                       marks[j].Crosses(marks[i],0))return false;
            return true;
        }

        public static string Spread(IModelDoc2 doc,IList<IDisplayDimension> group,
                                   int axis,double limitMm,double gap,bool reversed=false){
            if(axis<0||axis>1||group.Count<2||!Point.Finite(gap)||gap<0)return "review";
            var origins=group.Select(Position).ToArray();
            var values=group.Select(d=>d.GetDimension2(0).SystemValue).ToArray();
            double pitch=0;
            for(int i=0;i<group.Count;i++){
                var d=group[i];
                var snapshot=DisplayReader.Read(d);
                if((d.Type2!=1 && d.Type2!=(axis==0?7:8)) ||
                   ((IAnnotation)d.GetAnnotation()).IsDangling() ||
                   new Mark(snapshot).Review.Count!=0 || snapshot.Text.Count!=1 ||
                   (i==0?Math.Abs(values[i])>1e-8:values[i]<=values[i-1]))return "review";
                var f=snapshot.Text[0];
                if(Math.Abs(axis==0?Math.Cos(f.RawAngle):Math.Sin(f.RawAngle))>1e-5)return "review";
                pitch=Math.Max(pitch,f.RawHeight*1000*1.30+gap+.25);
            }

            var anchors=origins.Select(p=>p[axis]*1000).ToArray();
            // Poppler word boxes for the GB test font are about 1.27 times
            // nominal height. Require the reserved pitch even after AutoJog.
            double sign=reversed?-1:1;
            if(sign*anchors.Last()<=sign*limitMm && anchors.Skip(1).Select((a,i)=>sign*(a-anchors[i]))
                .All(distance=>distance>=pitch-1e-6) && IsClear(group,gap))return "unchanged";
            var desired=OrdinateSpacing.Solve(anchors,pitch,limitMm,reversed);
            if(desired==null)return "review";
            for(int i=1;i<group.Count;i++){
                if(Math.Abs(anchors[i]-desired[i])<.001)continue;
                var p=(double[])origins[i].Clone();
                p[axis]=desired[i]/1000;
                group[i].Jogged=true;
                if(!((IAnnotation)group[i].GetAnnotation()).SetPosition2(p[0],p[1],p[2]))
                    return "discard";
            }
            doc.ForceRebuild3(false);
            for(int i=0;i<group.Count;i++){
                var p=Position(group[i]);
                if(Math.Abs(p[axis]*1000-desired[i])>.01 ||
                   Math.Abs(p[1-axis]-origins[i][1-axis])>1e-5 ||
                   Math.Abs(group[i].GetDimension2(0).SystemValue-values[i])>1e-8 ||
                   ((IAnnotation)group[i].GetAnnotation()).IsDangling())return "discard";
            }
            return IsClear(group,gap)?"adjusted":"discard";
        }
    }
}
