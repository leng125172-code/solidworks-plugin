using System;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    internal static class LayeredMarks {
        static void Need(bool ok,string detail){
            if(!ok)throw new InvalidDataException("G56 "+detail);
        }
        static IEdge[] Visible(IView view)=>((object[])view.GetVisibleEntities2(view.RootDrawingComponent.Component,
            (int)swViewEntityType_e.swViewEntityType_Edge)).Cast<IEdge>().Where(e=>((ICurve)e.GetCurve()).IsLine()).ToArray();

        // Only newly created dimensions may move. Re-read the actual display
        // after each trial and restore the initial position on unresolved conflict.
        static bool Arrange(IModelDoc2 doc,IDisplayDimension d,Mark[] fixedMarks,ViewEnvelope[] others,
                            SheetZones zones,double gap,Point axis){
            var ann=(IAnnotation)d.GetAnnotation();
            var initial=(double[])ann.GetPosition();
            bool Clear(){
                var mark=new Mark(d,DisplayReader.Read(d));
                return mark.Review.Count==0 && zones.Conflict(mark.Text.Concat(mark.Lines),gap)==null &&
                    !others.Any(b=>b.TextHit(mark,gap) || b.LineHit(mark,gap)) &&
                    fixedMarks.All(m=>m.Review.Count==0 && !mark.TextHits(m,gap) &&
                        !mark.Crosses(m,gap) && !m.Crosses(mark,gap) && !mark.LeaderHitsDimension(m,gap));
            }
            if(fixedMarks.Any(m=>m.Review.Count!=0))return false;
            if(Clear())return true;
            foreach(double offset in new[]{5.5,-5.5,11,-11,16.5,-16.5}){
                if(!ann.SetPosition2(initial[0]+axis.X*offset*.001,initial[1]+axis.Y*offset*.001,initial[2]))continue;
                doc.ForceRebuild3(false);
                if(Clear())return true;
            }
            Need(ann.SetPosition2(initial[0],initial[1],initial[2]),"无法恢复新增尺寸位置。");
            doc.ForceRebuild3(false);
            var restored=(double[])ann.GetPosition();
            Need(Math.Abs(restored[0]-initial[0])<1e-6 && Math.Abs(restored[1]-initial[1])<1e-6,
                "新增尺寸位置恢复后不符。");
            return false;
        }

        internal static int Apply(ISldWorks app,IModelDoc2 doc,PlateViews views,LayeredPlate plate,bool create,SheetZones zones,double gap){
            int unresolved=0;
            var part=(IPartDoc)views.Main.ReferencedDocument;
            var body=(IBody2)((object[])part.GetBodies2(0,false)).Single();
            var origin=LayeredReader.Bounds(body,-1);
            var front=Visible(views.Main);
            var back=plate.NeedsBack?Visible(views.Back):null;
            IEdge Find(Edge line,bool rear){
                bool At(object vertex,Point p){
                    var v=(double[])((IVertex)vertex).GetPoint();
                    return Math.Abs((v[0]-origin[0])*1000-p.X)<1e-5 &&
                        Math.Abs((v[1]-origin[1])*1000-p.Y)<1e-5 &&
                        Math.Abs((v[2]-origin[2])*1000-(rear?0:plate.Thickness))<1e-5;
                }
                var matches=(rear?back:front).Where(e=>
                    (At(e.GetStartVertex(),line.A) && At(e.GetEndVertex(),line.B)) ||
                    (At(e.GetStartVertex(),line.B) && At(e.GetEndVertex(),line.A))).ToArray();
                Need(matches.Length==1,"无法唯一找到"+(rear?"背面":"正面")+"槽板边。");
                return matches[0];
            }
            void Place(IView v,char axis,double value,double x,double y,Point slide,params IEdge[] edges){
                Measure(v,axis,value,x,y,slide,false,edges.Select(e=>new[]{e}).ToArray());
            }
            void Measure(IView v,char axis,double value,double x,double y,Point slide,bool open,params IEdge[][] groups){
                var edges=groups.Select(g=>g.First()).ToArray();
                bool Targets(IDisplayDimension d){
                    var a=(IAnnotation)d.GetAnnotation();
                    var refs=a.GetAttachedEntities3() as object[];
                    return refs!=null && refs.Length==edges.Length &&
                        groups.All(g=>refs.OfType<IEdge>().Any(r=>g.Any(e=>app.IsSame(r,e)==1 || ChannelMarks.Same(e,r))));
                }
                bool Correct(IDisplayDimension d){
                    int t=d.Type2;
                    var native=d.GetDimension2(0);
                    if(open && native.GetArcEndCondition(1)!=(int)swArcEndCondition_e.swArcEndConditionMax)return false;
                    return (t==(int)swDimensionType_e.swLinearDimension ||
                        (axis=='X' && t==(int)swDimensionType_e.swHorLinearDimension) ||
                        (axis=='Y' && t==(int)swDimensionType_e.swVertLinearDimension)) &&
                        !d.IsHoleCallout() && !d.GetOverride() && !((IAnnotation)d.GetAnnotation()).IsDangling() &&
                        Math.Abs(d.GetDimension2(0).SystemValue*1000-value)<1e-5;
                }
                var existing=PlateCoordinates.All(v).Where(Targets).ToArray();
                if(existing.Length==1 && Correct(existing[0]))return;
                Need(create && existing.Length==0,"尺寸缺失、重复或已覆盖，请检查 "+v.Name);
                var fixedMarks=views.All.SelectMany(vw=>PlateCoordinates.All(vw))
                    .Select(item=>new Mark(item,DisplayReader.Read(item))).ToArray();
                var others=ViewEnvelope.Others(views,v);
                doc.ClearSelection2(true);
                try{
                    for(int i=0;i<edges.Length;i++)Need(v.SelectEntity(edges[i],i!=0),"槽边选择失败。");
                    var d=(IDisplayDimension)(axis=='X'?doc.AddHorizontalDimension2(x*.001,y*.001,0):
                        axis=='Y'?doc.AddVerticalDimension2(x*.001,y*.001,0):doc.AddDimension2(x*.001,y*.001,0));
                    Need(d!=null && Targets(d),"新增尺寸关联到错误的加工边。");
                    if(open){
                        d.GetDimension2(0).SetArcEndCondition(1,(int)swArcEndCondition_e.swArcEndConditionMax);
                        doc.ForceRebuild3(false);
                    }
                    Need(Correct(d),"新增尺寸与加工边或数值不一致。");
                    doc.ClearSelection2(true);
                    if(!Arrange(doc,d,fixedMarks,others,zones,gap,slide))unresolved++;
                    Need(Targets(d) && Correct(d),"排版后槽边关联或数值已改变。");
                }finally{doc.ClearSelection2(true);}
            }
            var box=new ViewEnvelope(views.Main);
            IEdge Stock(double y)=>Find(new Edge(new Point(0,y),new Point(plate.Width,y)),false);
            Place(views.Main,'X',plate.Width,(box.Left+box.Right)/2,box.Top+13,new Point(0,1),Stock(plate.Height));
            Place(views.Main,'Y',plate.Height,box.Left-14,(box.Bottom+box.Top)/2,new Point(1,0),Stock(0),Stock(plate.Height));
            views.Thickness(doc,create);
            var mainRims=new LayeredRims(views.Main,origin,plate.Thickness);
            var backRims=plate.NeedsBack?new LayeredRims(views.Back,origin,0):null;
            foreach(var group in LayeredLocations.Read(plate).GroupBy(t=>new{t.Back,t.Axis})){
                bool rear=group.Key.Back;
                int axis=group.Key.Axis;
                var v=rear?views.Back:views.Main;
                var rims=rear?backRims:mainRims;
                var frame=rear?new ViewEnvelope(v):box;
                var datum=rims.Datum(axis);
                var targets=group.SelectMany(t=>t.Edge.Sweep==0?
                    new[]{Find(t.Edge,rear)}:rims.Arc(t.Edge)).ToArray();
                bool reverse=rear && axis==0;
                double x=axis==0?(frame.Left+frame.Right)/2:frame.Right+11;
                double y=axis==0?frame.Bottom-11:(frame.Bottom+frame.Top)/2;
                // Keep jogs inside the reserved margin of this view, including
                // the reversed X direction on the rear face.
                double limit=axis==1?frame.Top+8:reverse?frame.Left-8:frame.Right+8;
                var result=PlateCoordinates.Fill(app,doc,v,axis,datum,targets,x*.001,y*.001,limit,gap,
                    checkOnly:!create,explainExisting:true,reversed:reverse,strictEdges:true);
                Need(result=="present" || (create && result=="created"),
                    v.Name+(axis==0?" X":" Y")+" 坐标引用、数值或间距无法确认。");
            }
            var widths=LayeredWidths.Read(plate);
            foreach(var width in widths){
                var v=width.Back?views.Back:views.Main;
                var m=(double[])v.ModelToViewTransform.ArrayData;
                var center=width.Anchor;
                double x=m[9]*1000+(origin[0]*1000+center.X)*m[0]*m[12];
                double y=m[10]*1000+(origin[1]*1000+center.Y)*m[4]*m[12];
                // Keep the dimension line outside the end radii. Offset in paper mm.
                var along=width.A.B-width.A.A;
                var length=Math.Sqrt(along.Dot(along));
                if(along.X<0 || (Math.Abs(along.X)<1e-6 && along.Y<0))along=along*(-1);
                var layer=plate.Sites[width.Site].Layers;
                var rim=width.Back?layer.First():layer.Last();
                double run=(length/2+rim.Radius)*m[12]+7;
                if(rim.Open || center.X>=plate.Width/2)run=-run;
                if(width.Axis=='X')run=(center.Y>=plate.Height/2?-1:1)*Math.Abs(run);
                Place(v,width.Axis,width.Value,x+m[0]*along.X/length*run,y+along.Y/length*run,
                    new Point(m[0]*along.X/length,along.Y/length),Find(width.A,width.Back),Find(width.B,width.Back));
            }
            foreach(var span in LayeredLengths.Read(plate)){
                var v=span.Back?views.Back:views.Main;
                var rims=span.Back?backRims:mainRims;
                var m=(double[])v.ModelToViewTransform.ArrayData;
                var a=rims.Arc(span.First);
                var b=span.Open?new[]{rims.Right(plate.Width,Math.Max(span.First.A.Y,span.First.B.Y))}:rims.Arc(span.Second);
                var center=span.Open?new Point(plate.Width-span.Value/2,span.Anchor.Y):span.Anchor;
                double x=m[9]*1000+(origin[0]*1000+center.X)*m[0]*m[12];
                double y=m[10]*1000+(origin[1]*1000+center.Y)*m[4]*m[12];
                var w=widths.Single(item=>item.Site==span.Site && item.Back==span.Back);
                var rad=span.Angle*Math.PI/180;
                var normal=new Point(-Math.Sin(rad)*m[0],Math.Cos(rad)*m[4]);
                var offset=(w.Value*m[12]/2+7)*(span.Axis=='Y' || center.Y>=plate.Height/2?1:-1);
                x+=normal.X*offset;y+=normal.Y*offset;
                // A stadium's straight tangent is its true pitch even at an incline.
                if(span.Axis=='A')Place(v,'A',span.Value,x,y,normal,Find(w.A,span.Back));
                else Measure(v,span.Axis,span.Value,x,y,normal,span.Open,a,b);
            }
            return unresolved;
        }
    }
}
