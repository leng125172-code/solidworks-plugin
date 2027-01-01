using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SWOffline.Profiles;

namespace SWOffline.Layout {
    // Sheet millimetres measured from bottom left. Reserve witness rails,
    // outboard hole labels, width above the part and space for thickness.
    internal sealed class SheetPlan {
        internal readonly double X,Y,SideX,IsoX,IsoY,Scale,IsoScale;
        internal readonly bool WidthOnAxis;
        SheetPlan(double x,double y,double side,double isoX,double isoY,double scale,double iso,bool widthOnAxis=false){
            WidthOnAxis=widthOnAxis;
            X=x;Y=y;SideX=side;IsoX=isoX;IsoY=isoY;Scale=scale;IsoScale=iso;
        }
        // Only a hint for the solid reader. Separate holes, split faces and
        // a single counterbore do not establish a three-level coaxial cut.
        internal static bool HasStepCandidate(int vertices,IEnumerable<(double X,double Y,double Radius)> walls)=>
            vertices==8 && walls.GroupBy(w=>(w.X,w.Y)).Any(axis=>axis.Select(w=>w.Radius).Distinct().Count()>=3);

        internal static bool NeedsCutPlan(BoreGeometry[] bores)=>
            bores.Any(b=>b.Size.SectionOnly) || bores.Count(b=>b.Size.NeedsSection)>1;

        // Profile depth and direction must be provable from the bound design
        // and native leader. Neither hole count nor a rear feature proves this.
        // Recheck the actual label and the solid on the working and saved sheets.
        internal static bool ThreeViewPlate(BoreGeometry[] bores){
            if(bores==null || !bores.Any(b=>b.Size.SectionOnly))return false;
            foreach(var bore in bores){
                if(bore.Size.SectionOnly)BoreGeometry.ProfileSuffix(bore.Size);
                if(String.IsNullOrWhiteSpace(bore.Size.Basis))
                    throw new InvalidDataException("H20 孔位缺少逐孔设计依据。");
            }
            return true;
        }

        // Four columns by three rows as in the approved plate. Positions
        // are paper offsets from the plate centre, never model dimensions.
        internal static Point? GridLanding(BoreGeometry[] bores,BoreGeometry b,double halfW,double halfH){
            if(bores==null || bores.Length!=12 || !bores.Any(p=>p.Size.SectionOnly) ||
                !bores.Any(p=>p.Size.Face==BoreGeometry.Side.Rear) || halfW<55 || halfH<42)return null;
            var xs=bores.Select(p=>p.X).Distinct().OrderBy(v=>v).ToArray();
            var ys=bores.Select(p=>p.Y).Distinct().OrderByDescending(v=>v).ToArray();
            if(xs.Length!=4 || ys.Length!=3 || bores.Select(p=>(p.X,p.Y)).Distinct().Count()!=12)return null;
            int col=Array.IndexOf(xs,b.X),row=Array.IndexOf(ys,b.Y);
            if(col<0 || row<0)return null;
            int side=col<2?-1:1;
            bool outer=col==0 || col==3;
            if(row==0)return new Point(side*(outer?halfW+35:halfW*.65),halfH+(outer?25:35));
            // Leave room for the two rows below a stepped hole's shelf.
            // Keep the outer hole below the inner leader on the same row.
            double level=row==1?(outer?9:25):(outer?-halfH+9:-9);
            if(row==1 && side>0 && bores.Any(p=>p.Y==b.Y && p.X==xs[2] && p.Size.Type==BoreGeometry.Kind.Stepped))
                level=outer?10.5:28;
            return new Point(side*(halfW+(side<0?50:57)),level);
        }
        // Paper millimetres. Keep the layout and native ordinate placement in sync.
        internal const double GridXOffset=20, GridYOffset=95, GridSideSpace=110;
        internal static bool UseGrid(BoreGeometry[] bores,double halfW,double halfH,double sideSpace)=>
            sideSpace>=GridSideSpace && bores?.Length==12 && GridLanding(bores,bores[0],halfW,halfH).HasValue;

