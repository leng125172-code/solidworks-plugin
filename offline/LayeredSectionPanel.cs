using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SWOffline.Layout {
    // Read-only review of the reconstructed material. No COM objects or
    // drawing annotations are touched by the UI or its paint callbacks.
    internal static class LayeredSectionPanel {
        internal static TabPage Create(LayeredPlate plate,LayeredSections[] sections,LayeredCutLayout[] plan){
            var page=new TabPage("整板剖切预览（计算值）");
            var selector=new ComboBox{Dock=DockStyle.Top,DropDownStyle=ComboBoxStyle.DropDownList};
            var info=new Label{Dock=DockStyle.Top,Height=78,Padding=new Padding(8)};
            var plot=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
            string LabelFor(int id)=>id<0?"H"+(-id):(id+1).ToString();
            string Ids(int[] ids)=>string.Join("、",ids.Select(LabelFor));
            for(int i=0;i<sections.Length;i++){
                var cut=sections[i];
                var action=plan==null?"待核对":(plan[i].ExistingLabel==null?"新增 ":"保留 ")+LayeredCutCheck.Label(plan,i);
                selector.Items.Add($"剖切 {i+1}　{action}　核对第 {Ids(cut.Targets)} 项　从 ({cut.Start.X:0.###}, {cut.Start.Y:0.###}) 到 ({cut.End.X:0.###}, {cut.End.Y:0.###}) mm");
            }
            selector.SelectedIndexChanged+=(s,e)=>{
                if(selector.SelectedIndex<0)return;
                var cut=sections[selector.SelectedIndex];
                info.Text=$"从起点依次穿过第 {Ids(cut.Crossings)} 项。材料分为 {cut.Faces} 块，合计 {cut.Area:0.###} mm²。\r\n"+
                    "上方为正面，下方为背面。斜线表示保留材料，白色表示切除。此图为模型计算结果，请对照原生剖视图复核。";
                plot.Invalidate();
            };
            plot.Resize+=(s,e)=>plot.Invalidate();
            plot.Paint+=(s,e)=>{
                if(selector.SelectedIndex<0 || plot.Width<150 || plot.Height<100)return;
                var cut=sections[selector.SelectedIndex];
                double k=Math.Min((plot.ClientSize.Width-80)/cut.Length,(plot.ClientSize.Height-80)/plate.Thickness);
                if(k<=0)return;
                float left=(float)((plot.ClientSize.Width-cut.Length*k)/2);
                float bottom=(float)((plot.ClientSize.Height+plate.Thickness*k)/2);
                PointF At(double x,double z)=>new PointF(left+(float)(x*k),bottom-(float)(z*k));
                var g=e.Graphics;
                using(var brush=new HatchBrush(HatchStyle.ForwardDiagonal,Color.SteelBlue,Color.AliceBlue))
                using(var material=new GraphicsPath(FillMode.Alternate)){
                    material.AddRectangle(new RectangleF(left,At(0,plate.Thickness).Y,(float)(cut.Length*k),(float)(plate.Thickness*k)));
                    foreach(var b in cut.Voids)material.AddPolygon(new[]{At(b.Left,b.Low),At(b.Right,b.Low),
                        At(b.TopRight,b.High),At(b.TopLeft,b.High)});
                    g.FillPath(brush,material);
                }
                g.DrawString("正面",plot.Font,Brushes.Black,2,At(0,plate.Thickness).Y-plot.Font.Height-5);
                g.DrawString("背面",plot.Font,Brushes.Black,2,bottom+5);
                float occupied=4+g.MeasureString("正面",plot.Font).Width;
                foreach(var id in cut.Crossings){
                    var band=cut.Voids.First(b=>b.Site==id);
                    float x=At((band.Left+band.Right)/2,0).X;
                    string label=LabelFor(id);
                    float w=g.MeasureString(label,plot.Font).Width;
                    // The full crossing list stays visible above the sketch.
                    // Omit overcrowded callouts instead of drawing over them.
                    if(x-w/2<occupied || x+w/2>plot.Width)continue;
                    g.DrawString(label,plot.Font,Brushes.DarkBlue,x-w/2,At(0,plate.Thickness).Y-plot.Font.Height-5);
                    occupied=x+w/2+3;
                }
            };
            page.Controls.Add(plot);page.Controls.Add(info);page.Controls.Add(selector);
            selector.SelectedIndex=0;
            return page;
        }
    }
}
