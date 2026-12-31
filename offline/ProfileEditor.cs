using System;
using SWOffline.Layout;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;

namespace SWOffline.Profiles {
    internal sealed class ProfileEditor : Form {
        readonly ProfileStore store;
        readonly ProfileSet data;
        readonly ListBox names=new ListBox{Dock=DockStyle.Fill};
        readonly Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
        readonly TextBox name=new TextBox(), drawing=new TextBox(), format=new TextBox(),font=new TextBox();
        readonly NumericUpDown w=Number(1,10000),h=Number(1,10000),num=Number(.01m,1000),den=Number(.01m,1000),
            text=Number(.1m,100),gap=Number(0,100),places=Number(0,8,0);
        readonly CheckBox automatic=new CheckBox{Text="新建图纸时自动选择比例",AutoSize=true};
        readonly CheckBox hidden=new CheckBox{Text="用虚线显示隐藏边",AutoSize=true};
        readonly CheckBox existing=new CheckBox{Text="补标时也对图纸副本使用此设置",AutoSize=true};
        readonly DataGridView map=new DataGridView{Dock=DockStyle.Fill,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToAddRows=true,AllowUserToDeleteRows=true,RowHeadersWidth=30};
        readonly NumericUpDown frame=Number(0,5000);
        readonly DataGridView zones=new DataGridView{Dock=DockStyle.Fill,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToAddRows=true,AllowUserToDeleteRows=true,RowHeadersWidth=30};
        readonly Button formatLock,formatBrowse,numberSpec;
        readonly ComboBox propertyName=new ComboBox{DropDownStyle=ComboBoxStyle.DropDown,Width=125,
            AccessibleName="零件自定义属性名",MaxDropDownItems=11,IntegralHeight=false,DropDownHeight=210};
        DrawingProfile current,preferred;
        void ShowFormatLock(){
            bool locked=current.formatSha256!=null;
            formatLock.Enabled=current.fourCorners || locked;
            formatLock.Text=locked?"解除图纸格式锁定":"锁定图纸格式版本";
            format.ReadOnly=locked;
            formatBrowse.Enabled=!locked;
        }
        void ToggleFormatLock(){
            try{
                if(current.formatSha256==null){
                    current.formatSha256=DrawingProfile.FormatDigest(DrawingProfile.Resolve(format.Text.Trim(),true));
                    status.Text="已锁定图纸格式（校验码前 12 位 "+current.formatSha256.Substring(0,12)+"）。\r\n请核对偏差表、粗糙度和技术要求，再点“保存配置”。";
                }else{
                    current.formatSha256=null;
                    status.Text="已解锁，保存后生效。更换图纸格式后，请核对图框四角再锁定。";
                }
                ShowFormatLock();
            }catch(InvalidDataException ex){status.Text=ex.Message;}
            catch{status.Text="无法锁定图纸格式，请检查文件路径和读取权限。";}
        }
        bool refreshing;

