using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using static SWOffline.Layout.ChannelProfile;

namespace SWOffline.Layout {
    internal static class ChannelHatches {
        static XYZ Vertex(object item){
            if(!(item is IVertex v) || !(v.GetPoint() is double[] a) || a.Length!=3)
                throw new InvalidDataException("C46 剖面角点不可读。");
            return new XYZ(a[0]*1000,a[1]*1000,a[2]*1000);
        }

        static ChannelSection.Face Read(object item){
            if(!(item is IFaceHatch hatch) || !(hatch.Face is IFace2 face) ||
                !(face.GetSurface() is ISurface surface) || !surface.IsPlane() ||
                face.GetLoopCount()!=1 || !(face.GetLoops() is object[] loops) || loops.Length!=1 ||
                !(loops[0] is ILoop2 loop) || !loop.IsOuter() ||
                !(loop.GetEdges() is object[] edges) || edges.Length!=4 ||
                !edges.All(e=>e is IEdge edge && edge.GetCurve() is ICurve c && c.IsLine()) ||
                !(loop.GetVertices() is object[] points))
                throw new InvalidDataException("C46 未能读取通道材料的单一矩形剖面。");
            return new ChannelSection.Face(points.Select(Vertex).ToArray(),face.GetArea()*1e6);
        }

        internal static ChannelSection.Face[] Verify(IView section,ChannelProfile profile){
            try{
                if(section.GetFaceHatchCount()!=profile.Regions.Length ||
                    !(section.GetFaceHatches() is object[] hatches) || hatches.Length!=profile.Regions.Length)
                    throw new InvalidDataException("C46 剖面填充数量与通道不一致。");
                var faces=hatches.Select(Read).ToArray();
                ChannelSection.Check(profile,faces);
                return faces;
            }catch(COMException ex){
                throw new InvalidDataException("C46 无法读取剖面填充，请核对剖视图。",ex);
            }
        }
    }
}
