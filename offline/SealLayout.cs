using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    internal sealed class AxialLayout {
        internal readonly LayeredSheet Sheet;
        internal readonly Point Cut;
        AxialLayout(LayeredSheet sheet,Point cut){Sheet=sheet;Cut=cut;}
        internal static AxialLayout Choose(SealProfile p,KeywayProfile key,double w,double h,SheetZones zones,bool auto,double scale,
            Point? main=null,Point? side=null,Point? iso=null,double isoScale=1,Point? back=null,double backScale=1,ReliefProfile relief=null,RaisedProfile raised=null,PocketProfile pocket=null,EdgeFinishProfile finish=null,
            Point? existingCut=null){
            bool vertical=raised!=null || finish!=null || pocket?.Vertical==true;
            if((p==null?0:1)+(key==null?0:1)+(relief==null?0:1)+(raised==null?0:1)+(pocket==null?0:1)+(finish==null?0:1)!=1)throw new InvalidDataException("J11 剖面类型不唯一。");
            double d=finish?.Length??pocket?.Length??raised?.Length??relief?.Length??key?.Length??p.Stock, height=finish?.Width??pocket?.Width??raised?.Width??relief?.Width??key?.Diameter??p.Stock, t=finish?.Height??pocket?.Thickness??raised?.Height??relief?.Thickness??key?.Diameter??p.Thickness;
            bool Fits(Footprint b)=>b.Inside(w,h,5) && zones.Conflict(new[]{b},5)==null;
            double[] Axis(bool x,double size)=>zones.Centres(x,size,5);
            Point[] Options(Point? pin,double x,double y){
                if(pin.HasValue)return new[]{pin.Value};
                return Axis(true,x).SelectMany(px=>Axis(false,y).Select(py=>new Point(px,py))).ToArray();
            }
            bool rearPocket=pocket?.HasRear==true;
            bool rear=p?.Back==true || rearPocket || back.HasValue;
            if(zones==null || !zones.Fits(w,h) || !Point.Finite(scale) || scale<=0 || main.HasValue!=side.HasValue ||
                (existingCut.HasValue && !main.HasValue) ||
                (back.HasValue && !(backScale>0)) || (iso.HasValue && !(isoScale>0)))
                throw new InvalidDataException("J11 纸幅或视图比例异常。");
            var scales=!vertical?new[]{5d,3,2,1.5,1,.75,.5,.25}:new[]{5d,3,2,1.5,1,5d/6,.75,.5,.25};
            foreach(double k in auto && !main.HasValue?scales:new[]{scale}){
                if(auto && !main.HasValue && k*d<55)continue;
                double size=d*k,fw=size+44,fh=height*k+(relief==null?24:44),cH=t*k+(key==null?28:36),sw=t*k+(key==null?8:16);
                if(pocket!=null){
                    fw=size+46+16*Math.Max(0,(pocket.Sites.Length-1)/2);
                    fh=height*k+44;
                    cH=t*k+28;
                }
                if(pocket?.Vertical==true){
                    fw=size+44;
                    fh=height*k+46+16*((pocket.Sites.Length-1)/2);
                    cH=fh;
                }else if(vertical){
                    fw=size+(raised?.Boss==true?24:10);fh=height*k+40;
                    cH=height*k+26;sw=t*k+6;
                }
                double cw=!vertical?fw:t*k+(pocket!=null?28:finish==null?26:40);
                double r=!rear?0:back.HasValue?backScale:rearPocket?k:Math.Min(k,Math.Max(.5*k,36/d));
                // Rear pockets carry the location and span dimensions on the back.
                double rw=d*r+(rearPocket?46+16*Math.Max(0,(pocket.Sites.Length-1)/2):14);
                double rh=height*r+(rearPocket?44:14);
                if(pocket?.Vertical==true && rearPocket){
                    rw=d*r+44;
                    rh=height*r+46+16*((pocket.Sites.Length-1)/2);
                }
                if(pocket?.Back==true){fw=size+14;fh=height*k+14;}
                double iw=(d+t)/Math.Sqrt(2),ih=(d+t+2*height)/Math.Sqrt(6);
                double i=iso.HasValue?isoScale:Math.Min(k,38/Math.Max(iw,ih));
                if(!iso.HasValue && Math.Max(iw,ih)*i<30 || rear && !back.HasValue && d*r<35)continue;
                var axons=Options(iso,iw*i+6,ih*i+6);
                var rears=rear?Options(back,rw,rh):new[]{default(Point)};
                var centers=Options(main,fw,fh).AsEnumerable();
                if(vertical && !main.HasValue)
                    centers=centers.Concat(Axis(true,cw).SelectMany(x=>Axis(false,fh)
                        .Select(y=>new Point(x+(cw+fw)/2+5.1,y))));
                foreach(var m in centers.OrderByDescending(v=>v.Y)){
                    var front=new Footprint(m,fw,fh,0);
                    if(!Fits(front))continue;
                    // A retained cut is checked at the original centre and main scale,
                    // with the same dimension clearance as a newly created section.
                    var cuts=existingCut.HasValue?new[]{existingCut.Value}:
                        !vertical?Axis(false,cH).Concat(new[]{m.Y-(fh+cH)/2-5.1,m.Y+(fh+cH)/2+5.1}).Select(y=>new Point(m.X,y)):
                        new[]{m.X-(fw+cw)/2-5.1,m.X+(fw+cw)/2+5.1}.Concat(Axis(true,cw)).Select(x=>new Point(x,m.Y));
                    foreach(var at in cuts){
                        var cut=new Footprint(at,cw,cH,0);
                        if(!Fits(cut) || front.Conflicts(cut,5))continue;
                        foreach(double x in side.HasValue?new[]{side.Value.X}:Axis(true,sw).Concat(new[]{m.X+(fw+sw)/2+5.1})){
                            var end=side??new Point(x,m.Y);
                            var sideBox=new Footprint(end,sw,height*k+8,0);
                            if(!side.HasValue && x<=m.X || !Fits(sideBox) || sideBox.Conflicts(front,5) || sideBox.Conflicts(cut,5))continue;
                            bool Clear(Footprint b)=>Fits(b) && !b.Conflicts(front,5) && !b.Conflicts(cut,5) && !b.Conflicts(sideBox,5);
                            foreach(var b in rears){
                                var rb=new Footprint(b,rw,rh,0);
                                if(rear && !Clear(rb))continue;
                                foreach(var a in axons){
                                    var ab=new Footprint(a,iw*i+6,ih*i+6,0);
                                    if(Clear(ab) && (!rear || !rb.Conflicts(ab,5)))
                                        return new AxialLayout(new LayeredSheet(m,end,b,a,k,r,i),at);
                                }
                            }
                        }
                    }
                }
            }
            if(rearPocket)throw new InvalidDataException("J11 当前图框无法同时放下主视、背视、侧视、轴测和剖面及其尺寸。请保留固定区域，调整视图位置或选用更大纸幅。");
            throw new InvalidDataException("J11 剖面空间不足，请调整视图或纸幅。");
        }
    }
}
