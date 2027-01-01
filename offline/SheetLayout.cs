using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.sldworks;

namespace SWOffline.Layout {
    // A snapshot holds no COM objects. Unknown display conventions need review.
    internal sealed class Mark {
        public readonly List<Footprint> Text=new List<Footprint>();
        public readonly List<Footprint> Lines=new List<Footprint>();
        public readonly List<string> Review=new List<string>();
        readonly bool hole,linear,throughWidth,verticalText;
        internal readonly DisplayReader.Fragment SingleText;
        public Mark(IDisplayDimension d,DisplayReader.Snapshot data):this(data){
            if(data.Text.Count==1)SingleText=data.Text[0];
            hole=d.IsHoleCallout();
            var type=(swDimensionType_e)d.Type2;
            linear=!hole && (type==swDimensionType_e.swLinearDimension ||
                type==swDimensionType_e.swHorLinearDimension || type==swDimensionType_e.swVertLinearDimension);
            throughWidth=linear && data.Text.Count>0 &&
                string.Concat(data.Text.Select(t=>t.Text)).TrimEnd().EndsWith("贯穿",StringComparison.Ordinal);
            verticalText=throughWidth && Math.Abs(Math.Sin(data.Text[0].RawAngle))>.999;
        }
        public bool WidthLineHits(Mark other,bool vertical,double gap)=>
            Lines.Any(l=>l.AlongWidth(vertical) && other.Lines.Any(r=>r.AlongWidth(vertical) && l.Conflicts(r,gap)));
        public bool ThroughWidthsOverlap(Mark other,double gap)=>
            throughWidth && other.throughWidth && verticalText==other.verticalText &&
            WidthLineHits(other,verticalText,gap);
        public bool LeaderHitsLeader(Mark other,double gap)=>
            hole && other.hole && Footprint.LeaderConflict(Lines,other.Lines,gap);
        public bool LeaderHitsDimension(Mark other,double gap)=>
            ((hole && other.linear) || (linear && other.hole)) &&
            Lines.Any(a=>other.Lines.Any(b=>a.Conflicts(b,gap)));
        public Mark(DisplayReader.Snapshot data){
            Review.AddRange(data.Issues);
            if(data.NoteExtent!=null){
                var box=CalloutSearch.NoteBounds(data.NoteExtent);
                if(box==null || data.Text.Count==0 ||
                    data.Text.Any(t=>!Point.Finite(t.RawAngle) || Math.Abs(t.RawAngle)>1e-6 || t.Inverted!=0))
                    Review.Add("unsupported-note-extent");
                else {
                    Text.Add(CalloutSearch.LinkedText(box,data.NoteLeader,
                        data.Text.Select(f=>(new Point(f.RawPosition[0]*1000,f.RawPosition[1]*1000),f.RawHeight*1000))
                            .ToArray(),out var diagonal,data.LowerNoteExtent,data.Lines));
                    if(diagonal!=null)Lines.Add(diagonal);
                }
            }else foreach(var f in data.Text){
                if(f.ReferencePosition!=1 || f.Inverted!=0 || !Point.Finite(f.RawWidth) || f.RawWidth<=0){
                    Review.Add("unsupported-anchor-or-width");continue;
                }
                double w=f.RawWidth*1000,h=f.RawHeight*1000;
                var p=new Point(f.RawPosition[0]*1000,f.RawPosition[1]*1000);
                var u=new Point(Math.Cos(f.RawAngle),Math.Sin(f.RawAngle));
                var v=new Point(-u.Y,u.X);
                Text.Add(new Footprint(p+u*(w/2)+v*(h/2),w,h,f.RawAngle));
            }
            foreach(var l in data.Lines){
                if(l.Length!=10){Review.Add("unsupported-line");continue;}
                Lines.Add(Footprint.Segment(new Point(l[4]*1000,l[5]*1000),new Point(l[7]*1000,l[8]*1000)));
            }
            if(Text.Count==0)Review.Add("no-footprint");
        }
        // Compare distinct dimensions only: a dimension can include its own underline.
        public bool TextHits(Mark other,double gap)=>Text.Any(a=>other.Text.Any(b=>a.Conflicts(b,gap)));
        public bool Crosses(Mark other,double gap)=>Text.Any(a=>other.Lines.Any(b=>a.Conflicts(b,gap)));
    }
}
