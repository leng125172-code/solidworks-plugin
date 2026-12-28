using System;
using System.Windows.Forms;
using System.Linq;
using System.IO;
using SWOffline.Profiles;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        bool ConfirmLayers(LayeredPlate plate,LayeredSheet plan,string error=null){
            using(var dialog=new Form{Text="安装板助手 · 槽层复核",Width=1120,Height=610,
                StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
                var title=new Label{Dock=DockStyle.Top,Height=84,Padding=new Padding(12),
                    Text=$"共 {plate.Sites.Length} 处结构，尺寸单位 mm。以毛坯 X、Y 最小端为零点，正面为 Z 最大端。\r\n"+
                        (plan==null?error:$"主侧比例 {plan.Scale:0.###}，轴测比例 {plan.IsoScale:0.###}。"+
                        (plate.NeedsBack?$"背视比例 {plan.RearScale:0.###}。":"")+
                        (plan.Cuts==null?"空间不足，仅预览基础视图，未排入剖视。":$"规划 {plan.Cuts.Length} 个原生剖视。")+
                        "背视 X 向左递增。仅副本预览，禁止交付。\r\n定位取槽首端圆心、开口槽圆心高度、窗左下边及燕尾槽下口边。表中中心仅供对照。")};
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
                var close=new Button{Text="关闭复核",DialogResult=DialogResult.Cancel,Dock=DockStyle.Bottom,Height=42};
                var tabs=new TabControl{Dock=DockStyle.Fill};
                var table=new TabPage("结构与基准");
                table.Controls.Add(grid);
                tabs.TabPages.Add(table);
                if(sections.Length>0)tabs.TabPages.Add(LayeredSectionPanel.Create(plate,sections));
                dialog.Controls.Add(tabs);dialog.Controls.Add(title);dialog.Controls.Add(close);
                if(plan!=null){
                    var preview=new Button{Text="确认基准并预览",DialogResult=DialogResult.OK,Dock=DockStyle.Bottom,Height=42};
                    dialog.Controls.Add(preview);
                    tabs.BringToFront();
                }
                dialog.CancelButton=close;
                return dialog.ShowDialog(new Owner(((IFrame)application.Frame()).GetHWndx64()))==DialogResult.OK;
            }
        }
    }
}
