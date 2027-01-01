using System;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // A cut generates temporary edges and vertices that may reject SelectEntity.
    // Never mix a partial direct selection with the sheet-coordinate fallback.
    internal static class SectionWitnessSelection {
        internal static bool Select(IModelDoc2 doc,IView view,object[] refs,
            Func<int,Point> paper,Func<int,object,bool> matches){
            if(view.Type!=(int)swDrawingViewTypes_e.swDrawingSectionView || refs.Length<1 || refs.Length>2)
                return false;
            doc.ClearSelection2(true);
            for(int i=0;i<refs.Length;i++){
                if(!view.SelectEntity(refs[i],i>0))break;
                if(i+1==refs.Length)return true;
            }
            doc.ClearSelection2(true);
            if(!((IDrawingDoc)doc).ActivateView(view.Name))return false;
            doc.ClearSelection2(true);
            var manager=(ISelectionMgr)doc.SelectionManager;
            for(int i=0;i<refs.Length;i++){
                var type=refs[i] is IVertex?"VERTEX":refs[i] is IEdge?"EDGE":null;
                if(type==null)return false;
                var p=paper(i);
                if(!Point.Finite(p.X) || !Point.Finite(p.Y) ||
                    !doc.Extension.SelectByID2("",type,p.X*.001,p.Y*.001,0,i>0,0,null,0))return false;
                int n=manager.GetSelectedObjectCount2(-1);
                if(n==i+2){
                    for(int j=1;j<=n;j++){
                        if(manager.GetSelectedObject6(j,-1) is IView parent && parent.Name==view.Name){
                            manager.DeSelect2(j,-1);
                            break;
                        }
                    }
                }
                if(manager.GetSelectedObjectCount2(-1)!=i+1)return false;
                for(int j=0;j<=i;j++){
                    if(!(manager.GetSelectedObjectsDrawingView2(j+1,-1) is IView owner) ||
                        owner.Name!=view.Name || !matches(j,manager.GetSelectedObject6(j+1,-1)))return false;
                }
            }
            return true;
        }
    }
}