        // The lower rail, right rail and side thickness occupy separate bands.
        // Reserving a full rectangular border on all four sides obscures the
        // usable strip between the fixed notes and the tolerance table.
        static bool FitsGrid(SheetZones zones,double x,double y,double sideX,double halfW,double halfH,
            double halfT,Footprint axon,double gap){
            double right=x+halfW;
            var plate=new Footprint(new Point(x,y),2*halfW,2*halfH,0);
            var side=new Footprint(new Point(sideX,y),2*halfT,2*halfH,0);
            if(zones.Conflict(new[]{plate,side},5)!=null || side.Conflicts(axon,Math.Max(5,gap)))return false;
            var marks=new[]{
                // Left/right callouts and the highest row (35 mm plus text).
                new Footprint(new Point(x,y+16),2*halfW+152,2*halfH+52,0),
                new Footprint(new Point(x,y-halfH-(GridXOffset+6)/2),2*halfW+12,GridXOffset+6,0),
                new Footprint(new Point(right+(GridYOffset+7)/2,y),GridYOffset+7,2*halfH+8,0),
                // Top of model to thickness text, including the view outline allowance.
                new Footprint(new Point(sideX,y+halfH+13),Math.Max(30,2*halfT+10),26,0)
            };
            return zones.Conflict(marks,gap)==null && marks.All(m=>!m.Conflicts(axon,gap)) &&
                marks.Take(3).All(m=>!m.Conflicts(side,5) && !m.Conflicts(marks[3],gap));
        }
        // ISheet.GetProperties2 exposes the numerator and denominator in
        // entries 2 and 3. Never compare a rounded title string.
        internal static bool ScaleMatches(double[] properties,double scale)=>
            properties!=null && properties.Length==8 && Point.Finite(scale) && scale>0 &&
            Point.Finite(properties[2]) && Point.Finite(properties[3]) &&
            properties[2]>0 && properties[3]>0 && Math.Abs(properties[2]/properties[3]-scale)<1e-7;

