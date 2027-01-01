using System;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    internal static partial class CompoundNotes {
        // Both rows contain only live dimension references. A group id is a
        // lookup hint, never a substitute for verifying the dimensions and rim.
        const string TopTag="SWPA_T_";
        const string CutTag="SWPA_C_";
        internal sealed partial class Pair {
            internal INote Cut;
            internal string Linked=>(Note.PropertyLinkedText??String.Empty).Trim(' ','\u00a0')+"\n"+Cut.PropertyLinkedText;
            // SetPosition2 addresses a single annotation even after CreateGroup.
            // MoveOrCopy also acts on the explicit selection. Translate exactly
            // the two tagged members together in one native command. An interactive
            // drag of a single member is a separate group acceptance check.
            internal bool MoveTo(IModelDoc2 doc,double x,double y){
                var top=(IAnnotation)Note.GetAnnotation();
                var pos=(double[])top.GetPosition();
                if(Math.Abs(pos[0]-x)<1e-9 && Math.Abs(pos[1]-y)<1e-9)return true;
                doc.ClearSelection2(true);
                try{
                    if(!top.Select3(false,null))return false;
                    var selection=(ISelectionMgr)doc.SelectionManager;
                    int count=selection.GetSelectedObjectCount2(-1);
                    if(count==1){
                        var lower=(IAnnotation)Cut.GetAnnotation();
                        if(!lower.Select3(true,null))return false;
                        count=selection.GetSelectedObjectCount2(-1);
                    }
                    if(count!=2)return false;
                    bool head=false,child=false;
                    for(int i=1;i<=count;i++){
                        var obj=selection.GetSelectedObject6(i,-1);
                        var member=obj as INote ?? (obj as IAnnotation)?.GetSpecificAnnotation() as INote;
                        if(member==null)return false;
                        if(member.TagName==Note.TagName)head=true;
                        else if(member.TagName==Cut.TagName)child=true;
                        else return false;
                    }
                    if(!head || !child)return false;
                    doc.Extension.MoveOrCopy(false,1,true,pos[0],pos[1],pos[2],x,y,pos[2]);
                    return true;
                }finally{doc.ClearSelection2(true);}
            }
            internal Point RowOffset(){
                var a=(double[])((IAnnotation)Note.GetAnnotation()).GetPosition();
                var b=(double[])((IAnnotation)Cut.GetAnnotation()).GetPosition();
                return new Point((b[0]-a[0])*1000,(b[1]-a[1])*1000);
            }
            internal string Signature {
                get{
                    var p=(double[])((IAnnotation)Cut.GetAnnotation()).GetPosition();
                    return Note.TagName+"|"+Linked+"|"+Math.Round(p[0],6)+"|"+Math.Round(p[1],6);
                }
            }
            internal DisplayReader.Snapshot Read(){
                var top=DisplayReader.ReadNote(Note);
                var lower=DisplayReader.ReadNote(Cut);
                Require(top.Text.Count==1 && lower.Text.Count>0,"显示值与模型引用不符");
                top.Text[0].Text=top.Text[0].Text.Trim(' ','\u00a0');
                // A leaderless text-only chamfer row legitimately has no lines.
                top.Issues.AddRange(lower.Issues.Where(issue=>issue!="no-line-data"));
                top.Text.AddRange(lower.Text);
                top.Lines.AddRange(lower.Lines);
                if(top.NoteExtent?.Length==6 && lower.NoteExtent?.Length==6){
                    top.LowerNoteExtent=lower.NoteExtent;
                    for(int i=0;i<3;i++){
                        top.NoteExtent[i]=Math.Min(top.NoteExtent[i],lower.NoteExtent[i]);
                        top.NoteExtent[i+3]=Math.Max(top.NoteExtent[i+3],lower.NoteExtent[i+3]);
                    }
                }else top.Issues.Add("missing-note-extent");
                return top;
            }
        }
        static Pair[] ReadGroups(INote[] notes){
            INote[] Tagged(string prefix)=>notes.Where(n=>(n.TagName??"").StartsWith(prefix,StringComparison.Ordinal)).ToArray();
            var heads=Tagged(TopTag);
            var cuts=Tagged(CutTag);
            Require(heads.Length==cuts.Length && heads.Select(n=>n.TagName).Distinct().Count()==heads.Length,"合注组标识不唯一");
            return heads.Select(head=>{
                string id=head.TagName.Substring(TopTag.Length);
                var cut=cuts.Where(n=>n.TagName==CutTag+id).ToArray();
                Require(Guid.TryParseExact(id,"N",out _) && cut.Length==1,"合注组标识不唯一");
                return new Pair{Note=head,Cut=cut[0]};
            }).ToArray();
        }
        // Only exercise a newly created group in the disposable working copy.
        // Never nudge notes while opening or inspecting a user's existing drawing.
        static void Group(IModelDoc2 doc,Pair pair){
            var top=(IAnnotation)pair.Note.GetAnnotation();
            var lower=(IAnnotation)pair.Cut.GetAnnotation();
            doc.ClearSelection2(true);
            try{
                Require(top.Select3(false,null) && lower.Select3(true,null) &&
                    ((ISelectionMgr)doc.SelectionManager).GetSelectedObjectCount2(-1)==2,"合注成组选择失败");
                doc.CreateGroup();
            }finally{doc.ClearSelection2(true);}
            doc.ForceRebuild3(false);
            var p=(double[])top.GetPosition();
            var q=(double[])lower.GetPosition();
            foreach(double dy in new[]{.0005,0d}){
                Require(pair.MoveTo(doc,p[0],p[1]+dy),"合注移动选择失败");
                doc.ForceRebuild3(false);
                var a=(double[])top.GetPosition();var b=(double[])lower.GetPosition();
                Require(Math.Abs(a[0]-p[0])<1e-6 && Math.Abs(a[1]-p[1]-dy)<1e-6,
                    dy==0?"合注上行未复位":"合注上行未到位");
                Require(Math.Abs(b[0]-q[0])<1e-6 && Math.Abs(b[1]-q[1]-dy)<1e-6,
                    dy==0?"合注下行未复位":"上下行未同步移动");
            }
        }
        static void BindEntry(IModelDoc2 doc,IView view,Pair pair,string[] rows,
                              PlateRims rims,BoreGeometry bore,Point? landing){
            var drawing=(IDrawingDoc)doc;
            Require(drawing.ActivateView(view.Name),"下行未绑定主视图");
            doc.ClearSelection2(true);
            try{pair.Cut=doc.InsertNote(rows[1]) as INote;}
            finally{doc.ClearSelection2(true);}
            Require(pair.Cut!=null,"下行创建失败");
            pair.Cut.IncludeDimPrefixSuffixTolerance=true;
            var lower=(IAnnotation)pair.Cut.GetAnnotation();
            Require(lower.GetLeaderCount()==0,"下行有独立引线");
            string id=Guid.NewGuid().ToString("N");
            pair.Note.TagName=TopTag+id;
            pair.Cut.TagName=CutTag+id;
            doc.ForceRebuild3(false);
            var members=(view.GetNotes() as object[]??Array.Empty<object>()).OfType<INote>().ToArray();
            Require(ReadGroups(members).Count(g=>g.Note.TagName==TopTag+id)==1,"下行未绑定主视图");
            var extent=pair.Cut.GetExtent() as double[];
            Require(extent?.Length==6 && extent[3]>extent[0],"下行范围无效");
            double lowerWidth=(extent[3]-extent[0])*1000;
            // SW 2021 SP5.1 can truncate PDF export on NBSP. Keep ordinary
            // spaces outside the live reference and remeasure the native shelf.
            Point left=default,right=default;
            for(int pass=0;pass<5;pass++){
                var actual=DisplayReader.ReadNote(pair.Note);
                Require(CalloutSearch.TryShelf(actual.Lines,out left,out right),"水平线与引线未相接");
                double width=right.X-left.X;
                if(width>=lowerWidth+.3)break;
                Require(pass<4,"水平线短于下行");
                var pad=new string(' ',8+pass*3);
                pair.Note.PropertyLinkedText=pad+rows[0]+pad;
                doc.ForceRebuild3(false);
            }
            if(landing.HasValue){
                // The original circle pick faces the requested bend. SW instead
                // locates the text by its top left. Correct the measured offset
                // before centering the second row or creating the native group.
                var top=(IAnnotation)pair.Note.GetAnnotation();
                // DisplayData line endpoints are quantized independently of
                // the actual attachment. Move and verify in leader coordinates.
                Point Bend(){
                    Require(rims.Leader(bore,top.GetLeaderPointsAtIndex(0) as double[],out _,out var bend,out _),
                        "引线未指向外圆");
                    return bend;
                }
                bool placed=false;
                foreach(var target in rims.BendTargets(bore,landing.Value)){
                    var anchor=(double[])top.GetPosition();
                    var delta=(target-Bend())*.001;
                    Require(top.SetPosition2(anchor[0]+delta.X,anchor[1]+delta.Y,anchor[2]),"合注无法定位");
                    doc.ForceRebuild3(false);
                    var residual=Bend()-target;
                    if(residual.Dot(residual)<.01){placed=true;break;}
                }
                Require(placed,"合注无法定位");
                Require(CalloutSearch.TryShelf(DisplayReader.ReadNote(pair.Note).Lines,out left,out right),
                    "水平线与引线未相接");
            }
            extent=pair.Cut.GetExtent() as double[];
            Require(extent?.Length==6 && extent[3]>extent[0],"下行范围无效");
            var point=(double[])lower.GetPosition();
            // The lower note has no leader. Center its entire displayed extent,
            // including depth/angle symbols, rather than only the first fragment.
            Require(extent[4]>extent[1] && DisplayReader.ReadNote(pair.Cut).Text.Count>0,"下行范围无效");
            double dx=(left.X+right.X)*.0005-(extent[0]+extent[3])*.5;
            double dy=(left.Y-2.5)*.001-(extent[1]+extent[4])*.5;
            Require(lower.SetPosition2(point[0]+dx,point[1]+dy,point[2]),"下行无法定位");
            doc.ForceRebuild3(false);
            Group(doc,pair);
        }
    }
}
