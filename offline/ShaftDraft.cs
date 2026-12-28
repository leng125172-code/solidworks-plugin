using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        sealed class ShaftJob {
            internal ShaftProfile Profile;
            internal ShaftProfile.EndThread Thread;
            internal string Config,Record,Source,Use;
            internal static ShaftJob Read(IModelDoc2 part,IBody2 body){
                var profile=ShaftReader.Read(body);
                var config=part.ConfigurationManager.ActiveConfiguration.Name;
                var local=part.Extension.get_CustomPropertyManager(config);
                var global=part.Extension.get_CustomPropertyManager("");
                const string name="SWP_Shaft";
                bool Has(ICustomPropertyManager m){
                    var names=m.GetNames() as object[];
                    Require(names!=null || m.Count==0,"J02 配置属性无法读取。");
                    if(profile!=null && names!=null)
                        Require(!names.Cast<string>().Any(n=>n.Equals("SWP_Holes",StringComparison.OrdinalIgnoreCase) ||
                            n.Equals("SWP_Channel",StringComparison.OrdinalIgnoreCase) ||
                            n.Equals("SWP_Undercut",StringComparison.OrdinalIgnoreCase) ||
                            n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase)),"J02 轴件含其他设计清单，请先复核设计记录。");
                    return names!=null && names.Cast<string>().Any(n=>n.Equals(name,StringComparison.OrdinalIgnoreCase));
                }
                Require(!Has(global),"J02 环槽设计须绑定到零件配置。");
                bool declared=Has(local);
                if(profile==null && !declared)return null;
                Require(profile!=null && !part.GetSaveFlag() && !String.IsNullOrWhiteSpace(config),
                    "J02 请保存零件并检查 X 轴、实心外圆、完整圆边及台肩。");
                int result=local.Get6(name,false,out var raw,out var value,out var resolved,out var linked);
                Require(result==(int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue &&
                    resolved && !linked && value==raw,"J02 请在当前配置提供已核准的 SWP_Shaft 设计记录。");
                var use=profile.Bind(config,value,out var thread);
                return new ShaftJob{Profile=profile,Use=use,Thread=thread,Config=config,
                    Source=part.GetPathName(),Record=value};
            }
        }

        bool ConfirmShaft(ShaftJob job){
            var p=job.Profile;
            var g=p.Grooves[0];
            return Ask($"{job.Use}，共 {p.Grooves.Length} 处，宽 {g.Width:0.###}，底径 Ø{g.Diameter:0.###} mm。"+
                (p.Grooves.Length>1?$"节距 {p.Pitch:0.###} mm。":"")+
                $"\r\n设计版本 {job.Record.Split('|')[2]}。请确认轴线沿 X，左端为原点，复核端面定位及公差。"+
                (job.Thread==null?"仅修改临时副本，复核后可另存。":"仅预览轴端关联尺寸，尚未核实螺纹线，禁止另存交付。"),"确认轴槽并预览")==DialogResult.OK;
        }

        void ShaftMarks(IModelDoc2 doc,ShaftJob job,PlateViews views,bool create,ShaftDetail[] needed,
                        System.Collections.Generic.Dictionary<int,IView> details){
            var view=views.Main;
            var part=(IModelDoc2)view.ReferencedDocument;
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1 && view.ReferencedConfiguration==job.Config &&
                part.GetPathName()==job.Source && !part.GetSaveFlag(),"J03 轴件或配置已变化。");
            var body=(IBody2)bodies[0];
            var current=ShaftJob.Read(part,body);
            Require(current!=null && current.Record==job.Record && current.Config==job.Config,"J03 环槽设计已变化。");
            var box=new ViewEnvelope(view);
            var origin=LayeredReader.Bounds(body,-1)[0]*1000;
            var rings=((object[])body.GetEdges()).Cast<IEdge>().ToArray();
            IEdge Ring(double x,double diameter){
                var hits=rings.Where(edge=>{
                    var c=(double[])((ICurve)edge.GetCurve()).CircleParams;
                    return Math.Abs(c[0]*1000-origin-x)<1e-6 && Math.Abs(c[6]*2000-diameter)<1e-6;
                }).ToArray();
                Require(hits.Length==1,"J04 找不到唯一的台肩圆边。");
                return hits[0];
            }
            int radial=0;
            foreach(var spec in current.Profile.Dimensions(current.Thread)){
                var thread=spec.Role=="外螺纹公称直径"?current.Thread:null;
                var a=Ring(spec.X,spec.D);
                var targets=spec.Radial?new[]{a}:new[]{a,Ring(spec.End,spec.EndD)};
                var witness=current.Profile.Witness<IEdge>(spec,Ring,
                    (e,r)=>application.IsSame(e,r)==1 || ChannelMarks.Same(e,r));
                bool Same(IDisplayDimension d){
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    return refs!=null && refs.All(r=>r is IEdge) && witness(refs.Cast<IEdge>().ToArray());
                }
                var owner=view;
                var old=PlateCoordinates.All(view).Where(Same).ToArray();
                var detail=needed.SingleOrDefault(t=>{
                    var g=current.Profile.Grooves[t.Index];
                    return !spec.Radial && spec.X==g.Start && spec.End==g.End;
                });
                IView local=null;
                if(detail!=null)details.TryGetValue(detail.Index,out local);
                var localMarks=local==null?Array.Empty<IDisplayDimension>():PlateCoordinates.All(local).Where(Same).ToArray();
                int others=views.Details.Where(v=>v!=local).Sum(v=>PlateCoordinates.All(v).Count(Same));
                if(ShaftProfile.UseDetail(spec.Role,detail!=null,old.Length,localMarks.Length,others)){
                    if(local==null)continue; // Create missing widths after their detail views exist.
                    owner=local;
                    old=localMarks;
                }
                string reason="J05 "+spec.Role+" 的圆边、尺寸类型或数值不匹配。";
                Require(old.Length==1 || create && old.Length==0,reason);
                double scale=view.ScaleDecimal;
                double x=box.Left+(spec.X+spec.End)*.5*scale;
                double y=spec.Role=="总长"?box.Top+20:spec.Role.StartsWith("节距")?box.Bottom-18:box.Bottom-9;
                if(spec.Radial){
                    x=radial%2==0?box.Left-9-8*(radial/2):box.Right+9+8*(radial/2);
                    y=(box.Top+box.Bottom)*.5;
                    radial++;
                }
                if(owner!=view){
                    var outline=new ViewEnvelope(owner);
                    x=(outline.Left+outline.Right)/2;
                    y=outline.Top+8;
                }
                if(old.Length==0){
                    doc.ClearSelection2(true);
                    try{
                        for(int i=0;i<targets.Length;i++)Require(owner.SelectEntity(targets[i],i>0),reason);
                        var added=(IDisplayDimension)(spec.Radial?doc.AddDiameterDimension2(x*.001,y*.001,0):
                            doc.AddHorizontalDimension2(x*.001,y*.001,0));
                        Require(added!=null,reason);
                        if(thread!=null){
                            // Keep the measured value linked to the selected rim.
                            added.SetText((int)swDimensionTextParts_e.swDimensionTextPrefix,"M");
                            added.SetText((int)swDimensionTextParts_e.swDimensionTextSuffix,thread.Suffix);
                        }
                        doc.ForceRebuild3(false);
                        old=PlateCoordinates.All(owner).Where(Same).ToArray();
                    }finally{doc.ClearSelection2(true);}
                }
                Require(old.Length==1,reason);
                var mark=old[0];
                Require(!mark.IsHoleCallout() && !mark.GetOverride() && !mark.ShowParenthesis && !((IAnnotation)mark.GetAnnotation()).IsDangling() &&
                    (spec.Radial?mark.Type2==(int)swDimensionType_e.swDiameterDimension:
                        mark.Type2==(int)swDimensionType_e.swHorLinearDimension || mark.Type2==(int)swDimensionType_e.swLinearDimension) &&
                    Math.Abs(mark.GetDimension2(0).SystemValue*1000-spec.Value)<1e-6,reason);
                var shot=DisplayReader.Read(mark);
                var parts=shot.Text.Select(t=>t.Text).ToArray();
                if(thread!=null){
                    Require(!shot.Issues.Any() && thread.Matches(parts) &&
                        mark.GetText((int)swDimensionTextParts_e.swDimensionTextPrefix)=="M" &&
                        mark.GetText((int)swDimensionTextParts_e.swDimensionTextSuffix)==thread.Suffix,
                        "J19 外螺纹端径、螺距或等级不符，原有尺寸不自动改写。");
                    continue;
                }
                Require(NominalText.PlainStock(parts,mark.GetDimension2(0).SystemValue,spec.Radial),"J05 "+spec.Role+" 显示值、直径符号或附加文字不符。");
            }
        }
    }
}