        internal static string Ratio(double scale){
            // Avoid rounding common fractional scales in the confirmation dialog.
            for(int d=1;d<=100;d++){
                double n=Math.Round(scale*d);
                if(n>0 && Math.Abs(scale*d-n)<1e-9)return $"{n:0}:{d}";
            }
            return scale>=1?$"{scale:0.####}:1":$"1:{1/scale:0.####}";
        }
        internal static SheetPlan FromLayered(LayeredSheet s)=>
            new SheetPlan(s.Main.X,s.Main.Y,s.Side.X,s.Iso.X,s.Iso.Y,s.Scale,s.IsoScale);
        internal static SheetPlan FromChannel(ChannelSheet s)=>
            new SheetPlan(s.Main.X,s.Main.Y,s.Side.X,s.Iso.X,s.Iso.Y,s.Scale,s.IsoScale);
        // Only new, factory-configured plates may switch paper automatically.
        // A saved selection (even one named GB-A3) is an explicit instruction.
        internal static SheetPlan Plate(ProfileSet set,bool factory,double width,double height,double thickness,
            BoreGeometry[] cuts,out DrawingProfile selected,out string reason,out bool offerA3){
            var configured=set.profiles.Single(a=>a.name==set.Default);
            selected=configured;
            reason="";
            offerA3=false;
            SheetPlan Fit(DrawingProfile p){
                p.CheckEditable();
                var zones=p.Zones();
                double scale=p.scaleNumerator/p.scaleDenominator;
                if(cuts==null)return Choose(width,height,thickness,p.widthMm,p.heightMm,zones,p.autoScale,scale);
                return WithCuts(width,height,thickness,p.widthMm,p.heightMm,zones,p.autoScale,scale,cuts,p.clearanceMm)
                    ??throw new InvalidDataException(ThreeViewPlate(cuts)?
                        "P02 主视、侧视、轴测与孔注的可用空间不足。":
                        "P02 无法同时布置主、侧、轴测及必要的背视和剖面。");
            }
            var a4=set.profiles.SingleOrDefault(a=>a.name=="GB-A4");
            if(!factory || configured.name!="GB-A3" || !configured.autoScale ||
                configured.widthMm!=420 || configured.heightMm!=297 || a4==null ||
                !a4.autoScale || a4.widthMm!=210 || a4.heightMm!=297)return Fit(configured);
            SheetPlan small=null;
            try{small=Fit(a4);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("P02 ")){
                reason="A4 试排未通过，"+ex.Message.Substring(4);
            }
            if(small!=null && small.Scale>=.5){
                selected=a4;
                offerA3=true;
                return small;
            }
            // A very small projection is only a reason to switch if A3 improves it.
            SheetPlan large;
            try{large=Fit(configured);}
            catch(InvalidDataException ex) when(ex.Message.StartsWith("P02 ")){
                if(small==null)throw new InvalidDataException("P02 "+reason+"A3 试排未通过，"+ex.Message.Substring(4));
                selected=a4;
                return small;
            }
            if(small!=null){
                if(large.Scale<=small.Scale){selected=a4;return small;}
                reason=$"A4 主视仅能按 {Ratio(small.Scale)} 排布，改用 A3 可放大。";
            }
            return large;
        }
        // Try compact aligned layouts before creating any drawing. Real views
        // and annotations are measured again by AddDrillCuts after insertion.
        internal static SheetPlan WithCuts(double width,double height,double thickness,double w,double h,
            SheetZones zones,bool auto,double fixedScale,BoreGeometry[] bores,double gap){
            bool threeViews=ThreeViewPlate(bores);
            var planes=new System.Collections.Generic.List<LayeredSections[]>();
            if(!threeViews)foreach(bool vertical in new[]{true,false}){
                try{planes.Add(LayeredSections.DrawingCuts(width,height,thickness,bores,vertical));}
                catch(InvalidDataException ex) when(ex.Message.StartsWith("H32 ")){ }
            }
            if(!threeViews && planes.Count==0)return null;
            double iw=(width+thickness)/Math.Sqrt(2),ih=(width+thickness+2*height)/Math.Sqrt(6);
            bool Available(Footprint f,double margin)=>f.Inside(w,h,margin) && zones.Conflict(new[]{f},margin)==null;
            // Preserve the company front/side/axon arrangement on mixed plates.
            // Reserve space only for views that will actually be created.
            bool mixed=threeViews || DrillLayout.NeedsRear(bores) && planes.All(c=>c.Length>=3);
            int budget=32;
            foreach(double k in auto?new[]{2d,1.5,1,.75,2d/3,.5,.4,1d/3,.25}:new[]{fixedScale}){
                if(Math.Max(width,height)*k<55)continue;
                double fw=width*k+104,fh=height*k+80,sw=Math.Max(30,thickness*k+10),sh=height*k+32;
                double iso=Math.Min(k,Math.Min(52/ih,48/iw));
                if(Math.Max(iw,ih)*iso<30)continue;
                var xs=zones.Centres(true,fw,2);
                if(xs.Length==0)continue;
                if(mixed){
                    // Keep the side and axon in the right column. Move the
                    // column outwards if the sections need the central strip.
                    double ratio=Math.Min(k,Math.Max(.4,30/Math.Max(iw,ih)));
                    double isoY=h*98/297;
                    // The native view check uses 5 mm even when the spacing
                    // configured for annotations is smaller. Keep the side
                    // aligned to the front and round its minimum Y upwards.
                    double minY=Math.Ceiling(isoY+ih*ratio/2+height*k/2+5);
                    var rows=(threeViews?new[]{Math.Max(h*172/297,minY)}:Array.Empty<double>()).Concat(new[]{h*178/297,h*192/297,h*206/297})
                        .Concat(zones.Centres(false,fh,2).Select(z=>z+7).OrderByDescending(z=>z)).Distinct().ToArray();
                    foreach(double sideX in new[]{w*351/420,w*385/420}){
                        var axon=new Footprint(new Point(sideX,isoY),iw*ratio,ih*ratio,0);
                        if(!Available(axon,5))continue;
                        foreach(double frontX in new[]{w*170/420,xs.Min()+5}.Distinct())
                        foreach(double frontY in rows){
                            var main=new Footprint(new Point(frontX-5,frontY-7),fw,fh,0);
                            // The thickness mark is above the side view. R2
                            // leaves a small clear gap below it for the axon.
                            var side=new Footprint(new Point(sideX,frontY+(threeViews?16:12)),sw,sh,0);
                            if(threeViews && zones.FourCorners &&
                               UseGrid(bores,width*k/2,height*k/2,sideX-frontX-(width+thickness)*k/2)){
                                if(frontY>isoY && FitsGrid(zones,frontX,frontY,sideX,width*k/2,height*k/2,thickness*k/2,axon,gap))
                                    return new SheetPlan(frontX,frontY,sideX,sideX,isoY,k,ratio,widthOnAxis:true);
                                continue;
                            }
                            if(frontX>=sideX || frontY<=isoY || !Available(main,2) || !Available(side,5) ||
                               main.Conflicts(side,5) || main.Conflicts(axon,5) || side.Conflicts(axon,threeViews?Math.Max(5,gap):5))continue;
                            if(threeViews)
                                return new SheetPlan(frontX,frontY,sideX,sideX,isoY,k,ratio,widthOnAxis:bores.Length>1);
                            var occupied=new[]{main,side,axon};
                            foreach(var cuts in planes){
                                if(--budget<0)return null;
                                if(DrillLayout.Plan(cuts,thickness,occupied,w,h,zones,gap,
                                    fitsRear:proposal=>DrillLayout.Rear(width,height,
                                        occupied.Concat(proposal.Select(c=>c.Box)).ToArray(),w,h,zones,gap)!=null)!=null)
                                    return new SheetPlan(frontX,frontY,sideX,sideX,isoY,k,ratio,widthOnAxis:true);
                            }
                        }
                    }
                    continue;
                }
                double x=xs.Min(),mx=x+5;
                double sx=Math.Max(x+fw/2+sw/2+5.1,mx+width*k/2+60+thickness*k/2);
                foreach(double y in zones.Centres(false,fh,2).Select(z=>z+7).OrderBy(z=>z)){
                    var main=new Footprint(new Point(x,y-7),fw,fh,0);
                    var side=new Footprint(new Point(sx,y+12),sw,sh,0);
                    if(!Available(main,2) || !Available(side,5))continue;
                    foreach(double ratio in new[]{iso,30/Math.Max(iw,ih)}.Distinct()){
                        double cy=y+12-sh/2-5.1-ih*ratio/2;
                        var axon=new Footprint(new Point(sx,cy),iw*ratio,ih*ratio,0);
                        if(!Available(axon,5) || axon.Conflicts(main,5) || axon.Conflicts(side,5))continue;
                        foreach(var cuts in planes){
                            if(--budget<0)return null;
                            var occupied=new[]{main,side,axon};
                            bool FitsRear(LayeredCutLayout[] proposal)=>DrillLayout.Rear(width,height,
                                occupied.Concat(proposal.Select(c=>c.Box)).ToArray(),w,h,zones,gap)!=null;
                            if(DrillLayout.Plan(cuts,thickness,occupied,w,h,zones,gap,
                                fitsRear:DrillLayout.NeedsRear(bores)?(Func<LayeredCutLayout[],bool>)FitsRear:null)!=null)
                                return new SheetPlan(mx,y,sx,sx,cy,k,ratio);
                        }
                    }
                }
            }
            return null;
        }
        internal static SheetPlan Choose(double width,double height,double thickness,double w,double h,
                                         SheetZones zones,bool auto,double fixedScale){
            if(!new[]{width,height,thickness,w,h,fixedScale}.All(v=>Point.Finite(v)&&v>0) || !zones.Fits(w,h))
                throw new InvalidDataException("P01 纸幅或实体尺寸无效。");
            bool Available(Footprint box,double gap)=>box.Inside(w,h,gap) && zones.Conflict(new[]{box},gap)==null;
            double isoW=(width+thickness)/Math.Sqrt(2);
            double isoH=(width+thickness+2*height)/Math.Sqrt(6);
            var candidates=!auto?new[]{fixedScale}:zones.FourCorners?
                new[]{10d,5,2,1.5,1,.75,2d/3,.5,.4,.375,1d/3,.3,.25,.2,.1,.05,.02,.01}:new[]{10d,5,2,1,.5,.2,.1,.05,.02,.01};
            // Bound work on the CAD UI thread even for custom formats with many stamps.
            int remaining=200000;
            void Count(){
                if(--remaining<0)throw new InvalidDataException("P02 四角布局候选过多，请简化禁放区或指定比例。");
            }
            foreach(double k in candidates){
                double a=width*k,b=height*k,t=thickness*k;
                if(auto && Math.Max(a,b)<55)continue;
                double iso=Math.Min(k,Math.Min(64/isoH,Math.Min(96/isoW,Math.Min(80/width,40/height))));
                bool portrait=w<h;
                if(zones.FourCorners){
                    // Keep the note and ordinate reserve intact. Move the aligned pair
                    // into free bands and try the largest readable axonometric first.
                    double fw=a+(portrait?72:104),fh=b+80,sw=Math.Max(30,t+10),sh=b+32;
                    var xs=zones.Centres(true,fw,2).OrderBy(x=>Math.Abs(x-w*.4)).ToArray();
                    var ys=zones.Centres(false,fh,2).Select(y=>y+7)
                        .Concat(zones.Centres(false,sh,2).Select(y=>y-12)).Distinct().OrderByDescending(y=>y).ToArray();
                    var sides=zones.Centres(true,sw,2).OrderByDescending(x=>x).ToArray();
                    var pairs=new System.Collections.Generic.List<(double X,double Y,double Side,Footprint Front,Footprint Edge)>();
                    foreach(double cx in xs)
                    foreach(double cy in ys){
                        Count();
                        double mx=cx+(portrait?0:5);
                        var f=new Footprint(new Point(cx,cy-7),fw,fh,0);
                        if(!Available(f,2))continue;
                        foreach(double sx in sides){
                            Count();
                            if(sx-t/2<mx+a/2+(portrait?48:60))continue;
                            var e=new Footprint(new Point(sx,cy+12),sw,sh,0);
                            if(Available(e,2) && !f.Conflicts(e,3))pairs.Add((mx,cy,sx,f,e));
                        }
                    }
                    if(pairs.Count==0)continue;
                    double minimum=30/Math.Max(isoW,isoH);
                    foreach(double ratio in new[]{iso,iso*.9,iso*.8,iso*.7,iso*.6,iso*.5,minimum}.Distinct()){
                        if(ratio>iso || (auto && ratio<minimum))continue;
                        double iw=isoW*ratio,ih=isoH*ratio;
                        var cols=zones.Centres(true,iw,5).OrderByDescending(x=>x).ToArray();
                        var rows=zones.Centres(false,ih,5);
                        foreach(var pair in pairs)
                        foreach(double col in new[]{pair.Side}.Concat(cols))
                        foreach(double row in rows){
                            Count();
                            var axon=new Footprint(new Point(col,row),iw,ih,0);
                            if(Available(axon,5) && !axon.Conflicts(pair.Front,5) && !axon.Conflicts(pair.Edge,5))
                                return new SheetPlan(pair.X,pair.Y,pair.Side,col,row,k,ratio);
                        }
                    }
                    continue;
                }
                foreach(double x in portrait?new[]{w*.42,w*.45,w*.4}:new[]{w*166/420,w*.44,w*.36,w*.49})
                foreach(double y in portrait?new[]{h*.72,h*.69,h*.75}:new[]{h*192/297,h*.63,h*.61,h*.69,h*.56})
                foreach(double side in portrait?new[]{w-27,w-30,w-33}:new[]{w*353/420,w*.79,w*.87}){
                    if(side-t/2<x+a/2+(portrait?48:60))continue;
                    // On portrait sheets leave 36 mm on each side for the
                    // compact hole notes and ordinate labels. Recheck native marks after placement.
                    var front=new Footprint(new Point(portrait?x:x-5,y-7),a+(portrait?72:104),b+80,0);
                    var edge=new Footprint(new Point(side,y+12),Math.Max(30,t+10),b+32,0);
                    if(!Available(front,2)||!Available(edge,2)||front.Conflicts(edge,3))continue;
                    foreach(double ratio in new[]{iso,iso*.8,iso*.6}){
                        if(auto && Math.Max(isoW,isoH)*ratio<30)continue;
                        foreach(double col in portrait?new[]{w*.65,w*.5,w*.35,side}:new[]{side})
                        foreach(double row in new[]{h*104/297,h*.32,h*.39,h*.28,h*.24}){
                            var axon=new Footprint(new Point(col,row),isoW*ratio,isoH*ratio,0);
                            if(Available(axon,5) && !axon.Conflicts(front,5) && !axon.Conflicts(edge,2))
                                return new SheetPlan(x,y,side,col,row,k,ratio);
                        }
                    }
                }
            }
            throw new InvalidDataException("P02 无法同时容纳视图和标注，请核对纸幅、禁放区或固定比例。");
        }
    }
}
