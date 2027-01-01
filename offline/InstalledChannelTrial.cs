using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;
using SWOffline.Profiles;
using Pt=SWOffline.Layout.Point;

namespace SWOffline {
    public sealed partial class DrawingTrial {
        static string InstalledChannelId(string mode){
            switch(mode){
                case "engdeepchannelpart":case "engdeepchanneldrawing":return "deepchannel";
                case "engcrosschannelpart":case "engcrosschanneldrawing":return "crosschannel";
                default:return null;
            }
        }
        static bool InstalledChannelSite(string id)=>id=="deepchannel" || id=="crosschannel";
        static string InstalledChannelRecord(string id){
            // Fixed design intent comes from examples/P05.properties and P06.properties.
            // Never infer a feed direction or the absence of thread/fit from a cylinder.
            if(id=="deepchannel")return "1|Plate|R1|D1|plain-through|X+,66,0,8,4,66";
            if(id=="crosschannel")return "1|Plate|R1|D2|plain-through|X+,66,0,8,4,66|Y+,33,20,8,6,40";
            throw new InvalidDataException("channelMode");
        }
        static bool InstalledChannelDatum(string id,string text){
            bool cross=id=="crosschannel";
            return InstalledChannelSite(id) && text.StartsWith(cross?"C33 正交相交通道，":"C33 单通道，",StringComparison.Ordinal) &&
                text.Contains("X 向 Ø4 贯穿 66 mm（侧视）") &&
                text.Contains(cross?"沿 Z 轴从最小端偏移 8 mm":"沿 Y 轴从最小端偏移 20 mm") &&
                text.Contains("配置 Plate，设计依据 "+(cross?"D2":"D1")+"，修订 R1。普通贯穿孔，无螺纹、配合或特殊公差。") &&
                text.Contains("X+ 面进刀，入口中心 (66, 0, 8) mm，Ø4 贯穿 66 mm") &&
                text.Contains("Y+ 面进刀，入口中心 (33, 20, 8) mm，Ø6 贯穿 40 mm")==cross &&
                text.Contains("确认坐标最小端为基准，生成临时图。请核对孔用途和入口端。");
        }
        static string[] InstalledChannelSave(string id,string output){
            bool cross=id=="crosschannel";
            return new[]{"通道剖视预览","剖切线已核对。材料区域 "+(cross?"4 块，合计 2160":"2 块，合计 792")+" mm²。",
                "配置 Plate，设计依据 "+(cross?"D2":"D1")+"，修订 R1。",
                "X+ 面进刀，入口中心 (66, 0, 8) mm，Ø4 贯穿 66 mm",
                cross?"Y+ 面进刀，入口中心 (33, 20, 8) mm，Ø6 贯穿 40 mm":"普通贯穿孔，无螺纹、配合或特殊公差。",
                "请确认加工入口、尺寸和排版。",output};
        }

