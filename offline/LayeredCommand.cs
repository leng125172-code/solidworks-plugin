using System;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        // Inspection only until the required sections and dimensions are in place.
        bool InspectLayers(IBody2 body){
            var plate=LayeredReader.Read(application,body);
            if(plate==null)return false;
            using(var dialog=new Form{Text="安装板助手 · 槽层复核",Width=1120,Height=610,
                StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
                var title=new Label{Dock=DockStyle.Top,Height=66,Padding=new Padding(12),
                    Text=$"共 {plate.Sites.Length} 处结构，尺寸单位 mm。以毛坯 X、Y 最小端为零点，正面为 Z 最大端。\r\n"+
                        "本次仅核对切除层和余厚。未修改原件，尚未生成关联标注或交付文件。"};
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
                for(int i=0;i<plate.Sites.Length;i++){
                    var r=new LayeredReview(plate.Sites[i]);
                    grid.Rows.Add(i+1,r.Form,r.Location,r.Size,r.Faces,r.Web,r.Section);
                }
                var close=new Button{Text="关闭复核",DialogResult=DialogResult.Cancel,Dock=DockStyle.Bottom,Height=42};
                dialog.Controls.Add(grid);dialog.Controls.Add(title);dialog.Controls.Add(close);
                dialog.CancelButton=close;
                dialog.ShowDialog(new Owner(((IFrame)application.Frame()).GetHWndx64()));
            }
            return true;
        }
    }
}
