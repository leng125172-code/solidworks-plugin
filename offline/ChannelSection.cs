using System;
using System.IO;
using System.Linq;
using static SWOffline.Layout.ChannelProfile;

namespace SWOffline.Layout {
    // Actual section faces in model coordinates (mm), independent of sheet scale.
    internal static class ChannelSection {
        internal readonly struct Face {
            internal readonly XYZ[] Vertices;
            internal readonly double Area;
            internal Face(XYZ[] vertices,double area){Vertices=vertices;Area=area;}
        }

        static bool Matches(ChannelProfile p,Region r,Face f){
            if(f.Vertices==null || f.Vertices.Length!=4 || !Point.Finite(f.Area) || f.Area<=0 ||
                Math.Abs(f.Area-r.Area)>Math.Max(1e-6,r.Area*1e-7))return false;
            double plane=p.Min[p.SectionNormal]+p.SectionOffset;
            bool Near(double a,double b)=>Math.Abs(a-b)<=1e-5;
            int corners=0;
            foreach(var vertex in f.Vertices){
                if(!vertex.Valid || !Near(vertex[p.SectionNormal],plane))return false;
                double u=vertex[p.U]-p.Min[p.U],v=vertex[p.V]-p.Min[p.V];
                int x=Near(u,r.U0)?0:Near(u,r.U1)?1:-1;
                int y=Near(v,r.V0)?0:Near(v,r.V1)?1:-1;
                if(x<0 || y<0)return false;
                corners|=1<<(2*y+x);
            }
            return corners==15;
        }

        internal static void Check(ChannelProfile p,Face[] faces){
            if(p==null || faces==null || faces.Length!=p.Regions.Length)
                throw new InvalidDataException("C46 剖面材料区域数量不符。");
            foreach(var region in p.Regions)
                if(faces.Count(face=>Matches(p,region,face))!=1)
                    throw new InvalidDataException("C46 剖面材料区域的平面、角点或面积与通道不符。");
        }
    }
}
