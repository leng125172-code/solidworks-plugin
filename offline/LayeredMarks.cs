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

        // Measure the advance ratio in the annotation's own typeface. Recheck
        // on open without changing the saved dimension or document settings.
        static double BlankInset(IDisplayDimension d,Mark mark){
            var f=mark.SingleText;
            if(f==null || f.Text!=EdgeNotch.Pad+f.Text.Trim()+EdgeNotch.Pad ||
                d.OffsetText || d.GetBrokenLeader2()!=(int)swDisplayDimensionLeaderText_e.swBrokenLeaderAlignedText)return 0;
            var ann=(IAnnotation)d.GetAnnotation();
            if(ann.GetTextFormatCount()!=1 || !(ann.GetTextFormat(0) is ITextFormat style) ||
                string.IsNullOrWhiteSpace(style.TypeFaceName) || style.Bold || style.Italic)return 0;
            try{
                using(var family=new System.Drawing.FontFamily(style.TypeFaceName))
                using(var font=new System.Drawing.Font(family,100,System.Drawing.GraphicsUnit.Pixel))
                using(var bitmap=new System.Drawing.Bitmap(1,1))
                using(var g=System.Drawing.Graphics.FromImage(bitmap))
                using(var format=System.Drawing.StringFormat.GenericTypographic){
                    format.FormatFlags|=System.Drawing.StringFormatFlags.MeasureTrailingSpaces |
                        System.Drawing.StringFormatFlags.NoFontFallback;
                    double Width(string s)=>g.MeasureString(s,font,System.Drawing.PointF.Empty,format).Width;
                    return EdgeNotch.Padding(f.Text,f.RawWidth*1000,f.RawHeight*1000,Width(f.Text.Trim()),Width(f.Text));
                }
            }catch(ArgumentException){return 0;}
        }

        internal static bool ClearNotchText(IDisplayDimension d,Mark mark,double gap){
            if(mark.Review.Count!=0)return false;
            if(EdgeNotch.WidthClear(mark.Text,mark.Lines,gap))return true;
            double inset=BlankInset(d,mark);
            return inset>0 && mark.Text.Count==1 &&
                EdgeNotch.PaddedClear(mark.Text[0],mark.Lines,inset,gap);
        }

        // Only newly created dimensions may move. Re-read the actual display
        // after each trial and restore the initial position on unresolved conflict.
        internal static bool Arrange(IModelDoc2 doc,IDisplayDimension d,Mark[] fixedMarks,ViewEnvelope[] others,
                            SheetZones zones,double gap,Point axis,double[] alternatives=null,ViewEnvelope owner=null,Func<Mark,bool> inside=null,
                            Point[] endLabels=null,Point[] offsetLabels=null,
                            EdgeNotch.Placement inlineInfo=null,EdgeNotch.Placement offsetInfo=null){
            var ann=(IAnnotation)d.GetAnnotation();
            var initial=(double[])ann.GetPosition();
            bool Clear(Point? target=null){
                var mark=new Mark(d,DisplayReader.Read(d));
                if(target.HasValue && inlineInfo!=null && mark.Review.Count==0){
                    var actual=(double[])ann.GetPosition();
                    (d.OffsetText?offsetInfo:inlineInfo)?.Observe(target.Value,
                        new Point(actual[0]*1000,actual[1]*1000),mark.Text,mark.Lines);
                }
                return mark.Review.Count==0 && (inside==null || inside(mark)) && (owner==null || !owner.TextHit(mark,gap)) && zones.Conflict(mark.Text.Concat(mark.Lines),gap)==null &&
                    !others.Any(b=>b.TextHit(mark,gap) || b.LineHit(mark,gap)) &&
                    fixedMarks.All(m=>m.Review.Count==0 && !mark.TextHits(m,gap) &&
                        !mark.Crosses(m,gap) && !m.Crosses(mark,gap) && !mark.ThroughWidthsOverlap(m,gap) &&
                        !mark.LeaderHitsDimension(m,gap));
            }
            if(fixedMarks.Any(m=>m.Review.Count!=0))return false;
            if(Clear())return true;
            var origin=new Point(initial[0]*1000,initial[1]*1000);
            var shifts=(alternatives??new[]{5.5,-5.5,11,-11,16.5,-16.5}).Select(offset=>origin+axis*offset);
            bool TryPositions(System.Collections.Generic.IEnumerable<Point> positions,bool offset){
                foreach(var target in positions){
                    if(!ann.SetPosition2(target.X*.001,target.Y*.001,initial[2]))continue;
                    doc.ForceRebuild3(false);
                    if(offset || inlineInfo!=null)doc.GraphicsRedraw2();
                    if((!offset || d.OffsetText) && Clear(target))return true;
                }
                return false;
            }
            void Restore(){
                Need(ann.SetPosition2(initial[0],initial[1],initial[2]),"无法恢复新增尺寸位置。");
                doc.ForceRebuild3(false);
                var restored=(double[])ann.GetPosition();
                Need(Math.Abs(restored[0]-initial[0])<1e-6 && Math.Abs(restored[1]-initial[1])<1e-6,
                    "新增尺寸位置恢复后不符。");
            }
            if(TryPositions((endLabels??Array.Empty<Point>()).Concat(shifts),false))return true;
            Restore();
            if(offsetLabels!=null && offsetLabels.Length>0 && !d.OffsetText){
                bool placed=false;
                try{
                    d.OffsetText=true;
                    doc.ForceRebuild3(false);
                    placed=d.OffsetText && TryPositions(offsetLabels,true);
                    if(placed)return true;
                }finally{
                    if(!placed){
                        d.OffsetText=false;
                        Restore();
                        Need(!d.OffsetText,"无法恢复新增槽宽尺寸的文字模式。");
                    }
                }
            }
            return false;
        }

        internal static int Apply(ISldWorks app,IModelDoc2 doc,PlateViews views,LayeredPlate plate,bool create,SheetZones zones,double gap,string stamp,
                                  Action<IDisplayDimension> pendingWidth=null,
                                  System.Collections.Generic.Dictionary<string,string> widthInfo=null){
            int unresolved=0;
            var design=new ModelHoleSchedule.LayerDesign((IModelDoc2)views.Main.ReferencedDocument,
                views.Main.ReferencedConfiguration,plate);
            if(design.Stamp!=stamp)throw new InvalidDataException("H20 逐孔设计或修订已变化，请重新确认。");
            ModelHoleSchedule.CheckThreadViews(views,design.Bores);
            var part=(IPartDoc)views.Main.ReferencedDocument;
            var body=(IBody2)((object[])part.GetBodies2(0,false)).Single();
            var origin=LayeredReader.Bounds(body,-1);
            var reviewMain=create?null:new LayeredRims(views.Main,origin,plate.Thickness,readOnly:true);
            var reviewBack=!create && plate.NeedsBack?new LayeredRims(views.Back,origin,0,readOnly:true):null;
            var front=create?Visible(views.Main):null;
            var back=create && plate.NeedsBack?Visible(views.Back):null;
            IEdge Find(Edge line,bool rear){
                if(!create)return (rear?reviewBack:reviewMain).Locate(line,rear);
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
            // A review scans the same front dimensions for the stock, then each
            // width and length. Read their native links once per read-only pass.
            // No snapshot survives a command. Creation can rebuild at any time.
            object[] Links(IDisplayDimension d)=>((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
            var reviewFront=create?null:PlateCoordinates.All(views.Main)
                .Select(d=>new {Dimension=d,Attached=Links(d)}).ToArray();
            var sidePairs=new System.Collections.Generic.List<Func<IDisplayDimension,bool>>();
            void Place(IView v,char axis,double value,double x,double y,Point slide,params IEdge[] edges){
                Measure(v,axis,value,x,y,slide,false,null,0,edges.Select(e=>new[]{e}).ToArray());
            }
            void Measure(IView v,char axis,double value,double x,double y,Point slide,bool open,LayeredWidths widthMark,double notchLane,params IEdge[][] groups){
                bool through=widthMark?.ThroughLabel==true;
                bool notchWidth=through && plate.Sites[widthMark.Site].Layers[0].Open;
                var inline=notchWidth && create?new EdgeNotch.Placement():null;
                var offset=inline==null?null:new EdgeNotch.Placement();
                Footprint[] contour=null;
                if(notchWidth){
                    var m=(double[])v.ModelToViewTransform.ArrayData;
                    Need(Math.Abs(m[0]-1)<1e-6 && Math.Abs(m[4]-1)<1e-6 && m[12]>0,
                        "开口槽主视方向或比例无法确认。");
                    var zero=new Point((m[9]+origin[0]*m[0]*m[12])*1000,(m[10]+origin[1]*m[4]*m[12])*1000);
                    contour=EdgeNotch.ProjectContour(plate,zero,m[0]*m[12],m[4]*m[12]);
                }
                bool ClearWidth(IDisplayDimension dim,Mark mark,EdgeNotch.Placement record=null){
                    bool aligned=mark.Text.All(t=>t.Aligned(axis=='X'));
                    bool clear=ClearNotchText(dim,mark,gap) && EdgeNotch.WidthClear(mark.Text,contour,gap);
                    record?.Record(mark.Text,mark.Lines,aligned,clear);
                    return aligned && clear;
                }
                var edges=groups.Select(g=>g.First()).ToArray();
                bool Targets(IDisplayDimension d)=>Matches(Links(d));
                bool Matches(object[] refs){
                    return refs!=null && refs.Length==edges.Length &&
                        groups.All(g=>refs.OfType<IEdge>().Any(r=>g.Any(e=>app.IsSame(r,e)==1 || ChannelMarks.Same(e,r))));
                }
                bool Correct(IDisplayDimension d){
                    int t=d.Type2;
                    var native=d.GetDimension2(0);
                    if(notchWidth && (!d.ShowDimensionValue ||
                        ((IAnnotation)d.GetAnnotation()).Visible!=(int)swAnnotationVisibilityState_e.swAnnotationVisible))
                        return false;
                    if(open && native.GetArcEndCondition(1)!=(int)swArcEndCondition_e.swArcEndConditionMax)return false;
                    if(widthMark!=null && (through || plate.Sites[widthMark.Site].Layers[0].Arcs==2)){
                        var shot=DisplayReader.Read(d);
                        if(shot.Issues.Count!=0 || !widthMark.LabelMatches(
                            shot.Text.Select(fragment=>fragment.Text).ToArray(),d.ShowParenthesis))return false;
                    }
                    bool angular=axis=='D';
                    return (angular?t==(int)swDimensionType_e.swAngularDimension:
                        t==(int)swDimensionType_e.swLinearDimension ||
                        (axis=='X' && t==(int)swDimensionType_e.swHorLinearDimension) ||
                        (axis=='Y' && t==(int)swDimensionType_e.swVertLinearDimension)) &&
                        !d.IsHoleCallout() && !d.GetOverride() && !((IAnnotation)d.GetAnnotation()).IsDangling() &&
                        Math.Abs(native.SystemValue*(angular?180/Math.PI:1000)-value)<1e-5;
                }
                if(ReferenceEquals(v,views.Side))sidePairs.Add(d=>Targets(d) && Correct(d));
                var existing=reviewFront!=null && ReferenceEquals(v,views.Main)
                    ?reviewFront.Where(item=>Matches(item.Attached)).Select(item=>item.Dimension).ToArray()
                    :PlateCoordinates.All(v).Where(Targets).ToArray();
                if(existing.Length==1 && Correct(existing[0])){
                    if(notchWidth && !ClearWidth(existing[0],new Mark(existing[0],DisplayReader.Read(existing[0])))){
                        // Keep the editable copy available for manual adjustment.
                        // Review, delivery and reopen all require a clean reread.
                        if(create)unresolved++;
                        else if(pendingWidth!=null)pendingWidth(existing[0]);
                        else{
                            string name=existing[0].GetNameForSelection();
                            string detail=widthInfo!=null && widthInfo.TryGetValue(name,out var info)?"\r\n"+info:"";
                            Need(false,"开口槽贯穿文字请沿尺寸方向放置，避开自身尺寸线、界线和零件轮廓后复核。"+
                                v.Name+" / "+name+detail);
                        }
                    }
                    return;
                }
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
                    if(through){
                        if(widthMark.Reference)d.ShowParenthesis=true;
                        d.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿");
                        if(notchWidth){
                            d.CenterText=false;
                            d.SetBrokenLeader2(false,(int)swDisplayDimensionLeaderText_e.swBrokenLeaderAlignedText);
                        }
                        doc.ForceRebuild3(false);
                        if(notchWidth){
                            var plain=new Mark(d,DisplayReader.Read(d)).SingleText;
                            d.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,EdgeNotch.Pad);
                            d.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix," 贯穿"+EdgeNotch.Pad);
                            doc.ForceRebuild3(false);
                            var paddedMark=new Mark(d,DisplayReader.Read(d));
                            var padded=paddedMark.SingleText;
                            var nativeInset=plain!=null && padded!=null && padded.Text==EdgeNotch.Pad+plain.Text+EdgeNotch.Pad?
                                EdgeNotch.Padding(padded.Text,padded.RawWidth*1000,padded.RawHeight*1000,plain.RawWidth,padded.RawWidth):0;
                            // Refuse an unsupported font at creation instead of silently
                            // applying a smaller limit that disappears on review/reopen.
                            Need(nativeInset>0 && BlankInset(d,paddedMark)<=nativeInset+1e-6,
                                "新增槽宽的原生文字留白与字体不符。");
                        }
                    }
                    if(open){
                        d.GetDimension2(0).SetArcEndCondition(1,(int)swArcEndCondition_e.swArcEndConditionMax);
                        doc.ForceRebuild3(false);
                    }
                    Need(Correct(d),"新增尺寸与加工边或数值不一致。");
                    doc.ClearSelection2(true);
                    Point[] labels=null,offsetLabels=null;
                    if(open || widthMark!=null && plate.Sites[widthMark.Site].Layers[0].Open){
                        var scale=v.ScaleDecimal;
                        // x,y is the requested centre on the original dimension line.
                        // Only this newly added native dimension may move.
                        if(open){
                            labels=EdgeNotch.LabelCandidates(axis,new Point(x,y),value*scale,
                                slide*Math.Sign(notchLane),true,Math.Abs(notchLane));
                        }else{
                            var exit=plate.Sites[widthMark.Site].Layers[0].Exit;
                            var anchor=new Point(x,y);
                            var mark=new Mark(d,DisplayReader.Read(d));
                            var extent=notchWidth?new EdgeNotch.MarkExtent(axis,anchor,mark.Text,mark.Lines,gap):default;
                            labels=EdgeNotch.LabelCandidates(axis,anchor,value*scale,exit*(-1),false,7,extent);
                            if(notchWidth)offsetLabels=EdgeNotch.OffsetLabels(axis,anchor,exit*(-1),extent);
                        }
                    }
                    bool Inspect(Mark mark)=>ClearWidth(d,mark,d.OffsetText?offset:inline);
                    if(!Arrange(doc,d,fixedMarks,others,zones,gap,slide,
                        inside:notchWidth?(Func<Mark,bool>)Inspect:null,endLabels:labels,offsetLabels:offsetLabels,
                        inlineInfo:inline,offsetInfo:offset)){
                        unresolved++;
                        if(notchWidth && widthInfo!=null)
                            widthInfo[d.GetNameForSelection()]=$"槽宽初排（沿线）{inline}\r\n槽宽初排（偏移）{offset}";
                    }
                    Need(Targets(d) && Correct(d),"排版后槽边关联或数值已改变。");
                }finally{doc.ClearSelection2(true);}
            }
            var box=new ViewEnvelope(views.Main);
            IEdge Stock(double y)=>Find(new Edge(new Point(0,y),new Point(plate.Width,y)),false);
            var openings=plate.Sites.SelectMany(s=>s.Layers).Where(l=>l.Exit.Y!=0).ToArray();
            if(openings.Length==0){
                Place(views.Main,'X',plate.Width,(box.Left+box.Right)/2,box.Top+13,new Point(0,1),Stock(plate.Height));
                Place(views.Main,'Y',plate.Height,box.Left-14,(box.Bottom+box.Top)/2,new Point(1,0),Stock(0),Stock(plate.Height));
            }else{
                // The notched horizontal perimeter cannot serve as one edge.
                // Use the two real, parallel stock edges at opposing corners.
                if(openings.Any(l=>l.Exit.Y>0)){
                    var sideEdges=reviewMain??new LayeredRims(views.Main,origin,plate.Thickness);
                    Place(views.Main,'X',plate.Width,(box.Left+box.Right)/2,box.Top+13,new Point(0,1),
                        sideEdges.Datum(0),sideEdges.Datum(0,plate.Width));
                }else Place(views.Main,'X',plate.Width,(box.Left+box.Right)/2,box.Top+13,new Point(0,1),Stock(plate.Height));
                var ends=reviewMain??new LayeredRims(views.Main,origin,plate.Thickness);
                Place(views.Main,'Y',plate.Height,box.Left-14,(box.Bottom+box.Top)/2,new Point(1,0),
                    ends.Datum(1),ends.Datum(1,plate.Height));
            }
            // A through dovetail opens at both stock ends. Its floor and
            // flank are real, visible side edges, unlike hidden pocket floors.
            var depths=LayeredDepths.Read(plate);
            foreach(var cut in depths.Where(c=>c.Type==SlotProfile.Kind.Dovetail)){
                var side=views.Side;
                var frame=new ViewEnvelope(side);
                var edges=Visible(side);
                var m=(double[])side.ModelToViewTransform.ArrayData;
                double endX=origin[0]*1000+(m[2]>0?plate.Width:0);
                double y0=origin[1]*1000,z0=origin[2]*1000;
                IEdge End(double startY,double z,double b,double c)=>UndercutMarks.Edge(edges,
                    endX,y0+startY,z0+z,endX,y0+b,z0+c);
                var layer=cut.Layers.Single();
                double floorY=cut.Center.Y-layer.LowWidth/2,lipY=cut.Center.Y-layer.HighWidth/2;
                var bottom=End(floorY,layer.Low,floorY+layer.LowWidth,layer.Low);
                var flank=End(floorY,layer.Low,lipY,layer.High);
                // The next opening can shorten the upright stock edge.
                bool Lip(IEdge e,bool reverse){
                    var a=(double[])((IVertex)(reverse?e.GetEndVertex():e.GetStartVertex())).GetPoint();
                    var b=(double[])((IVertex)(reverse?e.GetStartVertex():e.GetEndVertex())).GetPoint();
                    bool On(double[] p)=>Math.Abs(p[0]*1000-endX)<1e-5 && Math.Abs(p[2]*1000-z0-layer.High)<1e-5;
                    return On(a) && On(b) && Math.Abs(a[1]*1000-y0-lipY)<1e-5 && b[1]<a[1];
                }
                var lips=edges.Where(e=>Lip(e,false) || Lip(e,true)).ToArray();
                Need(lips.Length==1,"燕尾槽端口基准边不唯一。");
                Place(side,'X',cut.FrontDepth,(frame.Left+frame.Right)/2,frame.Bottom-11,
                    new Point(0,1),lips[0],bottom);
                var radians=cut.FlankAngle*Math.PI/360;
                var ray=new Point(Math.Sign(m[6])*Math.Sin(radians),Math.Cos(radians));
                double x=m[9]*1000+(z0+layer.Low)*m[6]*m[12];
                double y=m[10]*1000+(y0+floorY)*m[4]*m[12];
                Place(side,'D',cut.FlankAngle,x+ray.X*13,y+ray.Y*13,ray,bottom,flank);
            }
            views.Thickness(doc,create,sidePairs);
            if(plate.ArcSlots.Length==1)
                return unresolved+ArcSlotMarks.Apply(app,doc,views,plate.ArcSlots[0],origin,plate.Thickness,create,zones,gap);
            var mainRims=reviewMain??new LayeredRims(views.Main,origin,plate.Thickness);
            var backRims=reviewBack??(plate.NeedsBack?new LayeredRims(views.Back,origin,0):null);
            var locations=LayeredLocations.Read(plate);
            var inclined=LayeredLengths.Read(plate).Where(s=>s.Axis=='A' && !s.Open).ToArray();
            foreach(var span in inclined)
                LayeredSlotCenter.Resolve(app,doc,span.Back?views.Back:views.Main,plate,span,origin,create);
            // Insertion rebuilds the drawing. Re-read rims before resolving coordinates.
            if(create && inclined.Length>0){
                mainRims=new LayeredRims(views.Main,origin,plate.Thickness);
                if(plate.NeedsBack)backRims=new LayeredRims(views.Back,origin,0);
            }
            var bores=design.Bores;
            foreach(bool rear in new[]{false,true})
            for(int axis=0;axis<2;axis++){
                var group=locations.Where(t=>t.Back==rear && t.Axis==axis).ToArray();
                var onFace=bores.Where(b=>LayeredBoreNotes.OnBack(b)==rear).ToArray();
                if(group.Length==0 && onFace.Length==0)continue;
                var v=rear?views.Back:views.Main;
                var holes=Array.Empty<IEdge>();
                if(onFace.Length>0){
                    var circles=((v.GetVisibleEntities2(v.RootDrawingComponent.Component,
                        (int)swViewEntityType_e.swViewEntityType_Edge) as object[])??Array.Empty<object>()).Cast<IEdge>()
                        .Where(e=>e.GetStartVertex()==null && ((ICurve)e.GetCurve()).IsCircle()).ToArray();
                    holes=BoreReader.Openings(circles,bores,onFace,body);
                }
                var rims=rear?backRims:mainRims;
                var frame=rear?new ViewEnvelope(v):box;
                var datum=rims.Datum(axis);
                var centers=group.Where(t=>t.SlotCenter).Select(t=>LayeredSlotCenter.Resolve(app,doc,v,plate,
                    inclined.Single(s=>s.Back==rear && s.Site==t.Site),origin,false)).ToArray();
                var targets=group.Where(t=>!t.SlotCenter).SelectMany(t=>t.Edge.Sweep==0?
                    new[]{Find(t.Edge,rear)}:rims.Arc(t.Edge)).Concat(holes).ToArray();
                bool reverse=rear && axis==0;
                double x=axis==0?(frame.Left+frame.Right)/2:frame.Right+11;
                double y=axis==0?frame.Bottom-11:(frame.Bottom+frame.Top)/2;
                // Keep jogs inside the reserved margin of this view, including
                // the reversed X direction on the rear face.
                double limit=axis==1?frame.Top+8:reverse?frame.Left-8:frame.Right+8;
                var result=PlateCoordinates.Fill(app,doc,v,axis,datum,targets,x*.001,y*.001,limit,gap,
                    checkOnly:!create,explainExisting:true,extendExisting:create,reversed:reverse,strictEdges:true,centers:centers);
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
                // Open rails extend toward the mouth. Place width beyond the
                // closed end regardless of rail order or the opening side.
                if(rim.Open)run*=-(rim.Exit.X+rim.Exit.Y);
                else if(width.Axis=='X'?center.Y>=plate.Height/2:center.X>=plate.Width/2)run=-run;
                Measure(v,width.Axis,width.Value,x+m[0]*along.X/length*run,y+along.Y/length*run,
                    new Point(m[0]*along.X/length,along.Y/length),false,width,0,
                    new[]{Find(width.A,width.Back)},new[]{Find(width.B,width.Back)});
            }
            foreach(var span in LayeredLengths.Read(plate)){
                var v=span.Back?views.Back:views.Main;
                var rims=span.Back?backRims:mainRims;
                var m=(double[])v.ModelToViewTransform.ArrayData;
                var a=rims.Arc(span.First,tipOnly:span.Open);
                var b=span.Open?new[]{rims.Lip(span)}:rims.Arc(span.Second);
                var center=span.Open?(span.First.Mid+span.Mouth)*.5:span.Anchor;
                double x=m[9]*1000+(origin[0]*1000+center.X)*m[0]*m[12];
                double y=m[10]*1000+(origin[1]*1000+center.Y)*m[4]*m[12];
                var w=widths.Single(item=>item.Site==span.Site && item.Back==span.Back);
                var rad=span.Angle*Math.PI/180;
                var normal=new Point(-Math.Sin(rad)*m[0],Math.Cos(rad)*m[4]);
                var offset=(w.Value*m[12]/2+7)*(span.Axis=='Y' || center.Y>=plate.Height/2?1:-1);
                x+=normal.X*offset;y+=normal.Y*offset;
                // A stadium's straight tangent is its true pitch even at an incline.
                if(span.Axis=='A'){
                    Place(v,'A',span.Value,x,y,normal,Find(w.A,span.Back));
                    var angle=new LayeredAngles(plate,span,w);
                    var anchor=angle.Anchor;
                    double ax=m[9]*1000+(origin[0]*1000+anchor.X)*m[0]*m[12];
                    double ay=m[10]*1000+(origin[1]*1000+anchor.Y)*m[4]*m[12];
                    Place(v,'D',angle.Degrees,ax,ay,new Point(angle.Slide.X*m[0],angle.Slide.Y*m[4]),
                        Find(angle.Rail,span.Back),Find(angle.Reference,span.Back));
                }
                else Measure(v,span.Axis,span.Value,x,y,normal,span.Open,null,offset,a,b);
            }
            foreach(var group in LayeredRadius.Read(plate))
                if(!LayeredNativeRadius.Apply(app,doc,views,group,group.Back?backRims:mainRims,origin,create,zones,gap))unresolved++;
            if(bores.Length>0)unresolved+=LayeredBoreNotes.Apply(doc,views,body,bores,create,zones,gap);
            return unresolved;
        }
    }
}
