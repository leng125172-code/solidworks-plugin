using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cut = SWOffline.Layout.HoleProfile.Section;

namespace SWOffline.Layout {
    // Each wall is an inward-facing cylinder/cone bounded by two full circles
    // or a full circle and its apex. The reader must check topology, normals
    // and axis alignment first. Use the same mm precision as BoreGeometry.Mm.
    internal sealed class AxialProfiles {
        internal readonly struct Ring {
            internal readonly double X,Y,Z,Diameter;
            internal Ring(double x,double y,double z,double diameter){
                X=x;Y=y;Z=z;Diameter=diameter;
            }
            internal bool Valid=>Point.Finite(X) && Point.Finite(Y) && Point.Finite(Z) &&
                Point.Finite(Diameter) && Diameter>=0;
        }

        internal readonly struct Wall {
            internal readonly Ring A,B;
            internal Wall(Ring a,Ring b){A=a;B=b;}
            internal Cut FromFront(double frontZ,double rearZ){
                if(!A.Valid || !B.Valid || A.X!=B.X || A.Y!=B.Y || A.Z==B.Z ||
                    Math.Min(A.Z,B.Z)<Math.Min(frontZ,rearZ) ||
                    Math.Max(A.Z,B.Z)>Math.Max(frontZ,rearZ))
                    throw new InvalidDataException("H22 请核对孔壁端点、板面及同轴关系。");
                double a=Math.Abs(A.Z-frontZ),b=Math.Abs(B.Z-frontZ);
                return a<b?new Cut(a,b,A.Diameter,B.Diameter):new Cut(b,a,B.Diameter,A.Diameter);
            }
        }

        internal readonly double X,Y,RemovedVolume;
        internal readonly HoleProfile Profile;
        // Keep the original front coordinate system and include the drill tip
        // for overlap checks, even if the machining face is the back.
        readonly Cut[] cuts;

        AxialProfiles(double x,double y,double thickness,Cut[] sections){
            X=x;Y=y;cuts=sections;
            try{
                Profile=new HoleProfile(thickness,sections);
            }catch(InvalidDataException e){
                throw new InvalidDataException($"H22 孔中心 X={x}，Y={y} mm 的孔壁或加工方向不明确。",e);
            }
            RemovedVolume=sections.Sum(c=>Math.PI/12*(c.End-c.Start)*(c.A*c.A+c.A*c.B+c.B*c.B));
            if(!Point.Finite(RemovedVolume) || RemovedVolume<=0)
                throw new InvalidDataException($"H23 孔中心 X={x}，Y={y} mm 的去除体积无效。");
        }

        static double Diameter(Cut c,double z)=>c.A+(c.B-c.A)*((z-c.Start)/(c.End-c.Start));

        void CheckSeparate(AxialProfiles other){
            double dx=X-other.X,dy=Y-other.Y;
            double distance=Math.Sqrt(dx*dx+dy*dy);
            foreach(var a in cuts)foreach(var b in other.cuts){
                double start=Math.Max(a.Start,b.Start),end=Math.Min(a.End,b.End);
                if(start>end)continue;
                // The sum of the two radii is linear on this common interval.
                // Tangency is ambiguous as neither rim remains a complete circle.
                if(2*distance<=Math.Max(Diameter(a,start)+Diameter(b,start),Diameter(a,end)+Diameter(b,end)))
                    throw new InvalidDataException($"H24 孔中心 ({X}, {Y}) 与 ({other.X}, {other.Y}) 的孔壁接触或相交，请核对剖面。");
            }
        }

        // expectedRemovedVolume is in mm³ and excludes unrelated pockets and slots.
        internal static AxialProfiles[] Classify(double frontZ,double rearZ,IEnumerable<Wall> walls,
                                                double? expectedRemovedVolume=null){
            var thickness=Math.Abs(frontZ-rearZ);
            if(!Point.Finite(thickness) || thickness<=0 || walls==null)
                throw new InvalidDataException("H22 缺少板面或孔壁。");
            var holes=walls.GroupBy(w=>new {w.A.X,w.A.Y})
                .OrderByDescending(g=>g.Key.Y).ThenBy(g=>g.Key.X)
                .Select(g=>new AxialProfiles(g.Key.X,g.Key.Y,thickness,
                    g.Select(w=>w.FromFront(frontZ,rearZ)).ToArray())).ToArray();
            if(holes.Length==0)throw new InvalidDataException("H22 缺少孔壁。");
            for(int i=0;i<holes.Length;i++)
                for(int j=0;j<i;j++)holes[i].CheckSeparate(holes[j]);
            if(expectedRemovedVolume.HasValue){
                double expected=expectedRemovedVolume.Value;
                if(!Point.Finite(expected) || expected<=0 ||
                    Math.Abs(holes.Sum(h=>h.RemovedVolume)-expected)>Math.Max(.0001,expected*1e-8))
                    throw new InvalidDataException("H23 孔壁去除体积与实体不一致，请核对孔数、钻尖和台阶。");
            }
            return holes;
        }
    }
}
