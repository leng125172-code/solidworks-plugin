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
                            n.StartsWith("SWP_Hole_",StringComparison.OrdinalIgnoreCase)),"J02 轴件含逐孔清单，请先复核设计记录。");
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
                return new ShaftJob{Profile=profile,Use=profile.Bind(config,value),Config=config,
                    Source=part.GetPathName(),Record=value};
            }
        }

        bool ConfirmShaft(ShaftJob job){
            var p=job.Profile;
            var g=p.Grooves[0];
            return Ask($"{job.Use}，共 {p.Grooves.Length} 处，宽 {g.Width:0.###}，底径 Ø{g.Diameter:0.###} mm。"+
                (p.Grooves.Length>1?$"节距 {p.Pitch:0.###} mm。":"")+
                $"\r\n设计版本 {job.Record.Split('|')[2]}。请确认轴线沿 X，左端为原点，复核端面定位及公差。仅供预览，可放弃副本。","确认轴槽并预览")==DialogResult.OK;
        }

        void ShaftPreview(Draft draft,PlateViews views,SheetZones zones,bool create){
            var job=draft.Shaft;
            var view=views.Main;
            var part=(IModelDoc2)view.ReferencedDocument;
            var bodies=((IPartDoc)part).GetBodies2(0,false) as object[];
            Require(bodies!=null && bodies.Length==1 && view.ReferencedConfiguration==job.Config &&
                part.GetPathName()==job.Source && !part.GetSaveFlag(),"J03 轴件或配置已变化。");
            var body=(IBody2)bodies[0];
            var current=ShaftJob.Read(part,body);
            Require(current!=null && current.Record==job.Record && current.Config==job.Config,"J03 环槽设计已变化。");
            var doc=draft.Document;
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
            foreach(var spec in current.Profile.Dimensions()){
                var a=Ring(spec.X,spec.D);
                var targets=spec.Radial?new[]{a}:new[]{a,Ring(spec.End,spec.EndD)};
                // Either circular edge of this same cylindrical band can carry
                // its diameter. Equal diameters on different bands stay distinct.
                var alternate=spec.Radial?Ring(current.Profile.Bands.Single(b=>b.Start==spec.X).End,spec.D):null;
                bool Same(IDisplayDimension d){
                    var refs=((IAnnotation)d.GetAnnotation()).GetAttachedEntities3() as object[];
                    return refs!=null && refs.Length==targets.Length &&
                        targets.All(e=>refs.OfType<IEdge>().Any(r=>application.IsSame(e,r)==1 || ChannelMarks.Same(e,r) ||
                            (alternate!=null && (application.IsSame(alternate,r)==1 || ChannelMarks.Same(alternate,r)))));
                }
                var old=PlateCoordinates.All(view).Where(Same).ToArray();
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
                if(old.Length==0){
                    doc.ClearSelection2(true);
                    try{
                        for(int i=0;i<targets.Length;i++)Require(view.SelectEntity(targets[i],i>0),reason);
                        var added=(IDisplayDimension)(spec.Radial?doc.AddDiameterDimension2(x*.001,y*.001,0):
                            doc.AddHorizontalDimension2(x*.001,y*.001,0));
                        Require(added!=null,reason);
                        doc.ForceRebuild3(false);
                        old=PlateCoordinates.All(view).Where(Same).ToArray();
                    }finally{doc.ClearSelection2(true);}
                }
                Require(old.Length==1,reason);
                var mark=old[0];
                Require(!mark.IsHoleCallout() && !mark.GetOverride() && !((IAnnotation)mark.GetAnnotation()).IsDangling() &&
                    (spec.Radial?mark.Type2==(int)swDimensionType_e.swDiameterDimension:
                        mark.Type2==(int)swDimensionType_e.swHorLinearDimension || mark.Type2==(int)swDimensionType_e.swLinearDimension) &&
                    Math.Abs(mark.GetDimension2(0).SystemValue*1000-spec.Value)<1e-6,reason);
            }
            Require(draft.Positions.SequenceEqual(views.Positions()) &&
                !draft.Protected.Except(AllSignatures(views,draft.Work)).Any(),"J06 原视图或标注变化。");
            var check=SheetReview.Read((IDrawingDoc)doc,zones,draft.Profile.clearanceMm);
            draft.Count=check.Count;
            // A returned preview belongs to the engineer, even with open findings.
            // Keep it on recheck failure. ResumeShaft never calls FinishDraft.
            draft.Ready=true;
            Ask($"{job.Use}预览，共 {draft.Count} 项尺寸，{check.Findings.Count} 项待核对。仅供复核，未开放交付。\r\n"+
                String.Join("\r\n",check.Findings.Take(4)),null,"继续调整");
        }
        void ResumeShaft(Draft d){
            var choice=Ask("重新检查轴槽尺寸与关联，或放弃本次临时副本。","重新检查","返回",true);
            if(choice==DialogResult.Cancel)return;
            if(choice==DialogResult.Abort){
                if(Ask("删除本次轴槽预览副本及其修改？原件保留。","确认放弃")==DialogResult.OK)CloseDraft(d);
                return;
            }
            var drawing=(IDrawingDoc)d.Document;
            var zones=MatchZones(drawing,d.Profile);
            Require(zones!=null,"J06 图框已变化。");
            ShaftPreview(d,new PlateViews(drawing),zones,false);
        }
    }
}
