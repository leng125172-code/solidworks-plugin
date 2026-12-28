using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SWOffline.Profiles {
    // Read-only layout preview. Does not open a drawing or evaluate model properties.
    internal sealed class FramePreview : Form {
        readonly DrawingProfile profile;
        readonly Panel canvas=new Panel{Dock=DockStyle.Fill,BackColor=Color.AliceBlue};
        public FramePreview(DrawingProfile p){
            profile=p;
            Text="图框快照 · "+p.name;
            StartPosition=FormStartPosition.CenterParent;
            MinimumSize=new Size(720,460);
            Size=new Size(940,660);
            AutoScaleMode=AutoScaleMode.Dpi;
            var notes=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
                Dock=DockStyle.Right,Width=325,BackColor=Color.White,BorderStyle=BorderStyle.None};
            var close=new Button{Text="返回配置",DialogResult=DialogResult.Cancel,Dock=DockStyle.Bottom,Height=36};
            close.Click+=(s,e)=>Close();
            CancelButton=close;
            notes.Text=string.Join(Environment.NewLine,new[]{
                $"纸幅   {p.widthMm} × {p.heightMm} mm    边距 {p.frameMm} mm",
                p.format,p.formatSha256==null?"格式版本未锁定":"已记录版本  "+p.formatSha256.Substring(0,Math.Min(12,p.formatSha256.Length)),
                "","禁放区   左下坐标 / 宽 × 高（mm）",
                string.Join(Environment.NewLine,p.reserved.Select((r,i)=>
                    $"{i+1}   {r.name}   ({r.x}, {r.y}) / {r.width} × {r.height}")),
                "",p.fourCorners?"橙色区随图纸格式固定。蓝色区显示图号和图纸信息。左上图号倒置 180°，底部正向。":"",
                "绿色框为指定文字单元格。灰色为其他禁放区。","",
                "图框字段  ←  零件属性",
                string.Join(Environment.NewLine,p.fields.Select(f=>f.target+"  ←  "+f.property+(f.cell==null?"（未指定格）":""))),
                "","修改后请重新预览。仅显示配置范围。请在工程图中核对偏差表、粗糙度、技术要求、图号方向和实际文字。"});
            canvas.Paint+=Draw;
            canvas.Resize+=(s,e)=>canvas.Invalidate();
            Controls.Add(canvas);Controls.Add(notes);Controls.Add(close);
        }
        void Draw(object sender,PaintEventArgs e){
            var p=profile;
            var g=e.Graphics;
            double scale=Math.Min((canvas.ClientSize.Width-28)/p.widthMm,(canvas.ClientSize.Height-28)/p.heightMm);
            if(scale<=0)return;
            double left=(canvas.ClientSize.Width-p.widthMm*scale)/2,top=(canvas.ClientSize.Height-p.heightMm*scale)/2;
            RectangleF Box(double x,double y,double w,double h)=>new RectangleF((float)(left+x*scale),
                (float)(top+(p.heightMm-y-h)*scale),(float)(w*scale),(float)(h*scale));
            void Border(RectangleF r,Pen pen)=>g.DrawRectangle(pen,r.X,r.Y,r.Width,r.Height);
            var page=Box(0,0,p.widthMm,p.heightMm);
            g.FillRectangle(Brushes.White,page);
            Border(page,Pens.SlateGray);
            double m=p.frameMm;
            Border(Box(m,m,p.widthMm-2*m,p.heightMm-2*m),Pens.Black);
            for(int i=0;i<p.reserved.Count;i++){
                var a=p.reserved[i];
                var r=Box(a.x,a.y,a.width,a.height);
                int role=p.fourCorners?CornerProfile.Role(a):-1;
                g.FillRectangle(role<0?Brushes.Gainsboro:role<2?Brushes.PeachPuff:Brushes.LightBlue,r);
                Border(r,Pens.SlateGray);
                string label=(i+1).ToString();
                if(g.MeasureString(label+"  "+a.name,Font).Width<r.Width)label+="  "+a.name;
                var size=g.MeasureString(label,Font);
                if(size.Width<=r.Width && size.Height<=r.Height)
                    g.DrawString(label,Font,Brushes.Black,r.X+(r.Width-size.Width)/2,r.Y+(r.Height-size.Height)/2);
            }
            foreach(var f in p.fields){
                var a=f.cell;
                if(a!=null)Border(Box(a.x,a.y,a.width,a.height),Pens.ForestGreen);
            }
        }
    }
}
