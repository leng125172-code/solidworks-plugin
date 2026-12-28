using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SWOffline.Layout {
    // Model millimetres from the lower left of the shaft's projected stock.
    // Scale is absolute (model to sheet), not a multiplier of the main view.
    internal sealed class ShaftDetail {
        internal readonly Point Local;
        internal readonly double Radius,Scale;
        internal readonly int Index;

        ShaftDetail(Point center,double radius,double scale,int index){
            Local=center;Radius=radius;Scale=scale;Index=index;
        }

        static readonly double[] scales={2,5,10,20,50};
        internal static ShaftDetail[] Required(ShaftProfile p,double mainScale){
            if(p==null || !(mainScale>0) || !Point.Finite(mainScale))
                throw new InvalidDataException("J18 请核对轴件和主视比例。");
            var result=new List<ShaftDetail>();
            double axis=p.Bands.Max(b=>b.Diameter)/2;
            for(int i=0;i<p.Grooves.Length;i++){
                var g=p.Grooves[i];
                double left=(p.Bands[2*i].Diameter-g.Diameter)/2;
                double right=(p.Bands[2*i+2].Diameter-g.Diameter)/2;
                double small=Math.Min(left,right),large=Math.Max(left,right);
                if(g.Width*mainScale>=3 && small*mainScale>=2)continue;
                // Include both shoulders and both roots, even on a relief with
                // different adjacent diameters. Pad the index on the paper.
                var center=new Point(g.Start+g.Width/2,axis+g.Diameter/2+large/2);
                double radius=Math.Max(2.5/mainScale,.5*Math.Sqrt(g.Width*g.Width+large*large)+.75/mainScale);
                double scale=scales.FirstOrDefault(s=>s>mainScale && g.Width*s>=6 && small*s>=4 && 2*radius*s>=24);
                if(scale==0 || !Point.Finite(2*radius*scale))
                    throw new InvalidDataException($"J18 第 {i+1} 道槽无法在可用局部比例下清晰表达。");
                if(result.Count>0){
                    var previous=result[result.Count-1];
                    // A validated multi-groove shaft has one diameter and pitch.
                    if((center.X-previous.Local.X-radius-previous.Radius)*mainScale<1-1e-8)
                        throw new InvalidDataException($"J18 第 {previous.Index+1} 和 {i+1} 道槽的局部索引净距不足，请增大主视比例。");
                }
                result.Add(new ShaftDetail(center,radius,scale,i));
            }
            return result.ToArray();
        }
    }
}
