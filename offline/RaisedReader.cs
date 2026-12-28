using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using Edge=SWOffline.Layout.WindowContour.Edge;

namespace SWOffline.Layout {
    // Stock-relative coordinates in mm. Read only a single full-length
    // rectangular elevation or a single cylindrical boss on the upper land.
    internal static class RaisedReader {
        static bool Near(double a,double b)=>Math.Abs(a-b)<=1e-6;
        static bool Area(IFace2 face,double value)=>value>0 &&
            Math.Abs(face.GetArea()*1e6-value)<=Math.Max(.00001,value*1e-7);
        static bool Axis(double[] n,int offset,int axis)=>n!=null && n.Length>=offset+3 &&
            Enumerable.Range(0,3).All(i=>Near(Math.Abs(n[offset+i]),axis==i?1:0));
        static IEdge[] Edges(IFace2 f)=>(f.GetEdges() as object[])?.Cast<IEdge>().ToArray()??Array.Empty<IEdge>();
        static double[] Vertex(object v)=>v is IVertex p?p.GetPoint() as double[]:null;
        internal static RaisedProfile Read(IBody2 body){
            if(body==null || !(body.GetFaces() is object[] faces) || (faces.Length!=8 && faces.Length!=10))return null;
            var lo=LayeredReader.Bounds(body,-1);
            var hi=LayeredReader.Bounds(body,1);
            double At(double[] v,int k)=>(v[k]-lo[k])*1000;
            double length=At(hi,0),width=At(hi,1),height=At(hi,2);
            var planes=new List<(IFace2 Face,int Axis,double Sign,double Position)>();
            IFace2 cylinder=null;
            foreach(IFace2 face in faces){
                var s=(ISurface)face.GetSurface();
                if(s.IsCylinder() && cylinder==null && faces.Length==8){cylinder=face;continue;}
                if(!s.IsPlane())return null;
                var n=face.Normal as double[];
                int axis=Array.FindIndex(new[]{0,1,2},k=>Axis(n,0,k));
                if(axis<0)return null;
                var edge=Edges(face).FirstOrDefault();
                if(edge==null)return null;
                var v=Vertex(edge.GetStartVertex());
                if(v==null){
                    var curve=(ICurve)edge.GetCurve();
                    if(!curve.IsCircle() || axis!=2)return null;
                    v=curve.CircleParams as double[];
                    if(v==null || v.Length<7)return null;
                }
                planes.Add((face,axis,n[axis],At(v,axis)));
            }
            IFace2 Plane(int axis,int sign,double pos){
                var hits=planes.Where(f=>f.Axis==axis && Near(f.Sign,sign) && Near(f.Position,pos)).ToArray();
                return hits.Length==1?hits[0].Face:null;
            }
            Edge[] Lines(IEdge[] edges,int axis,double pos){
                int u=axis==0?1:0,w=axis==2?1:2;
                Point Project(double[] p)=>new Point(At(p,u),At(p,w));
                var result=new List<Edge>();
                foreach(var e in edges){
                    if(!((ICurve)e.GetCurve()).IsLine())return null;
                    var a=Vertex(e.GetStartVertex());var b=Vertex(e.GetEndVertex());
                    if(a==null || b==null || !Near(At(a,axis),pos) || !Near(At(b,axis),pos))return null;
                    result.Add(new Edge(Project(a),Project(b)));
                }
                return result.ToArray();
            }
            bool Rectangle(IFace2 face,int axis,double pos,double u,double v,double du,double dv,double hole=0){
                if(face==null || face.GetLoopCount()!=(hole>0?2:1) || !Area(face,du*dv-hole))return false;
                var native=Edges(face);
                if(hole>0)native=native.Where(e=>!((ICurve)e.GetCurve()).IsCircle()).ToArray();
                if(native.Length!=4)return false;
                var lines=Lines(native,axis,pos);
                var corners=new[]{new Point(u,v),new Point(u+du,v),new Point(u+du,v+dv),new Point(u,v+dv)};
                return lines!=null && Enumerable.Range(0,4).All(i=>lines.Count(new Edge(corners[i],corners[(i+1)%4]).Same)==1);
            }
            if(!Rectangle(Plane(2,-1,0),2,0,0,0,length,width))return null;
            var lands=planes.Where(f=>f.Axis==2 && f.Sign>0 && f.Position>1e-6 && f.Position<height-1e-6).ToArray();
            if(lands.Length!=(faces.Length==10?2:1))return null;
            double t=lands[0].Position,rise=height-t;
            if(lands.Any(f=>!Near(f.Position,t)))return null;
            var mass=body.GetMassProperties(1) as double[];
            if(mass==null || mass.Length<4 || !Point.Finite(mass[3]) || mass[3]<=0)return null;
            var cap=Plane(2,1,height);
            if(cap==null || cap.GetLoopCount()!=1)return null;
            try{
                if(cylinder!=null){
                    var data=((ISurface)cylinder.GetSurface()).CylinderParams as double[];
                    if(!Axis(data,3,2) || data.Length<7 || !data.All(Point.Finite) || data[6]<=0)return null;
                    double x=At(data,0),y=At(data,1),r=data[6]*1000,disk=Math.PI*r*r;
                    bool Ring(IEdge e,double z){
                        var curve=(ICurve)e.GetCurve();
                        if(!curve.IsCircle() || e.GetStartVertex()!=null || e.GetEndVertex()!=null)return false;
                        var c=curve.CircleParams as double[];
                        return Axis(c,3,2) && c.Length>=7 && Near(c[6]*1000,r) &&
                            Near(At(c,0),x) && Near(At(c,1),y) && Near(At(c,2),z);
                    }
                    var land=lands[0].Face;
                    var wall=Edges(cylinder);
                    if(cylinder.GetLoopCount()!=2 || wall.Length!=2 || !Area(cylinder,2*Math.PI*r*rise) ||
                        wall.Count(e=>Ring(e,t))!=1 || wall.Count(e=>Ring(e,height))!=1 ||
                        !Area(cap,disk) || Edges(cap).Length!=1 || !Ring(Edges(cap)[0],height) ||
                        !Rectangle(land,2,t,0,0,length,width,disk) || Edges(land).Length!=5 ||
                        Edges(land).Count(e=>Ring(e,t))!=1)return null;
                    foreach(int sign in new[]{-1,1}){
                        double px=sign<0?0:length,py=sign<0?0:width;
                        if(!Rectangle(Plane(0,sign,px),0,px,0,0,width,t) ||
                            !Rectangle(Plane(1,sign,py),1,py,0,0,length,t))return null;
                    }
                    return new RaisedProfile("BOSS",length,width,t,x,y,2*r,rise,mass[3]*1e9);
                }
                var roof=Lines(Edges(cap),2,height);
                if(roof==null || roof.Length!=4)return null;
                double start=roof.Min(e=>Math.Min(e.A.Y,e.B.Y)),end=roof.Max(e=>Math.Max(e.A.Y,e.B.Y));
                bool low=Near(start,0),high=Near(end,width);
                if(low && high || (low || high)!=(faces.Length==8) || !Rectangle(cap,2,height,0,start,length,end-start))return null;
                var profile=new RaisedProfile(faces.Length==8?"STEP":"RIB",length,width,t,0,start,end-start,rise,mass[3]*1e9);
                foreach(int sign in new[]{-1,1}){
                    double px=sign<0?0:length,py=sign<0?0:width,at=sign<0?start:end;
                    var face=Plane(0,sign,px);
                    if(face==null || face.GetLoopCount()!=1)return null;
                    var section=Lines(Edges(face),0,px);
                    if(section==null || section.Length!=faces.Length-2)return null;
                    profile.Match(face.GetArea()*1e6,section);
                    bool flush=sign<0?low:high;
                    if(!Rectangle(Plane(1,sign,py),1,py,0,0,length,flush?height:t))return null;
                    if(!flush && (!Rectangle(Plane(1,sign,at),1,at,0,t,length,rise) ||
                        lands.Count(f=>Rectangle(f.Face,2,t,0,sign<0?0:end,length,sign<0?start:width-end))!=1))return null;
                }
                return profile;
            }catch(InvalidDataException){return null;}
        }
    }
}
