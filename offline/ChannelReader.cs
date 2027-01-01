using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using static SWOffline.Layout.ChannelProfile;

namespace SWOffline.Layout {
    // A cylinder split by another bore can have multiple faces. Match its
    // surface axis and the two exterior circles, never count faces as holes.
    internal static class ChannelReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static void Require(bool ok,string detail){
            if(!ok)throw new InvalidDataException("C32 "+detail);
        }
        static int Axis(double[] vector,int offset){
            for(int i=0;i<3;i++)
                if(Enumerable.Range(0,3).All(j=>Math.Abs(Math.Abs(vector[j+offset])-(i==j?1:0))<1e-8))
                    return i;
            return -1;
        }
        static double Limit(IBody2 body,int axis,int sign){
            double x=0,y=0,z=0;
            Require(body.GetExtremePoint(axis==0?sign:0,axis==1?sign:0,axis==2?sign:0,out x,out y,out z),
                "无法读取通道所在的板面。");
            return new[]{x,y,z}[axis]*1000;
        }
        internal static ChannelProfile Read(IModelDoc2 part,IBody2 body){
            var faces=((object[])body.GetFaces()).Cast<IFace2>().ToArray();
            var cylinders=faces.Select(f=>(ISurface)f.GetSurface()).Where(s=>s.IsCylinder())
                .Select(s=>(double[])s.CylinderParams).ToArray();
            // Leave ordinary Z-axis bores, windows and slot walls to their own readers.
            if(!cylinders.Any(c=>Axis(c,3)==0 || Axis(c,3)==1))return null;
            XYZ Corner(int sign)=>new XYZ(Limit(body,0,sign),Limit(body,1,sign),Limit(body,2,sign));
            var min=Corner(-1);var max=Corner(1);
            var planes=faces.Where(f=>((ISurface)f.GetSurface()).IsPlane()).ToArray();
            Require(planes.Length==6 && planes.Length+cylinders.Length==faces.Length,
                "侧孔含额外台阶、孔底或其他曲面，请核对剖面。");
            var seen=new HashSet<int>();
            var mouths=new List<Mouth>();
            foreach(var face in planes){
                var normal=(double[])face.Normal;
                int k=Axis(normal,0);
                Require(k>=0 && seen.Add(2*k+(normal[k]>0?1:0)),"板面方向不唯一。");
                var plane=normal[k]>0?max:min;
                int lines=0;
                foreach(IEdge edge in (object[])face.GetEdges()){
                    var curve=(ICurve)edge.GetCurve();
                    if(curve.IsLine()){
                        var a=(IVertex)edge.GetStartVertex();var b=(IVertex)edge.GetEndVertex();
                        Require(a!=null && b!=null && new[]{a,b}.All(vertex=>{
                            var p=(double[])vertex.GetPoint();
                            return Near(p[k]*1000,plane[k]) && Enumerable.Range(0,3).All(i=>
                                Near(p[i]*1000,min[i]) || Near(p[i]*1000,max[i]));
                        }),"外轮廓与矩形板不符。");
                        lines++;continue;
                    }
                    Require(curve.IsCircle() && edge.GetStartVertex()==null,"侧面孔口不完整。");
                    var c=(double[])curve.CircleParams;
                    Require(Axis(c,3)==k && Near(c[k]*1000,plane[k]),"孔口不在对应端面。");
                    mouths.Add(new Mouth(k,new XYZ(c[0]*1000,c[1]*1000,c[2]*1000),c[6]*2000));
                }
                Require(lines==4,"板边不连续或存在开口槽。");
            }
            // Intersecting cylinders can exceed the volume error bound at
            // IBody2 default precision. Ask for an accurate, single-part result
            // without changing the document's mass property settings.
            double[] mass;
            if(mouths.Count==4){
                var solids=((IPartDoc)part).GetBodies2(0,false) as object[];
                Require(solids!=null && solids.Length==1 && ReferenceEquals(solids[0],body),
                    "交叉孔体积校验要求同一配置下的单实体。");
                mass=part.Extension.GetMassProperties2(2,out int status,true) as double[];
                Require(status==0,"交叉孔体积计算失败，请检查配置与实体。");
            }else mass=body.GetMassProperties(1) as double[];
            Require(mass!=null && mass.Length>=4,"实体体积无法读取。");
            var profile=new ChannelProfile(min,max,mouths,mass[3]*1e9);
            bool Matches(double[] c,Passage p)=>Axis(c,3)==p.Axis && Near(c[6]*2000,p.Diameter) &&
                Enumerable.Range(0,3).All(i=>i==p.Axis || Near(c[i]*1000,p.Low.Center[i]));
            Require(profile.Channels.All(p=>cylinders.Any(c=>Matches(c,p))) &&
                cylinders.All(c=>profile.Channels.Any(p=>Matches(c,p))),"通道孔口与内部孔壁轴线不一致。");
            return profile;
        }
    }
}
