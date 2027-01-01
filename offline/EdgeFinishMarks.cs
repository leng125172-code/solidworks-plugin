using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class EdgeFinishMarks {
        static void Need(bool ok,string why){
            if(!ok)throw new InvalidDataException("J61 "+why);
        }
        static bool Near(double x,double y)=>Math.Abs(x-y)<1e-6;
        internal static char Projection(IDisplayDimension dimension){
            int type=dimension.Type2;
            if(type==(int)swDimensionType_e.swHorLinearDimension)return 'Z';
            if(type==(int)swDimensionType_e.swVertLinearDimension)return 'Y';
            if(type!=(int)swDimensionType_e.swLinearDimension)return '?';
            var data=dimension.GetDisplayData() as IDisplayData;
            if(data==null || data.GetArrowHeadCount()!=2)return '?';
            return EdgeFinishProfile.ArrowAxis(data.GetArrowHeadAtIndex2(0) as double[],
                data.GetArrowHeadAtIndex2(1) as double[]);
        }
        internal static void Apply(IModelDoc2 doc,PlateViews views,IView cut,EdgeFinishProfile p,double[] min,bool create){
            var m=(double[])cut.ModelToViewTransform.ArrayData;
            Need(p.Mode!=null && Near(Math.Abs(m[4]),1) && Near(Math.Abs(m[6]),1),"缺少设计或剖面方向异常。");
            double X(double z)=>m[9]*1000+m[6]*(min[2]*1000+z)*m[12];
            double Y(double y)=>m[10]*1000+m[4]*(min[1]*1000+y)*m[12];
            Point Local(double[] data){
                Need(Near((data[0]-min[0])*1000,p.Length/2),"剖面偏离中线。");
                return new Point((data[1]-min[1])*1000,(data[2]-min[2])*1000);
            }
            Point At(object v)=>Local((double[])((IVertex)v).GetPoint());
            Edge Trim(IEdge e){
                var a=At(e.GetStartVertex());var b=At(e.GetEndVertex());
                var c=(ICurve)e.GetCurve();
                if(c.IsLine())return new Edge(a,b);
                Need(c.IsCircle(),"非圆弧修边。");
                var circle=c.CircleParams as double[];
                Need(circle!=null && circle.Length>=7 && Near((circle[0]-min[0])*1000,p.Length/2),
                    "圆角中心偏离剖面。");
                return EdgeFinishReader.Fillet(e,a,b,circle,min);
            }
            IEdge[] Read(){
                var list=cut.GetFaceHatches() as object[];
                Need(list!=null && list.Length==1 && cut.GetFaceHatchCount()==1,"需一块连续材料。");
                var face=(IFace2)((IFaceHatch)list[0]).Face;
                Need(face!=null && face.GetLoopCount()==1 && ((ISurface)face.GetSurface()).IsPlane(),"剖面边界不完整。");
                var edges=((object[])face.GetEdges()).Cast<IEdge>().ToArray();
                return p.Match(face.GetArea()*1e6,edges.Select(Trim).ToArray()).Select(i=>edges[i]).ToArray();
            }
            bool Same(object a,object other){
                if(a is IEdge e && other is IEdge r)return Trim(e).Same(Trim(r));
                if(!(a is IVertex) || !(other is IVertex))return false;
                var d=At(a)-At(other);
                return d.Dot(d)<1e-12;
            }
            Point Pick(object entity){
                var point=entity is IEdge edge?EdgeFinishProfile.Pick(Trim(edge)):At(entity);
                return new Point(X(point.Y),Y(point.X));
            }
            bool Select(object[] refs)=>SectionWitnessSelection.Select(doc,cut,refs,
                i=>Pick(refs[i]),(i,other)=>Same(refs[i],other));
            void Dimension(int i,int j,double value,double x,double y,bool horizontal){
                var edges=Read();
                SealMarks.Measure(doc,views,create,cut,new[]{edges[i],edges[j]},value,x,y,false,horizontal,Select);
            }
            var front=new ViewEnvelope(views.Main);
            var rim=new LayeredRims(views.Main,min,p.Height);
            IEdge End(double x)=>rim.Straight(new Edge(new Point(x,p.Inner?p.Shoulder:p.Run),new Point(x,p.Width)));
            SealMarks.Measure(doc,views,create,views.Main,new[]{End(0),End(p.Length)},p.Length,
                (front.Left+front.Right)/2,front.Bottom-10,false,true);
            Dimension(1,p.Edges.Length-1,p.Width,X(0)-8*m[6],Y(p.Width/2),false);
            Dimension(0,p.Inner?5:2,p.Thickness,X(p.Thickness/2),Y(p.Width)+8*m[4],true);
            if(p.Inner){
                Dimension(1,3,p.Width-p.Shoulder,X(p.Height)+9*m[6],Y((p.Width+p.Shoulder)/2),false);
                Dimension(5,2,p.Lift,X(p.Thickness+p.Lift/2),Y(p.Width)+8*m[4],true);
            }

            // The two projections of the same chamfer vertices need distinct direction checks.
            void Special(char kind,double value,double x,double y){
                var edges=Read();
                int index=p.Inner?4:3;
                var corner=edges[index];
                bool radial=kind=='R',angle=kind=='A',horizontal=kind=='Z';
                object[] refs=radial?new object[]{corner}:angle?new object[]{corner,edges[p.ReferenceIndex]}:
                    new object[]{corner.GetStartVertex(),corner.GetEndVertex()};
                int type=(int)(radial?swDimensionType_e.swRadialDimension:angle?swDimensionType_e.swAngularDimension:
                    horizontal?swDimensionType_e.swHorLinearDimension:swDimensionType_e.swVertLinearDimension);
                bool Matches(IDisplayDimension d){
                    var attached=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    if(attached==null || attached.Length!=refs.Length || !refs.All(a=>attached.Any(r=>Same(a,r))))return false;
                    if(angle || radial)return d.Type2==type;
                    char actual=Projection(d);
                    Need(actual!='?', "无法确认倒角投影的箭头方向。");
                    return actual==kind;
                }
                var old=PlateCoordinates.All(cut).Where(Matches).ToArray();
                if(old.Length==0 && create){
                    doc.ClearSelection2(true);
                    try{
                        Need(Select(refs),"无法选择剖面修边引用。");
                        var mark=(IDisplayDimension)(radial?doc.AddRadialDimension2(x*.001,y*.001,0):
                            angle?doc.AddDimension2(x*.001,y*.001,0):horizontal?doc.AddHorizontalDimension2(x*.001,y*.001,0):
                            doc.AddVerticalDimension2(x*.001,y*.001,0));
                        Need(mark!=null,"无法创建剖面修边尺寸。");
                        if(angle){
                            const int keep=(int)swDimensionPrecisionSettings_e.swDoNotChangePrecisionSetting;
                            mark.SetPrecision3(4,keep,keep,keep);
                        }
                        doc.ForceRebuild3(false);
                        doc.GraphicsRedraw2();
                        // Section vertices may be recreated during the rebuild.
                        // Reacquire both witnesses from the verified section.
                        edges=Read();
                        corner=edges[index];
                        if(!angle && !radial)refs=new object[]{corner.GetStartVertex(),corner.GetEndVertex()};
                        else if(radial)refs=new object[]{corner};
                        else refs=new object[]{corner,edges[p.ReferenceIndex]};
                        if(!Matches(mark)){
                            var attached=((IAnnotation)mark.GetAnnotation()).GetAttachedEntities3() as object[];
                            int n=attached?.Length??0,v=attached?.OfType<IVertex>().Count()??0;
                            throw new InvalidDataException($"J61 修边尺寸的方向或引用不符。方向 {kind}，类型 {mark.Type2}，引用 {n}，顶点 {v}。");
                        }
                    }finally{doc.ClearSelection2(true);}
                    return;
                }
                Need(old.Length==1,"修边尺寸缺失或重复。");
                var d0=old[0];
                var annotation=(IAnnotation)d0.GetAnnotation();
                Need(!d0.IsHoleCallout() && !d0.ShowParenthesis && !d0.GetOverride() && d0.ShowDimensionValue &&
                    !annotation.IsDangling() && annotation.Visible==(int)swAnnotationVisibilityState_e.swAnnotationVisible &&
                    Near(d0.GetDimension2(0).SystemValue*(angle?180/Math.PI:1000),value),"修边尺寸值或关联异常。");
                var text=DisplayReader.Read(d0).Text.Select(t=>t.Text).ToArray();
                Need(angle?StepWitness.AngleText(text,value):NominalText.EdgeFinish(text,value*.001,radial),
                    "修边文字与模型不符。");
            }
            if(!p.Chamfer)Special('R',p.Run,X(p.Height)+13*m[6],Y(0)-6*m[4]);
            else{
                if(p.Mode!="ANGLE_Z")Special('Y',p.Run,X(p.Height)+9*m[6],Y(p.Run/2));
                if(p.Mode!="ANGLE_Y")Special('Z',p.Rise,X(p.Thickness-p.Rise/2),Y(0)-8*m[4]);
                if(p.Mode!="LEGS"){
                    var offset=p.AngleOffset(m[12]);
                    Special('A',p.Degrees,X(0)+m[6]*offset.Y,Y(0)+m[4]*offset.X);
                }
            }
            if(create)Apply(doc,views,cut,p,min,false);
        }
    }
}
