using System;
using System.Windows.Forms;
using System.Linq;
using System.IO;
using SWOffline.Profiles;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        bool ConfirmLayers(LayeredPlate plate,LayeredSheet plan,string error=null,ModelHoleSchedule.LayerDesign design=null){
            bool arc=plate.ArcSlots.Length>0;
            using(var dialog=new Form{Text=arc?"安装板助手 · 圆弧槽复核":"安装板助手 · 槽层复核",Width=1120,Height=610,
                StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
                var title=new Label{Dock=DockStyle.Top,Height=84,Padding=new Padding(12),
                    Text=$"共 {plate.Sites.Length+plate.ArcSlots.Length+plate.Bores.Length} 处结构，尺寸单位 mm。以毛坯 X、Y 最小端为零点，正面为 Z 最大端。\r\n"+
                        (plan==null?error:$"主侧比例 {plan.Scale:0.###}，轴测比例 {plan.IsoScale:0.###}。"+
                        (plate.NeedsBack?$"背视比例 {plan.RearScale:0.###}。":"")+
                        (arc?"起角和终角以 X 正向为 0°，逆时针量取。请核对主视图中的圆弧槽及侧视图中的板厚。":
                        $"规划 {plan.Cuts.Length} 个原生剖视，保留 {plan.Cuts.Count(c=>c.ExistingLabel!=null)} 个，新增 {plan.Cuts.Count(c=>c.ExistingLabel==null)} 个。"+
                        "背视 X 向左递增。在副本预览，复核后另存。\r\n斜向闭槽取槽中心，横竖闭槽取首端圆心，左右开口槽取圆心 Y，上下开口槽取圆心 X，窗口取左下边，燕尾槽取下口边。"))};
                var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,
                    AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,
                    SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,
                    AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells};
                grid.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
                grid.DefaultCellStyle.Padding=new Padding(4);
                string[] labels={"序号","结构","位置 X / Y","轮廓及方向","加工面与深度","余厚","需核对的视图"};
                int[] widths={60,110,140,300,180,70,145};
                for(int i=0;i<labels.Length;i++){
                    int n=grid.Columns.Add("field"+i,labels[i]);
                    grid.Columns[n].Width=widths[i];
                    grid.Columns[n].SortMode=DataGridViewColumnSortMode.NotSortable;
                }
                var cuts=LayeredDepths.Read(plate);
                var sections=LayeredSections.Read(plate);
                for(int i=0;i<plate.Sites.Length;i++){
                    var r=new LayeredReview(plate.Sites[i]);
                    var cut=cuts.SingleOrDefault(d=>d.Site==i);
                    string section=r.Section;
                    if(cut!=null && cut.Type!=SlotProfile.Kind.Dovetail)
                        section+=$"\r\n建议剖线 {cut.Angle:0.###}°（相对 X）";
                    grid.Rows.Add(i+1,r.Form,r.Location,r.Size,r.Faces,r.Web,section);
                }
                for(int i=0;i<plate.ArcSlots.Length;i++){
                    var r=new LayeredReview(plate.ArcSlots[i]);
                    grid.Rows.Add(plate.Sites.Length+i+1,r.Form,r.Location,r.Size,r.Faces,r.Web,r.Section);
                }
                for(int i=0;i<plate.Bores.Length;i++){
                    var hole=plate.Bores[i];
                    var spec=design==null?hole.Size:design.Bores[i].Size;
                    var record=design?.Records?[i];
                    bool tap=spec.Purpose==HoleDesign.Use.Thread,pin=spec.Purpose==HoleDesign.Use.Pin;
                    string source=record==null?"":$"\r\n{record.Site.Id} · 依据 {record.Basis}";
                    if(spec.Type==BoreGeometry.Kind.Stepped || spec.Type==BoreGeometry.Kind.Taper){
                        bool taper=spec.Type==BoreGeometry.Kind.Taper;
                        string shape=taper?$"大端 Ø{spec.Outer:0.######}，小端 Ø{spec.Pilot:0.######}，锥度 1:{plate.Thickness/(spec.Outer-spec.Pilot):0.######}":
                            String.Join("，",spec.Steps.Select((w,k)=>k==spec.Steps.Length-1?
                                $"Ø{w.A:0.######} 贯穿":$"Ø{w.A:0.######} 至深 {w.End:0.######}"));
                        grid.Rows.Add("H"+(i+1),taper?"贯穿锥孔":"多级阶梯孔",$"中心 {hole.X:0.######} / {hole.Y:0.######}",
                            shape+source,spec.Face==BoreGeometry.Side.Rear?"反面大端":"正面大端","—",
                            $"轴剖 {spec.SectionMarks} 项"+(spec.Face==BoreGeometry.Side.Rear?"、背视":"、主视"));
                        continue;
                    }
                    if(spec.Type==BoreGeometry.Kind.Shoulder){
                        var profile=LayeredHoleSchedule.Measured(spec,plate.Thickness);
                        var flank=spec.Steps[1];
                        grid.Rows.Add("H"+(i+1),"锥底台肩孔",$"中心 {hole.X:0.######} / {hole.Y:0.######}",
                            $"Ø{spec.Outer:0.######} 深 {flank.Start:0.######}，锥肩 {profile.ShoulderAngle:0.####}° 至深 {flank.End:0.######}"+
                            $"\r\nØ{spec.Pilot:0.######} 至深 {spec.Depth:0.######}，钻尖 {profile.TipAngle:0.####}°"+source,
                            (profile.Rear?"反面":"正面")+$" 总深 {profile.FullDepth:0.######}",$"{profile.Remaining:0.######}",
                            profile.Rear?"背视、轴剖七项":"主视、轴剖七项");
                        continue;
                    }
                    bool step=spec.Type==BoreGeometry.Kind.Counterbore;
                    bool rear=spec.Face==BoreGeometry.Side.Rear;
                    bool blind=spec.Type==BoreGeometry.Kind.Blind;
                    bool tip=spec.TipHeight>0;
                    bool sink=spec.Type==BoreGeometry.Kind.Countersink;
                    double included=spec.EntryAngle>0?spec.EntryAngle:360/Math.PI*Math.Atan2(spec.Outer-spec.Pilot,2*spec.Depth);
                    double angle=spec.TipAngle>0?spec.TipAngle:360/Math.PI*Math.Atan2(spec.Pilot,2*spec.TipHeight);
                    string form=tap?(blind?"盲螺纹孔":"贯穿螺纹孔"):pin?"销孔":step?"圆柱沉孔":sink?"锥形沉头孔":tip?"钻尖盲孔":blind?"平底盲孔":"普通通孔";
                    string thread=tap?$"M{spec.Nominal:0.######}×{spec.Pitch:0.######}-{spec.Tolerance}{spec.HandSuffix} "+
                        (blind?$"有效深 {spec.ThreadDepth:0.######}":"贯穿")+"，底孔 ":"";
                    grid.Rows.Add("H"+(i+1),form+(design?.Records==null?"待核":""),$"中心 {hole.X:0.######} / {hole.Y:0.######}",
                        thread+$"Ø{spec.Pilot:0.######}{(pin?spec.Tolerance:"")}"+(blind?"":" 贯穿")+
                            (step?$"，沉孔 Ø{spec.Outer:0.######}":sink?$"，沉头 Ø{spec.Outer:0.######} × {included:0.####}°":"")+source,
                        step || sink || blind?(rear?"反面":"正面")+
                            (tip?$" 直段 {spec.Depth:0.######}，钻尖 {angle:0.####}°\r\n总深 {spec.Depth+spec.TipHeight:0.######}":sink?$" 锥深（参考）{spec.Depth:0.######}":$" 深 {spec.Depth:0.######}"):"贯穿",
                        blind?$"{plate.Thickness-spec.Depth-spec.TipHeight:0.######}":"—",
                        step || sink || blind?(rear?"主视、背视、轴剖":"主视、轴剖"):"主视");
                }
                var close=new Button{Text="关闭复核",DialogResult=DialogResult.Cancel,Dock=DockStyle.Bottom,Height=42};
                var tabs=new TabControl{Dock=DockStyle.Fill};
                var table=new TabPage("结构与基准");
                table.Controls.Add(grid);
                tabs.TabPages.Add(table);
                if(sections.Length>0)tabs.TabPages.Add(LayeredSectionPanel.Create(plate,sections,plan?.Cuts));
                dialog.Controls.Add(tabs);dialog.Controls.Add(title);dialog.Controls.Add(close);
                if(plan!=null){
                    var preview=new Button{Text="预览尺寸",DialogResult=DialogResult.OK,Dock=DockStyle.Bottom,Height=42};
                    dialog.Controls.Add(preview);
                    if(plate.Bores.Length>0){
                        var verified=new CheckBox{Text=design?.Records!=null?
                            $"已核对逐孔清单修订 {design.Records[0].Revision} 的孔口、用途、规格及设计依据。锥底台肩孔、阶梯孔和贯穿锥孔在轴剖标注。":
                            "已按设计资料逐孔核对，均为普通通孔、平底盲孔或圆柱沉孔，无螺纹、配合或其他特殊要求。逐孔标注。",
                            Dock=DockStyle.Bottom,Height=44};
                        preview.Enabled=false;
                        verified.CheckedChanged+=(sender,args)=>preview.Enabled=verified.Checked;
                        dialog.Controls.Add(verified);
                    }
                    tabs.BringToFront();
                }
                dialog.CancelButton=close;
                return dialog.ShowDialog(new Owner(((IFrame)application.Frame()).GetHWndx64()))==DialogResult.OK;
            }
        }
    }
}
