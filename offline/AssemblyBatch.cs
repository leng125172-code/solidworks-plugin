using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SWOffline.Layout {
    internal sealed class AssemblyItem {
        internal readonly string Path,Configuration;
        internal AssemblyItem(string path,string configuration){
            Path=path;
            Configuration=configuration;
        }
    }

    // Plan from the selected component paths and referenced configurations.
    // Do not load a model or try to resolve a relative name against the host.
    internal static class AssemblyBatch {
        const string Extension=".SLDPRT";
        static readonly StringComparer IgnoreCase=StringComparer.OrdinalIgnoreCase;
        static bool Unsafe(char c)=>char.IsControl(c) || "<>:\"/\\|?*\u2028\u2029".IndexOf(c)>=0;
        static string Leaf(string path)=>path.Substring(Math.Max(path.LastIndexOf('/'),path.LastIndexOf('\\'))+1);

        static string PartPath(string path){
            if(string.IsNullOrWhiteSpace(path))
                throw new InvalidDataException("所选零件没有文件路径。请先保存零件。");
            var p=path.Replace('\\','/');
            bool drive=p.Length>=3 && p[1]==':' && p[2]=='/' &&
                (p[0]>='A' && p[0]<='Z' || p[0]>='a' && p[0]<='z');
            bool unc=p.StartsWith("//",StringComparison.Ordinal);
            // A rooted Windows path without a drive is still drive-relative.
            bool local=Path.DirectorySeparatorChar=='/' && path[0]=='/' && !unc;
            if(!drive && !unc && !local)
                throw new InvalidDataException("请选择有完整路径的零件文件。");
            var prefix=drive?p.Substring(0,3):unc?"//":"/";
            var parts=new List<string>();
            int anchor=unc?2:0;
            if(!p.EndsWith(Extension,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("只能选择零件文件（.SLDPRT）。");
            foreach(var part in p.Substring(prefix.Length).Split('/')){
                if(parts.Count<anchor && (part.Length==0 || part=="."))
                    throw new InvalidDataException("请确认共享文件夹的服务器名和共享名。");
                if(part.Length==0 || part==".")continue;
                if(part==".."){
                    if(parts.Count<=anchor)throw new InvalidDataException("零件路径超出根目录。");
                    parts.RemoveAt(parts.Count-1);
                    continue;
                }
                if(part.EndsWith(".",StringComparison.Ordinal) || part.EndsWith(" ",StringComparison.Ordinal))
                    throw new InvalidDataException("零件路径中的名称不能以空格或点结尾。");
                foreach(char c in part)if(Unsafe(c))
                    throw new InvalidDataException("零件路径含无效字符。");
                parts.Add(part);
            }
            var full=prefix+string.Join("/",parts);
            var leaf=Leaf(full);
            if(parts.Count<=anchor || string.IsNullOrWhiteSpace(leaf.Substring(0,leaf.Length-Extension.Length)))
                throw new InvalidDataException("零件文件名不完整。");
            return local?full:full.Replace('/','\\');
        }

        static AssemblyItem Normalize(AssemblyItem item){
            if(item==null)throw new InvalidDataException("无法读取所选零件。请重新选择。");
            var path=PartPath(item.Path);
            if(string.IsNullOrWhiteSpace(item.Configuration))
                throw new InvalidDataException("零件缺少引用配置，请在装配体中确认。");
            return new AssemblyItem(path,item.Configuration);
        }

        internal static AssemblyItem[] Plan(IEnumerable<AssemblyItem> items){
            var result=new List<AssemblyItem>();
            var seen=new Dictionary<string,HashSet<string>>(IgnoreCase);
            if(items!=null)foreach(var selected in items){
                var item=Normalize(selected);
                if(!seen.TryGetValue(item.Path,out var configs)){
                    configs=new HashSet<string>(IgnoreCase);
                    seen.Add(item.Path,configs);
                }
                if(configs.Add(item.Configuration))result.Add(item);
            }
            if(result.Count==0)throw new InvalidDataException("请在装配体中至少选择一个零件。");
            return result.ToArray();
        }

        // Escape the field separator and escape character too. A/B, A:B and
        // literal A~002FB must never collapse into the same directory.
        static string SafeConfiguration(string configuration){
            var name=new StringBuilder();
            for(int i=0;i<configuration.Length;i++){
                char c=configuration[i];
                bool last=i==configuration.Length-1;
                if(Unsafe(c) || c=='~' || c=='-' || (c==' ' && last) ||
                    (c=='.' && (i==0 || last || configuration[i-1]=='.' || configuration[i+1]=='.')))
                    name.Append('~').Append(((int)c).ToString("X4"));
                else name.Append(c);
            }
            return name.ToString();
        }

        internal static string Output(AssemblyItem item){
            var part=Normalize(item);
            return part.Path.Substring(0,part.Path.Length-Extension.Length)+"-"+SafeConfiguration(part.Configuration)+"-复核";
        }

        internal static string Summary(AssemblyItem[] items){
            var parts=Plan(items);
            var sources=new Dictionary<string,string>(IgnoreCase);
            foreach(var part in parts){
                var file=Leaf(part.Path);
                if(sources.TryGetValue(file,out var prior) && !IgnoreCase.Equals(prior,part.Path))
                    sources[file]=null; // same file name in different directories
                else sources[file]=part.Path;
            }
            var text=new StringBuilder();
            text.Append("共 ").Append(parts.Length).Append(" 份工程图，请逐份复核。");
            for(int i=0;i<parts.Length;i++){
                var part=parts[i];
                var file=Leaf(part.Path);
                text.AppendLine().Append(i+1).Append(". ").Append(sources[file]==null?part.Path:file)
                    .Append("　配置「");
                foreach(char c in part.Configuration)
                    text.Append(char.IsControl(c) || c=='\u2028' || c=='\u2029'?' ':c);
                text.Append('」');
            }
            return text.ToString();
        }
    }
}