        void MakeInstalledChannel(IModelDoc2 part,string path,string id){
            string folder=Path.GetDirectoryName(path),fixture=Path.GetFileName(folder);
            string root=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures");
            bool Owned()=>part is IPartDoc && ReferenceEquals(app.IActiveDoc2,part) && app.GetDocumentCount()==1 &&
                String.IsNullOrEmpty(part.GetPathName()) && !File.Exists(path) && !Directory.Exists(path);
            Check(product!=null && Owned() && Guid.TryParseExact(fixture,"N",out _) && path==Path.Combine(root,fixture,"demo.SLDPRT") &&
                !new[]{root,folder}.Any(dir=>(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) &&
                part.SketchManager.ActiveSketch==null,id+"Blank");
            string record=InstalledChannelRecord(id);
            part.ConfigurationManager.ActiveConfiguration.Name="Plate";
            facts["fixtureId"]=fixture;
            BuildChannel(part,id=="crosschannel",()=>{
                Check(Owned() && part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && part.SketchManager.ActiveSketch==null &&
                    part.Extension.get_CustomPropertyManager("Plate").Add3("SWP_Channel",(int)swCustomInfoType_e.swCustomInfoText,record,0)==0,id+"Property");
                part.ForceRebuild3(false);
                part.ClearSelection2(true);
                int err=0,warn=0;
                Check(Owned() && part.Extension.SaveAs(path,0,1,null,ref err,ref warn) && err==0 && warn==0 &&
                    part.GetPathName()==path && !part.GetSaveFlag() && ReferenceEquals(app.IActiveDoc2,part),id+"SavedSource");
                facts["partHash"]=LayeredHash(path);
            });
            VerifyInstalledChannel(part,id);
            facts[id+"Geometry"]="verified";
            facts[id+"Design"]="plain-through";
        }

        ChannelProfile VerifyInstalledChannel(IModelDoc2 part,string id){
            bool cross=id=="crosschannel";
            string record=InstalledChannelRecord(id);
            string path=Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                "SWOffline","fixtures",facts["fixtureId"],"demo.SLDPRT");
            bool Clean()=>part is IPartDoc && !part.GetSaveFlag() && part.GetPathName()==path &&
                part.ConfigurationManager.ActiveConfiguration.Name=="Plate" && LayeredHash(path)==facts["partHash"];
            Check(Clean() && !ModelHoleSchedule.HasSchedule(part,"Plate"),id+"SourceIdentity");
            int status=part.Extension.get_CustomPropertyManager("Plate").Get6("SWP_Channel",false,out var raw,
                out var value,out var resolved,out var linked);
            Check(status==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue && resolved && !linked &&
                raw==record && value==record && part.Extension.get_CustomPropertyManager("").Get6("SWP_Channel",false,
                out _,out _,out _,out _)==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent,id+"DesignProperty");
            var body=FinishStock(part);
            var p=ChannelReader.Read(part,body);
            bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
            bool At(ChannelProfile.XYZ v,double x,double y,double z)=>Near(v.X,x) && Near(v.Y,y) && Near(v.Z,z);
            double volume=p?.SolidVolume??double.NaN;
            Check(!body.IsTemporaryBody() && p!=null && At(p.Min,0,-20,0) && At(p.Max,66,20,16) &&
                p.Channels.Length==(cross?2:1) && p.Intersection.HasValue==cross &&
                Math.Abs(volume-(cross?40350.57970854271:41410.619539452295))<.005,id+"Solid");
            var xHole=p.Channels[0];
            Check(xHole.Axis==0 && Near(xHole.Diameter,4) && Near(xHole.Length,66) &&
                At(xHole.Low.Center,0,0,8) && At(xHole.High.Center,66,0,8),id+"XBore");
            if(cross){
                var yHole=p.Channels[1];
                Check(yHole.Axis==1 && Near(yHole.Diameter,6) && Near(yHole.Length,40) &&
                    At(yHole.Low.Center,33,-20,8) && At(yHole.High.Center,33,20,8) &&
                    At(p.Intersection.Value,33,0,8),id+"YBore");
            }
            ChannelDesign.Verify(p,"Plate",record);
            Check(Clean() && p.SectionNormal==(cross?2:1) && Near(p.SectionOffset,cross?8:20),id+"Binding");
            return p;
        }

        SheetPlan InstalledChannelPlan(IModelDoc2 part,string id,DrawingProfile profile){
            var p=VerifyInstalledChannel(part,id);
            return SheetPlan.FromChannel(ChannelSheet.Choose(p,profile.widthMm,profile.heightMm,profile.Zones(),
                profile.autoScale,profile.scaleNumerator/profile.scaleDenominator));
        }

        // Validate a complete stock rail, not merely a point or a projected line.
        static bool ChannelRail(IEdge e,int along,int axis,double fixedMm,int face,double at){
            if(!((ICurve)e.GetCurve()).IsLine() || !(e.GetStartVertex() is IVertex a) || !(e.GetEndVertex() is IVertex b))return false;
            bool Near(double x,double y)=>Math.Abs(x-y)<1e-6;
            double lo=along==1?-20:0,hi=along==0?66:along==1?20:16;
            var p=(double[])a.GetPoint();var q=(double[])b.GetPoint();
            return new[]{p,q}.All(v=>Near(v[axis]*1000,fixedMm) && Near(v[face]*1000,at)) &&
                Near(Math.Min(p[along],q[along])*1000,lo) && Near(Math.Max(p[along],q[along])*1000,hi);
        }
    }
    public sealed partial class Probe {
        internal static void AuditChannelRecord(IModelDoc2 doc,string record)=>ChannelSeal(doc,record,false);
    }
}
