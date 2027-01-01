using System;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // All positions are view centres in sheet mm. A horizontal cut in the
    // front view gives XZ below it. For XY, cut vertically in the side view
    // and project to its right. Keep the XZ top view for the second mouth.
    internal sealed class ChannelSheet {
        internal readonly Point Main,Side,Iso,Section,Top;
        internal readonly double Scale,IsoScale;
        internal readonly bool NeedsTop;

        ChannelSheet(Point main,Point side,Point iso,Point section,Point top,double scale,double isoScale,bool needsTop){
            Main=main;Side=side;Iso=iso;Section=section;Top=top;
            Scale=scale;IsoScale=isoScale;NeedsTop=needsTop;
        }

        // Map the section plane into its parent view. The transform translates
        // in metres but the channel centre and view envelope use millimetres.
        internal static double CutCoordinate(ChannelProfile p,double[] m,double scale){
            bool vertical=p.Channels.Length==2;
            return ProjectAxis(p.Min[p.SectionNormal]+p.SectionOffset,p.SectionNormal,vertical?0:1,m,scale);
        }

        // Dimension text belongs halfway from the projected datum to the rim
        // centre, including mirrored side and top views. Never use the stock centre.
        internal static Point LocationText(ChannelProfile p,ChannelProfile.Mouth mouth,double[] m,double scale){
            if(mouth.Axis!=0 && mouth.Axis!=1)
                throw new InvalidDataException("C42 通道孔口方向无法投影。");
            int u=mouth.Axis==0?2:0,v=mouth.Axis==0?1:2;
            double Mid(int i)=>(p.Min[i]+mouth.Center[i])/2;
            return new Point(ProjectAxis(Mid(u),u,0,m,scale),ProjectAxis(Mid(v),v,1,m,scale));
        }

        static double ProjectAxis(double coordinate,int normal,int idx,double[] m,double scale){
            if(m==null || m.Length<13 || !m.Take(13).All(Point.Finite) ||
               !Point.Finite(scale) || scale<=0 || Math.Abs(m[12]-scale)>1e-7 ||
               Math.Abs(Math.Abs(m[3*normal+idx])-1)>1e-7 ||
               Enumerable.Range(0,3).Any(i=>i!=normal && Math.Abs(m[3*i+idx])>1e-7))
                throw new InvalidDataException("C42 视图方向或比例与通道不符。");
            return m[9+idx]*1000+coordinate*m[3*normal+idx]*m[12];
        }

        // IView.GetSectionLineInfo2: one line, layer, segment count, 7 doubles
        // per segment, two arrow records and two text points plus height.
        // Some standards leave a gap in the middle of a straight cut.
        // SW 2021 returns segment endpoints in the parent sketch, even
        // when the section view is placed elsewhere on a scaled sheet.
        // Keep the header, line types, arrows and text untouched.
        internal static double[] ProjectCutLine(double[] info,double[] inverse){
            if(info==null || info.Length<35 || !info.All(Point.Finite) || info[0]!=1 ||
                info[2]*7!=info.Length-28 || (info.Length-28)%7!=0)
                throw new InvalidDataException("C45 无法唯一读取母视图的剖切线。");
            var result=(double[])info.Clone();
            for(int i=4;i<info.Length-25;i+=7){
                var local=new double[6];
                Array.Copy(info,i,local,0,6);
                var points=LayeredCutCheck.SheetLine(local,inverse);
                Array.Copy(points,0,result,i,6);
            }
            return result;
        }

        internal static void CheckCutLine(double[] info,bool vertical,double at,double low,double high){
            const double tolerance=.001;
            if(info==null || info.Length<35 || !info.All(Point.Finite) || info[0]!=1 ||
                info[2]*7!=info.Length-28 || (info.Length-28)%7!=0 ||
                !Point.Finite(at) || !Point.Finite(low) || !Point.Finite(high) || high<=low)
                throw new InvalidDataException("C45 无法唯一读取母视图的剖切线。");
            double min=double.PositiveInfinity,max=double.NegativeInfinity;
            int fixedAxis=vertical?0:1;
            for(int i=3;i<info.Length-25;i+=7){
                double a=info[i+2-fixedAxis]*1000,b=info[i+5-fixedAxis]*1000;
                if(!Point.Finite(a) || !Point.Finite(b) || Math.Abs(a-b)<=tolerance ||
                    Math.Abs(info[i+1+fixedAxis]*1000-at)>tolerance ||
                    Math.Abs(info[i+4+fixedAxis]*1000-at)>tolerance)
                    throw new InvalidDataException("C45 剖切线偏离孔轴或含无效线段。");
                min=Math.Min(min,Math.Min(a,b));max=Math.Max(max,Math.Max(a,b));
            }
            if(min>low+tolerance || max<high-tolerance)
                throw new InvalidDataException("C45 剖切线未跨越板件。");
        }

        internal static ChannelSheet Choose(ChannelProfile p,double w,double h,SheetZones zones,bool auto,double fixedScale){
            if(p==null || zones==null || !new[]{w,h,fixedScale}.All(v=>Point.Finite(v) && v>0) || !zones.Fits(w,h))
                throw new InvalidDataException("C34 请核对通道板、纸幅、图框和比例。");
            bool cross=p.Channels.Length==2;
            if(p.Channels[0].Axis!=0 || (cross && p.Channels[1].Axis!=1))
                throw new InvalidDataException("C35 当前剖切布局仅适用 X 向通道或 XY 正交孔，请复核模型方向。");

            double x=p.Max.X-p.Min.X,y=p.Max.Y-p.Min.Y,z=p.Max.Z-p.Min.Z;
            double isoW=(x+z)/Math.Sqrt(2),isoH=(x+z+2*y)/Math.Sqrt(6);
            bool Fits(Footprint box)=>box.Inside(w,h,3) && zones.Conflict(new[]{box},3)==null;
            // Allow space above for the overall length, thickness and callout,
            // and below for the section label. Check actual CAD marks again.
            var scales=auto?new[]{10d,5,2,1,.5,.2,.1,.05,.02,.01}:new[]{fixedScale};
            foreach(double k in scales){
                double a=x*k,b=y*k,t=z*k;
                if(a>w || b>h || t>Math.Min(w,h))continue;
                if(auto && (Math.Max(a,b)<55 || p.Channels.Any(c=>c.Diameter*k<3)))continue;
                // Reserve independent left/right rails at each projection.
                // Spread remaining width between the frame and adjacent views.
                double frontW=a+(cross?36:48),sideW=t+28,cutW=cross?a+20:0;
                double free=w-frontW-sideW-cutW-(cross?8:4);
                if(free<6)continue;
                double iso=Math.Min(k,Math.Min(1,Math.Min(92/isoW,68/isoH)));
                foreach(double ratio in new[]{iso,iso*.8,iso*.6}){
                    if(auto && Math.Max(isoW,isoH)*ratio<30)continue;
                    foreach(double inset in new[]{.34,.43,.26,.5,.18})
                    foreach(double shift in new[]{0d,-.08,.08,-.16,.16}){
                        double extra=free*(1-2*inset)/(cross?2:1);
                        double mainX=free*(inset+shift)+frontW/2;
                        double sideX=mainX+(frontW+sideW)/2+4+extra;
                        double cutX=sideX+(sideW+cutW)/2+4+extra;
                        foreach(double high in new[]{.70,.68,.73,.65,.75,.62,.78,.59,.55}){
                            var main=new Point(mainX,h*high);
                            var side=new Point(sideX,main.Y);
                            var front=new Footprint(main+new Point(0,8),frontW,b+48,0);
                            var end=new Footprint(side+new Point(0,8),sideW,b+48,0);
                            if(!Fits(front) || !Fits(end))continue;
                            var right=new Point(cutX,main.Y);
                            var cut=cross?new Footprint(right,cutW,b+36,0):null;
                            if(cross && !Fits(cut))continue;
                            foreach(double low in new[]{.36,.39,.33,.42,.30,.45,.27,.24,.20}){
                                var below=new Point(mainX,h*low);
                                if(main.Y-below.Y<(b+t)/2+44)continue;
                                var lower=new Footprint(below,frontW,t+46,0);
                                if(!Fits(lower))continue;
                                foreach(double col in new[]{cross?cutX:sideX,sideX,(mainX+w)/2,w*.74,w*.65,w*.82})
                                foreach(double dy in new[]{0d,12,-12,24,-24}){
                                    var axon=new Point(col,below.Y+dy);
                                    var box=new Footprint(axon,isoW*ratio,isoH*ratio,0);
                                    if(!Fits(box) || box.Conflicts(front,5) || box.Conflicts(end,5) ||
                                        box.Conflicts(lower,5) || (cross && box.Conflicts(cut,5)))continue;
                                    return new ChannelSheet(main,side,axon,cross?right:below,
                                        cross?below:default(Point),k,ratio,cross);
                                }
                            }
                        }
                    }
                }
            }
            throw new InvalidDataException("C36 通道视图、剖面及标注空间不足，请更换纸幅或调整比例和禁放区。");
        }
    }
}
