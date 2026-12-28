using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SWOffline.Layout {
    // The CAD view outline can include annotations. Project only the solid.
    internal sealed class ViewEnvelope {
        internal readonly string Name;
        internal readonly Footprint Box;
        internal readonly double Left,Right,Bottom,Top;

        internal ViewEnvelope(IView view){
            Name=view.Name;
            var model=view.ReferencedDocument as IModelDoc2;
            if(!(model is IPartDoc part) || model.ConfigurationManager.ActiveConfiguration.Name!=view.ReferencedConfiguration)
                throw new InvalidDataException("请核对视图引用及配置　"+Name);
            var solids=part.GetBodies2((int)swBodyType_e.swSolidBody,false) as object[];
            if(solids==null || solids.Length!=1 || !(solids[0] is IBody2 body))
                throw new InvalidDataException("请核对视图的实体数量　"+Name);
            var m=view.ModelToViewTransform.ArrayData as double[];
            if(m==null || m.Length<13 || !m.Take(13).All(Point.Finite) || m[12]<=0)
                throw new InvalidDataException("无法读取视图变换　"+Name);
            double Limit(int axis,int sign){
                double x=0,y=0,z=0;
                double a=m[axis],b=m[axis+3],c=m[axis+6];
                if(!body.GetExtremePoint(sign*a,sign*b,sign*c,out x,out y,out z))
                    throw new InvalidDataException("无法读取实体投影　"+Name);
                return (m[axis+9]+m[12]*(a*x+b*y+c*z))*1000;
            }
            if(view.Type==(int)swDrawingViewTypes_e.swDrawingDetailView){
                // Projecting the complete body at detail scale would consume the whole sheet.
                var outline=view.GetOutline() as double[];
                if(outline==null || outline.Length!=4)throw new InvalidDataException("局部视图范围不可读 "+Name);
                Left=outline[0]*1000;Bottom=outline[1]*1000;Right=outline[2]*1000;Top=outline[3]*1000;
            }else{
                Left=Limit(0,-1);Right=Limit(0,1);Bottom=Limit(1,-1);Top=Limit(1,1);
            }
            if(!(Right>Left && Top>Bottom) || !new[]{Left,Right,Bottom,Top}.All(Point.Finite))
                throw new InvalidDataException("投影尺寸无效　"+Name);
            Box=new Footprint(new Point((Left+Right)/2,(Bottom+Top)/2),Right-Left,Top-Bottom,0);
        }
        internal static ViewEnvelope[] Others(PlateViews layout,IView owner)=>
            layout.All.Where(v=>v.Name!=owner.Name).Select(v=>new ViewEnvelope(v)).ToArray();
        internal bool TextHit(Mark mark,double gap)=>mark.Text.Any(t=>t.Conflicts(Box,gap));
        internal bool LineHit(Mark mark,double gap)=>mark.Lines.Any(l=>l.Conflicts(Box,gap));
    }
}
