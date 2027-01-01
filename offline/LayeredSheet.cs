using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Centres and dimension clearances in sheet mm. An existing view is an
    // anchor, never a suggestion to move or rescale the engineer's drawing.
    internal sealed class LayeredSheet {
        internal LayeredCutLayout[] Cuts{get;set;}
        internal readonly Point Main,Side,Rear,Iso;
        internal readonly double Scale,RearScale,IsoScale;

        internal LayeredSheet(Point main,Point side,Point rear,Point iso,double k,double r,double i){
            Main=main;Side=side;Rear=rear;Iso=iso;
            Scale=k;RearScale=r;IsoScale=i;
        }

        internal static LayeredSheet Choose(double width,double height,double thickness,bool rear,
            double w,double h,SheetZones zones,bool auto,double fixedScale,Point? main=null,
            Point? side=null,Point? iso=null,double isoScale=1,Point? back=null,double backScale=1){
            bool Positive(double x)=>Point.Finite(x) && x>0;
            if(zones==null || !zones.Fits(w,h) || !new[]{width,height,thickness,w,h,fixedScale}.All(Positive) ||
               (iso.HasValue && !Positive(isoScale)) || (back.HasValue && !Positive(backScale)))
                throw new InvalidDataException("G54 请核对综合板外形、纸幅、禁放区及视图比例。");
            bool portrait=w<h,needRear=rear || back.HasValue;
            bool chooseScale=auto && !main.HasValue && !side.HasValue;
            double isoW=(width+thickness)/Math.Sqrt(2),isoH=(width+thickness+2*height)/Math.Sqrt(6);
            bool Fits(Footprint box)=>box.Inside(w,h,3) && zones.Conflict(new[]{box},3)==null;
            // Landscape: rear over iso on the right. Portrait: both below
            // the aligned main/side pair, clear of the full-width title block.
            IEnumerable<Point> Centres(Point? anchor,double[] xs,double[] ys){
                if(anchor.HasValue){yield return anchor.Value;yield break;}
                foreach(double x in xs)
                    foreach(double y in ys)yield return new Point(x*w,y*h);
            }
            var mains=Centres(main,portrait?new[]{.38,.42,.36,.46,.33}:new[]{.29,.275,.32,.35,.4,.45},
                portrait?new[]{.735,.72,.69,.65,.59,.54}:new[]{.59,.57,.54,.51,.48,.43,.64,.69}).ToArray();
            var backs=Centres(back,portrait?new[]{.27,.32,.38,.66,.72}:new[]{.81,.83,.78,.74,.67,.50,.28},
                portrait?new[]{.375,.36,.40,.43,.48,.74}:new[]{.745,.72,.69,.64,.58,.46,.36,.28}).ToArray();
            var axes=Centres(iso,portrait?new[]{.72,.66,.60,.48,.30}:new[]{.81,.83,.78,.74,.66,.5,.32,.20},
                portrait?new[]{.375,.36,.40,.43,.48,.74}:new[]{.385,.36,.41,.44,.50,.58,.68,.76,.24,.18}).ToArray();
            var sideXs=portrait?new[]{.79,.83,.75,.87,.71}:new[]{.60,.57,.63,.66,.70,.75,.82,.89};
            var scales=!chooseScale?new[]{fixedScale}:zones.FourCorners?
                new[]{10d,5,2,1,.75,2d/3,.5,.25,.2,.1,.05,.02,.01}:new[]{10d,5,2,1,.5,.25,.2,.1,.05,.02,.01};
            // Tall title and process blocks can leave a narrow band for an
            // isometric view. Preserve paper readability on through-only sheets.
            bool compact=zones.FourCorners && !needRear;
            if(compact && portrait && !iso.HasValue)
                axes=axes.Concat(Centres(null,new[]{.72,.60,.48,.30},new[]{.42,.44,.46})).ToArray();
            if(compact && chooseScale)scales=scales.Concat(new[]{.4,.375,1d/3,.3}).OrderByDescending(s=>s).ToArray();
            foreach(double k in scales){
                double a=width*k,b=height*k,t=thickness*k;
                if(a+46>w || b+48>h || t+22>w || (chooseScale && Math.Max(a,b)<55))continue;
                var pairs=new List<(Point Front,Point End,Footprint F,Footprint E)>();
                foreach(var m in mains){
                    var front=side.HasValue && !main.HasValue?new Point(m.X,side.Value.Y):m;
                    var f=new Footprint(front,a+46,b+48,0);
                    if(!Fits(f))continue;
                    foreach(double sx in sideXs){
                        var end=side??new Point(sx*w,front.Y);
                        var e=new Footprint(end,t+22,b+42,0);
                        if((side.HasValue || end.X>front.X) && Fits(e) && !f.Conflicts(e,5))
                            pairs.Add((front,end,f,e));
                        if(side.HasValue)break;
                    }
                }
                // A snug portrait pair can fit between the frame margins
                // even when neither of its centres is on the coarse grid.
                // Pack the two full envelopes as a unit, only for new views.
                if(pairs.Count==0 && portrait && !main.HasValue && !side.HasValue){
                    double fw=a+46,ew=t+22,distance=(fw+ew)/2+5.1;
                    foreach(double x in zones.Centres(true,fw+ew+5.1,3))
                    foreach(double y in mains.Select(p=>p.Y).Distinct()){
                        var front=new Point(x-(ew+5.1)/2,y);
                        var end=new Point(front.X+distance,y);
                        var f=new Footprint(front,fw,b+48,0);
                        var e=new Footprint(end,ew,b+42,0);
                        if(Fits(f) && Fits(e) && !f.Conflicts(e,5))
                            pairs.Add((front,end,f,e));
                    }
                }
                if(pairs.Count==0)continue;
                var rearScales=!needRear?new[]{0d}:back.HasValue?new[]{backScale}:new[]{k*.5,k*.4,k*.25,k*.2};
                var isoScales=iso.HasValue?new[]{isoScale}:new[]{k*.5,k*.4,k/3,k*.25,k*.2};
                if(compact && !iso.HasValue)
                    isoScales=isoScales.Concat(new[]{k*2/3,k*.75,k,Math.Min(k,4d/15),Math.Min(k,.2),Math.Min(k,.15)}).ToArray();
                foreach(double r in rearScales){
                    if(needRear && (width*r+32>w || height*r+32>h ||
                        (!back.HasValue && Math.Max(width,height)*r<35)))continue;
                    foreach(double i in isoScales){
                        if(isoW*i+6>w || isoH*i+6>h || (!iso.HasValue && Math.Max(isoW,isoH)*i<30))continue;
                        var isoBoxes=axes.Select(p=>(P:p,Box:new Footprint(p,isoW*i+6,isoH*i+6,0)))
                            .Where(v=>Fits(v.Box)).ToArray();
                        if(isoBoxes.Length==0)continue;
                        foreach(var p in needRear?backs:new[]{default(Point)}){
                            var rearBox=needRear?new Footprint(p,width*r+32,height*r+32,0):null;
                            if(needRear && !Fits(rearBox))continue;
                            foreach(var pair in pairs){
                                bool Clear(Footprint box)=>!box.Conflicts(pair.F,5) && !box.Conflicts(pair.E,5);
                                if(needRear && !Clear(rearBox))continue;
                                foreach(var v in isoBoxes)
                                    if(Clear(v.Box) && (!needRear || !v.Box.Conflicts(rearBox,5)))
                                        return new LayeredSheet(pair.Front,pair.End,p,v.P,k,r,i);
                            }
                        }
                    }
                }
            }
            throw new InvalidDataException("G54 图框内无法安全容纳综合板视图及尺寸，请核对原视图位置、禁放区或纸幅。");
        }
    }
}