        static NumericUpDown Number(decimal min,decimal max,int precision=2)=>
            new NumericUpDown{Minimum=min,Maximum=max,DecimalPlaces=precision,Increment=precision==0?1:.25m,Width=86};
        static Button ActionButton(string caption,Action action,int width=78){
            var button=new Button{Text=caption,Width=width,Height=29};
            button.Click+=(s,e)=>action();
            return button;
        }
        static Label Caption(string value)=>new Label{Text=value,AutoSize=true,Anchor=AnchorStyles.Left};
        static FlowLayoutPanel Row(params Control[] controls){
            var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true};
            panel.Controls.AddRange(controls);
            return panel;
        }
        void Pick(TextBox field,string ext){
            using(var picker=new OpenFileDialog{Filter=ext+"|*."+ext,CheckFileExists=true,RestoreDirectory=true}){
                if(picker.ShowDialog(this)==DialogResult.OK)field.Text=picker.FileName;
            }
        }
        void CaptureFields(){
            if(current==null)return;
            map.EndEdit();zones.EndEdit();
            current.frameMm=(double)frame.Value;
            double Read(object v)=>double.TryParse(Convert.ToString(v),System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.CurrentCulture,out var n)?n:double.NaN;
            current.reserved=zones.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow)
                .Select(r=>new ReservedArea{name=Convert.ToString(r.Cells[0].Value).Trim(),x=Read(r.Cells[1].Value),
                    y=Read(r.Cells[2].Value),width=Read(r.Cells[3].Value),height=Read(r.Cells[4].Value)}).ToList();
            current.name=name.Text.Trim();current.drawing=drawing.Text.Trim();current.format=format.Text.Trim();
            current.widthMm=(double)w.Value;current.heightMm=(double)h.Value;
            current.autoScale=automatic.Checked;
            current.scaleNumerator=(double)num.Value;current.scaleDenominator=(double)den.Value;
            current.textHeightMm=(double)text.Value;current.clearanceMm=(double)gap.Value;
            current.isoHiddenLines=hidden.Checked;current.applyIsoToExisting=existing.Checked;
            current.decimals=(int)places.Value;current.font=font.Text.Trim();
            TitleCell Cell(DataGridViewRow r){
                object At(int n)=>r.Cells[n].Value;
                if(Enumerable.Range(2,4).All(i=>string.IsNullOrWhiteSpace(Convert.ToString(At(i)))))return null;
                return new TitleCell{x=Read(At(2)),y=Read(At(3)),width=Read(At(4)),height=Read(At(5))};
            }
            current.fields=map.Rows.Cast<DataGridViewRow>().Where(r=>!r.IsNewRow)
                .Select(r=>new Mapping{cell=Cell(r),numberPosition=Convert.ToString(r.Cells[6].Value).Trim(),target=Convert.ToString(r.Cells[0].Value).Trim(),property=Convert.ToString(r.Cells[1].Value).Trim()}).ToList();
        }
        void ShowProfile(DrawingProfile profile){
            current=profile;
            refreshing=true;
            try{
                names.Items.Clear();
                foreach(var p in data.profiles)names.Items.Add((p==preferred?"★  ":"    ")+p.name);
                names.SelectedIndex=data.profiles.IndexOf(profile);
                name.Text=profile.name;drawing.Text=profile.drawing;format.Text=profile.format;ShowFormatLock();
                numberSpec.Enabled=profile.fourCorners;
                w.Value=(decimal)profile.widthMm;h.Value=(decimal)profile.heightMm;
                automatic.Checked=profile.autoScale;
                num.Value=(decimal)profile.scaleNumerator;den.Value=(decimal)profile.scaleDenominator;
                text.Value=(decimal)profile.textHeightMm;gap.Value=(decimal)profile.clearanceMm;
                hidden.Checked=profile.isoHiddenLines;existing.Checked=profile.applyIsoToExisting;
                places.Value=profile.decimals;font.Text=profile.font;
                frame.Value=(decimal)profile.frameMm;
                zones.Rows.Clear();
                foreach(var r in profile.reserved)zones.Rows.Add(r.name,r.x,r.y,r.width,r.height);
                map.Rows.Clear();
                foreach(var f in profile.fields)map.Rows.Add(f.target,f.property,f.cell?.x,f.cell?.y,f.cell?.width,f.cell?.height,f.numberPosition);
            } finally {refreshing=false;}
        }
        void PreviewFrame(){
            try{
                CaptureFields();
                current.CheckEditable();
                foreach(var old in OwnedForms.OfType<FramePreview>())old.Close();
                var preview=new FramePreview(current.Copy(current.name));
                AddOwnedForm(preview);
                preview.Show();
            }catch(InvalidDataException ex){status.Text=ex.Message;}
        }
        void Duplicate(){
            CaptureFields();
            int i=1;
            while(data.profiles.Any(p=>p.name=="新模板 "+i))i++;
            var copy=current.Copy("新模板 "+i);
            data.profiles.Add(copy);
            ShowProfile(copy);name.Focus();name.SelectAll();
        }
        void CopyCorners(){
            try{
                CaptureFields();
                int i=1;
                while(data.profiles.Any(p=>p.name=="四角模板 "+i))i++;
                var copy=CornerProfile.Create(current,"四角模板 "+i);
                data.profiles.Add(copy);
                ShowProfile(copy);
                status.Text="请选择图纸格式，按实际图框调整四个区域。\r\n两处图号用同一零件属性，位置分别填“左上”和“底部”。";
            }catch(InvalidDataException ex){status.Text=ex.Message;}
        }
        void FillProperty(){
            if(map.IsCurrentCellInEditMode && !map.EndEdit())return;
            var row=map.CurrentRow;
            if(row==null || row.IsNewRow || String.IsNullOrWhiteSpace(Convert.ToString(row.Cells[0].Value))){
                if(row!=null)map.CurrentCell=row.Cells[0];
                map.Focus();
                status.Text="请先在表格第一列填写图框注释名，再将零件属性填入这一行。";
                return;
            }
            var key=propertyName.Text.Trim();
            if(key.Length==0){
                propertyName.Focus();
                status.Text="请选择或输入零件属性名。";
                return;
            }
            map.CurrentCell=row.Cells[1];
            row.Cells[1].Value=key;
            status.Text="已填入当前行。出图时先查零件配置，找不到再查“摘要信息 → 自定义”。";
        }
        void FillBothNumbers(){
            if(map.IsCurrentCellInEditMode && !map.EndEdit())return;
            try{
                CaptureFields();
                foreach(int i in CornerProfile.UseNumberSpec(current))
                    map.Rows[i].Cells[1].Value=current.fields[i].property;
                status.Text="左上和底部图号都已改用“图号/规格”。点“保存配置”后生效。";
            }catch(InvalidDataException ex){status.Text=ex.Message;}
        }
        void Remove(){
            if(data.profiles.Count==1){status.Text="至少保留一个模板。";return;}
            if(MessageBox.Show(this,"从列表中移除这个模板？磁盘上的模板文件会保留。","移除模板",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            data.profiles.Remove(current);
            if(preferred==current)preferred=data.profiles[0];
            ShowProfile(preferred);
        }
        void LocateRow(DataGridView grid,int index){
            var page=(TabPage)grid.Parent;
            ((TabControl)page.Parent).SelectedTab=page;
            grid.CurrentCell=grid.Rows[index].Cells[0];
            grid.Focus();
        }
        void Persist(){
            try{
                CaptureFields();data.Default=preferred.name;store.Save(data);
                DialogResult=DialogResult.OK;
            }catch(InvalidDataException ex){
                status.Text=ex.Message;
                if(ex.Data["profile"] is string invalid){
                    var profile=data.profiles.First(p=>p.name==invalid);
                    if(profile!=current)ShowProfile(profile);
                    if(ex.Data["titleRow"] is int title)LocateRow(map,title);
                    if(ex.Data["zoneRow"] is int zone)LocateRow(zones,zone);
                }
            }
            catch{status.Text="保存失败。请检查配置文件路径、写入权限及文件是否被占用。";}
        }
        public ProfileEditor(ProfileStore store,ProfileSet data){
            this.store=store;this.data=data;
            Text="安装板助手 · 模板配置";StartPosition=FormStartPosition.CenterParent;
            MinimumSize=new Size(830,570);Size=new Size(940,640);
            AutoScaleMode=AutoScaleMode.Dpi;
            var root=new TableLayoutPanel{ColumnCount=2,RowCount=2,Dock=DockStyle.Fill,Padding=new Padding(12)};
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,198));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            var side=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=6,ColumnCount=1};
            foreach(int height in new[]{30,0,40,40,40,40})side.RowStyles.Add(height==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,height));
            side.Controls.Add(Caption("模板列表    ★ 默认"),0,0);side.Controls.Add(names,0,1);
            side.Controls.Add(Row(ActionButton("复制",Duplicate),ActionButton("移除",Remove)),0,2);
            side.Controls.Add(Row(ActionButton("设为默认",()=>{CaptureFields();preferred=current;ShowProfile(current);},162)),0,3);
            side.Controls.Add(Row(ActionButton("复制为四角模板",CopyCorners,162)),0,4);
            formatLock=ActionButton("",ToggleFormatLock,162);
            side.Controls.Add(Row(formatLock),0,5);
            root.Controls.Add(side,0,0);
            var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=10};
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,102));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,86));
            int line=0;
            void Field(string title,Control control,Button browse=null,int height=36){
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
                grid.Controls.Add(Caption(title),0,line);
                if(control is TextBox)control.Anchor=AnchorStyles.Left|AnchorStyles.Right;
                grid.Controls.Add(control,1,line);
                if(browse!=null)grid.Controls.Add(browse,2,line);else grid.SetColumnSpan(control,2);
                line++;
            }
            Field("模板名称",name);
            Field("工程图模板",drawing,ActionButton("选择…",()=>Pick(drawing,"drwdot")));
            formatBrowse=ActionButton("选择…",()=>Pick(format,"slddrt"));
            Field("图纸格式",format,formatBrowse);
            Field("纸张（mm）",Row(Caption("宽"),w,Caption("高"),h));
            automatic.CheckedChanged+=(s,e)=>num.Enabled=den.Enabled=!automatic.Checked;
            Field("视图比例",Row(num,Caption("∶"),den,automatic));
            Field("轴测图",Row(hidden,existing));
            places.Width=56;
            Field("标注样式",Row(Caption("字高 mm"),text,Caption("最小间距 mm"),gap,Caption("小数位数"),places));
            Field("标注字体",font);
            Field("图框边距 mm",Row(frame,Caption("下表坐标从纸张左下角量起，单位 mm。\r\n标题栏的坐标和宽高全留空时，请手动核对位置。")),height:42);
            grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            map.Columns.Add("field","图框注释名");map.Columns.Add("property","零件属性名");
            map.Columns[1].ToolTipText="可选上方属性或直接输入。先读零件配置，再查“摘要信息 → 自定义”，取评估值。";
            foreach(var key in new[]{"左下 X","左下 Y","宽度","高度"})map.Columns.Add(key,key);
            map.Columns.Add("numberPosition","图号位置");
            map.Columns[0].FillWeight=map.Columns[1].FillWeight=210;
            foreach(DataGridViewColumn col in map.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
            var tabs=new TabControl{Dock=DockStyle.Fill};
            foreach(var key in new[]{"区域名称","左下 X","左下 Y","宽度","高度"})zones.Columns.Add(key,key);
            foreach(DataGridViewColumn col in zones.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
            var fieldsTab=new TabPage("标题栏映射");
            propertyName.Items.AddRange(CornerProfile.PropertyChoices());
            propertyName.SelectedIndex=0;
            numberSpec=ActionButton("两处图号用“图号/规格”",FillBothNumbers,166);
            var choices=Row(Caption("自定义属性"),propertyName,ActionButton("填入当前行",FillProperty,88),
                numberSpec,Caption("出图取评估值"));
            choices.Dock=DockStyle.Top;
            choices.Height=36;
            fieldsTab.Controls.Add(map);
            fieldsTab.Controls.Add(choices);
            tabs.TabPages.Add(fieldsTab);
            var zonesTab=new TabPage("文字禁放区");zonesTab.Controls.Add(zones);tabs.TabPages.Add(zonesTab);
            grid.Controls.Add(tabs,0,9);grid.SetColumnSpan(tabs,3);
            root.Controls.Add(grid,1,0);
            var footer=new TableLayoutPanel{ColumnCount=4,RowCount=1,Dock=DockStyle.Fill};
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,116));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,116));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));
            status.Text=store.Restoring?"已打开备份。核对后点“保存配置”恢复。原文件如有损坏，会另行保留。":
                store.UpgradePending?"这是旧版配置。保存时会先备份再升级，取消则保留原文件。":
                "要新增模板，请先点“复制”，再改模板名称。保存配置不会改动当前图纸。";
            footer.Controls.Add(status,0,0);
            footer.Controls.Add(ActionButton("预览图框",PreviewFrame,106),1,0);
            footer.Controls.Add(ActionButton("保存配置",Persist,106),2,0);
            var cancel=ActionButton("取消",()=>DialogResult=DialogResult.Cancel,86);
            footer.Controls.Add(cancel,3,0);CancelButton=cancel;
            root.Controls.Add(footer,0,1);root.SetColumnSpan(footer,2);
            Controls.Add(root);
            names.SelectedIndexChanged+=(s,e)=>{
                if(refreshing||names.SelectedIndex<0)return;
                var next=data.profiles[names.SelectedIndex];
                CaptureFields();ShowProfile(next);
            };
            preferred=data.profiles.FirstOrDefault(p=>p.name==data.Default)??data.profiles[0];
            ShowProfile(preferred);
        }
    }
}
