using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SWOffline.Layout;

namespace SWOffline {
    public sealed partial class Probe {
        // The drawing always references the original part, not assembly-space geometry.
        sealed class SelectedParts {
            internal IModelDoc2 Assembly,Part;
            internal string Source,AssemblyConfig,PreviousConfig;
            internal AssemblyItem[] Items;
            internal bool Shown;
            internal int Index;
            internal AssemblyItem Current=>Items[Index];
            internal string Progress=>$"第 {Index+1} / {Items.Length} 份　{Path.GetFileName(Current.Path)}　配置「{Current.Configuration}」";
        }
        static bool SamePath(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);

        void StartSelectedParts(IModelDoc2 assembly){
            Require(!assembly.GetSaveFlag() && File.Exists(assembly.GetPathName()),"请先保存装配体，再选择要出图的零件。");
            var selection=(ISelectionMgr)assembly.SelectionManager;
            var list=new List<AssemblyItem>();
            int count=selection.GetSelectedObjectCount2(-1);
            for(int i=1;i<=count;i++){
                var component=selection.GetSelectedObject6(i,-1) as IComponent2 ??
                    selection.GetSelectedObjectsComponent4(i,-1) as IComponent2;
                Require(component!=null,"请只选择零件或零件上的面、边。要选多个零件，请按住 Ctrl。");
                var model=ComponentPart(component);
                list.Add(new AssemblyItem(model.GetPathName(),component.ReferencedConfiguration));
            }
            var batch=new SelectedParts{Assembly=assembly,Source=assembly.GetPathName(),
                AssemblyConfig=assembly.ConfigurationManager.ActiveConfiguration.Name,Items=AssemblyBatch.Plan(list)};
            foreach(var item in batch.Items)CheckAssemblyOutput(item);
            if(Ask(AssemblyBatch.Summary(batch.Items)+"\r\n\r\n按零件文件和引用配置出图，同一配置的重复实例只出一份。"+
                "\r\n不包含仅在装配体中加工的特征。请核对清单，逐份确认基准和输出格式。"+
                "\r\n需要时会临时显示零件的引用配置，结束后恢复原配置。","开始出图")!=DialogResult.OK)return;
            NextSelectedPart(batch);
        }

        static void CheckAssemblyOutput(AssemblyItem item){
            string path=AssemblyBatch.Output(item);
            Require(!Directory.Exists(path) && !File.Exists(path),"以下输出位置已被占用，未覆盖。请先移走已有结果或重新选择零件。\r\n"+path);
        }
        static IModelDoc2 ComponentPart(IComponent2 component){
            Require(!component.IsSuppressed() && !component.IsVirtual,
                "请先解除压缩，并将虚拟零件保存为外部文件。");
            var model=component.GetModelDoc2() as IModelDoc2;
            Require(model!=null,"无法读取零件。请先将轻化组件设为完全解析。");
            Require(model is IPartDoc,"选到了子装配体。请展开它，再选择其中需要出图的零件。");
            Require(!model.GetSaveFlag() && File.Exists(model.GetPathName()) &&
                SamePath(model.GetPathName(),component.GetPathName()),"零件未保存或引用已变化。请先核对并保存零件。");
            return model;
        }
        IModelDoc2 ResolveSelectedPart(SelectedParts batch){
            var assembly=batch.Assembly;
            Require(ReferenceEquals(application.GetOpenDocumentByName(batch.Source),assembly) &&
                !assembly.GetSaveFlag() && SamePath(assembly.GetPathName(),batch.Source) &&
                batch.AssemblyConfig==assembly.ConfigurationManager.ActiveConfiguration.Name,
                "装配体已关闭、修改或切换配置。请回到装配体重新选择。");
            var item=batch.Current;
            var components=(object[])((IAssemblyDoc)assembly).GetComponents(false);
            var selected=components?.OfType<IComponent2>().FirstOrDefault(c=>
                !c.IsSuppressed() && SamePath(c.GetPathName(),item.Path) &&
                string.Equals(c.ReferencedConfiguration,item.Configuration,StringComparison.OrdinalIgnoreCase));
            Require(selected!=null,"装配体中的零件引用或配置已变化。请重新选择。");
            return ComponentPart(selected);
        }
        void ActivateBatchDocument(IModelDoc2 doc){
            if(ReferenceEquals(application.IActiveDoc2,doc))return;
            int err=0;
            application.ActivateDoc3(Path.GetFileName(doc.GetPathName()),false,2,ref err);
            Require(err==0 && ReferenceEquals(application.IActiveDoc2,doc),"无法安全切换文件，请检查是否打开了同名文档。");
        }
        void NextSelectedPart(SelectedParts batch){
            CheckAssemblyOutput(batch.Current);
            var model=ResolveSelectedPart(batch);
            batch.Part=model;
            batch.PreviousConfig=model.ConfigurationManager.ActiveConfiguration.Name;
            batch.Shown=!model.Visible;
            try{
                if(batch.Shown)model.Visible=true;
                ActivateBatchDocument(model);
                var target=batch.Current.Configuration;
                if(batch.PreviousConfig!=target)
                    Require(model.ShowConfiguration2(target),"无法显示装配体引用的零件配置。");
                Require(!model.GetSaveFlag() && model.ConfigurationManager.ActiveConfiguration.Name==target,
                    "零件配置不匹配或有未保存修改，已停止。");
                BeginPart(model,batch);
            }finally{
                if(pending==null)ReturnToAssembly(batch);
            }
        }
        void ValidateSelected(Draft d){
            var batch=d.Batch;
            if(batch==null)return;
            Require(ReferenceEquals(ResolveSelectedPart(batch),batch.Part) &&
                SamePath(batch.Part.GetPathName(),batch.Current.Path) &&
                batch.Part.ConfigurationManager.ActiveConfiguration.Name==batch.Current.Configuration &&
                d.Output==AssemblyBatch.Output(batch.Current),"零件或配置已变化，停止另存。");
        }
        void ReturnToAssembly(SelectedParts batch){
            var part=batch.Part;
            if(ReferenceEquals(application.GetOpenDocumentByName(batch.Current.Path),part)){
                var current=part.ConfigurationManager.ActiveConfiguration.Name;
                if(current!=batch.PreviousConfig){
                    Require(current==batch.Current.Configuration && !part.GetSaveFlag(),
                        "零件已改变。请手动核对并恢复配置「"+batch.PreviousConfig+"」。");
                    ActivateBatchDocument(part);
                    Require(part.ShowConfiguration2(batch.PreviousConfig) &&
                        part.ConfigurationManager.ActiveConfiguration.Name==batch.PreviousConfig,
                        "请手动恢复零件配置「"+batch.PreviousConfig+"」。");
                }
            }
            Require(ReferenceEquals(application.GetOpenDocumentByName(batch.Source),batch.Assembly),
                "原装配体已关闭，已停止后续出图。");
            ActivateBatchDocument(batch.Assembly);
            if(batch.Shown && ReferenceEquals(application.GetOpenDocumentByName(batch.Current.Path),part) &&
                !part.GetSaveFlag())part.Visible=false;
        }
        void ContinueSelected(SelectedParts batch){
            if(batch==null || ++batch.Index==batch.Items.Length)return;
            if(Ask("上一份已另存。\r\n"+batch.Progress+"\r\n停止后保留已保存的图纸。",
                "下一份","停止出图")==DialogResult.OK)NextSelectedPart(batch);
        }
    }
}
