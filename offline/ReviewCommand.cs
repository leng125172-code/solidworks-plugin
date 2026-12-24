using System;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        const int ReviewGroupId=17330865;
        ISldWorks application;
        ICommandManager manager;
        bool ownsGroup,reviewing;

        void RegisterReview(ISldWorks sw,int cookie){
            application=sw;
            manager=sw.GetCommandManager(cookie);
            if(manager.GetCommandGroup(ReviewGroupId)!=null)
                throw new InvalidOperationException("Group already in use");
            int errors=0;
            var group=manager.CreateCommandGroup2(ReviewGroupId,"安装板助手",
                "检查当前图纸的尺寸标注","安装板助手",-1,true,ref errors);
            if(group==null)throw new InvalidOperationException("Command group");
            ownsGroup=true;
            var item=group.AddCommandItem2("复核当前图纸",-1,"检查尺寸文字、压线和悬空关联",
                "尺寸复核",-1,nameof(ReviewSheet),nameof(CanReview),1,1);
            group.HasToolbar=false;
            group.HasMenu=true;
            if(item<0 || !group.Activate() || group.get_CommandID(item)<=0)
                throw new InvalidOperationException("Review command");
        }
        bool RemoveReview(){
            try {
                return !ownsGroup || manager.RemoveCommandGroup2(ReviewGroupId,false)==1;
            } catch { return false; }
            finally {ownsGroup=false;manager=null;application=null;}
        }

        public int CanReview(){
            try {return !reviewing && application?.IActiveDoc2 is IDrawingDoc ? 1:0;}
            catch {return 0;}
        }
        sealed class Owner : IWin32Window {
            public IntPtr Handle {get;}
            public Owner(long handle){Handle=new IntPtr(handle);}
        }
        public void ReviewSheet(){
            if(CanReview()!=1)return;
            reviewing=true;
            try {
                var data=SheetReview.Read((IDrawingDoc)application.IActiveDoc2);
                using(var dialog=new Form{Text="安装板助手 · 当前图纸复核",Width=750,Height=450,
                    StartPosition=FormStartPosition.CenterParent,MinimizeBox=false}){
                    var title=new Label{Dock=DockStyle.Top,Height=62,Padding=new Padding(10),
                        Text=$"视图 {data.ViewCount}    尺寸 {data.Count}    需核对 {data.Findings.Count} 项\r\n仅检查当前页的尺寸文字间距、压线和悬空关联。请人工核对漏标、图框和加工要求。"};
                    var list=new ListBox{Dock=DockStyle.Fill,HorizontalScrollbar=true};
                    list.Items.AddRange(data.Findings.ToArray());
                    if(list.Items.Count==0)list.Items.Add(data.Count==0?"本页没有可检查的尺寸。":"本次检查未发现冲突，请继续人工复核。");
                    var close=new Button{Text="关闭",Dock=DockStyle.Bottom,Height=36,DialogResult=DialogResult.Cancel};
                    dialog.Controls.Add(list);dialog.Controls.Add(title);dialog.Controls.Add(close);
                    dialog.CancelButton=close;
                    dialog.ShowDialog(new Owner(((IFrame)application.Frame()).GetHWndx64()));
                }
            } catch {
                MessageBox.Show("复核未完成，请人工检查当前页。","安装板助手",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            } finally {reviewing=false;}
        }
    }
}
