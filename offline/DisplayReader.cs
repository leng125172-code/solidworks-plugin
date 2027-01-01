using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;

namespace SWOffline {
    // Only the caller's dimension or annotation, no document traversal or persistence.
    [ComVisible(false)]
    public sealed class DisplayReader {
        public sealed class Fragment {
            public string Text;
            public double[] RawPosition;
            public double RawHeight, RawAngle, RawWidth;
            public int ReferencePosition, Inverted;
        }
        public sealed class Snapshot {
            public int BlankSlots;
            internal double[] NoteExtent,NoteLeader,LowerNoteExtent;
            public readonly List<Fragment> Text = new List<Fragment>();
            public readonly List<double[]> Lines = new List<double[]>();
            public readonly List<string> Issues = new List<string>();
        }
        public static Snapshot Read(IDisplayDimension dimension) => ReadDisplay(dimension,null);
        internal static Snapshot ReadNote(INote note) => note==null?
            new Snapshot{Issues={"missing-note"}}:ReadDisplay(null,note);
        static Snapshot ReadDisplay(IDisplayDimension dimension,INote note) {
            var data = new Snapshot();
            if (dimension==null && note==null) { data.Issues.Add("missing-dimension"); return data; }
            try {
                var api = (dimension!=null?dimension.GetDisplayData():
                    ((IAnnotation)note.GetAnnotation())?.GetDisplayData()) as IDisplayData;
                if (api == null) { data.Issues.Add("missing-display-data"); return data; }
                if(note!=null){
                    data.NoteExtent=note.GetExtent() as double[];
                    if(data.NoteExtent==null)data.Issues.Add("missing-note-extent");
                    var ann=(IAnnotation)note.GetAnnotation();
                    if(ann.GetLeaderCount()==1)data.NoteLeader=ann.GetLeaderPointsAtIndex(0) as double[];
                }
                int textCount = api.GetTextCount(), lineCount = api.GetLineCount();
                if (textCount <= 0) data.Issues.Add("missing-text");
                for (int i=0; i<textCount; ++i) {
                    var pt = api.GetTextPositionAtIndex(i) as double[];
                    var text = api.GetTextAtIndex(i);
                    var h = api.GetTextHeightAtIndex(i);
                    var angle = api.GetTextAngleAtIndex(i);
                    if (text != null && String.IsNullOrWhiteSpace(text)) { data.BlankSlots++; continue; }
                    if (pt == null || pt.Length < 2 || Array.Exists(pt, Invalid) ||
                        String.IsNullOrWhiteSpace(text) || Invalid(h) || h<=0 || Invalid(angle)) {
                        data.Issues.Add("invalid-text-"+i+"-null:"+(text==null)+"-h:"+h+"-angle:"+angle+"-coords:"+(pt==null?0:pt.Length)); continue;
                    }
                    data.Text.Add(new Fragment { Text=text, RawPosition=pt, RawHeight=h, RawAngle=angle,
                        RawWidth=note==null?api.GetTextInBoxWidthAtIndex(i):0, ReferencePosition=note==null?api.GetTextRefPositionAtIndex(i):0,
                        Inverted=api.GetTextInvertAtIndex(i) });
                }
                if (textCount>0 && data.Text.Count==0) data.Issues.Add("no-visible-text");
                if (lineCount<=0) data.Issues.Add("no-line-data");
                for (int i=0; i<lineCount; ++i) {
                    var raw = api.GetLineAtIndex3(i) as double[];
                    if (raw==null || raw.Length==0 || Array.Exists(raw, Invalid)) {
                        data.Issues.Add("invalid-line-"+i); continue;
                    }
                    data.Lines.Add(raw);
                }
            } catch (COMException ex) { data.Issues.Add("COM-"+ex.HResult.ToString("X8")); }
            return data;
        }
        private static bool Invalid(double v) => Double.IsNaN(v) || Double.IsInfinity(v);
    }
}
