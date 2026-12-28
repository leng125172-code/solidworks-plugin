using System;
using System.IO;
using System.Text;

namespace SWOffline.Layout {
    // Export beside the destination. Only the final directory rename makes
    // the pair visible under the engineer's output name.
    internal static class DraftPair {
        static void Vacant(string path){
            if(Directory.Exists(path) || File.Exists(path))
                throw new IOException("交付目标已存在，未覆盖。");
        }
        static bool Redirect(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;

        // A truncated export may have a nonzero length. These are structural
        // checks only; the drawing still needs content and print review.
        static void Check(string stage,string drawing,string pdf){
            if(Redirect(stage) || Directory.GetFileSystemEntries(stage).Length!=2 ||
                !File.Exists(drawing) || !File.Exists(pdf) || Redirect(drawing) || Redirect(pdf))
                throw new InvalidDataException("交付目录必须仅包含工程图和 PDF 两个普通文件。");
            if(new FileInfo(drawing).Length==0)throw new InvalidDataException("工程图为空，未交付。");
            using(var stream=File.OpenRead(pdf))
            using(var input=new BinaryReader(stream)){
                var head=Encoding.ASCII.GetString(input.ReadBytes(9));
                if(head.Length!=9 || !head.StartsWith("%PDF-",StringComparison.Ordinal) ||
                    !(head[5]=='1' && head[6]=='.' && head[7]>='0' && head[7]<='7' || head.Substring(5,3)=="2.0") ||
                    (head[8]!='\r' && head[8]!='\n'))
                    throw new InvalidDataException("PDF 文件头无效，未交付。");
                int length=(int)Math.Min(1024,stream.Length);
                stream.Seek(-length,SeekOrigin.End);
                var tail=Encoding.ASCII.GetString(input.ReadBytes(length)).TrimEnd(' ','\t','\r','\n','\f');
                if(!tail.EndsWith("\n%%EOF",StringComparison.Ordinal) && !tail.EndsWith("\r%%EOF",StringComparison.Ordinal))
                    throw new InvalidDataException("PDF 文件尾不完整，未交付。");
            }
        }

        static void Cleanup(string stage,string drawing,string pdf){
            // Never recursively remove an unexpected file, follow a redirect,
            // or replace the original export exception with a cleanup error.
            try{
                if(!Directory.Exists(stage) || Redirect(stage))return;
                foreach(var file in new[]{drawing,pdf})
                    if(File.Exists(file) && !Redirect(file))File.Delete(file);
                if(Directory.GetFileSystemEntries(stage).Length==0)Directory.Delete(stage,false);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }

        internal static void Publish(string output,Action<string> write,Action verify){
            if(write==null)throw new ArgumentNullException(nameof(write));
            if(verify==null)throw new ArgumentNullException(nameof(verify));
            if(string.IsNullOrWhiteSpace(output))throw new ArgumentException("缺少交付目录。",nameof(output));
            output=Path.GetFullPath(output);
            var parent=Path.GetDirectoryName(output);
            var leaf=Path.GetFileName(output);
            if(!Directory.Exists(parent) || string.IsNullOrWhiteSpace(leaf))
                throw new InvalidDataException("交付目录无效，请检查原件路径。");
            Vacant(output);
            var stage=Path.Combine(parent,"SWPair-"+Guid.NewGuid().ToString("N")+".tmp");
            var name=Path.Combine(stage,leaf);
            var drawing=name+".SLDDRW";
            var pdf=name+".pdf";
            Vacant(stage);
            Directory.CreateDirectory(stage);
            try{
                if(Redirect(stage))throw new InvalidDataException("暂存目录重定向，未交付。");
                write(name);
                Check(stage,drawing,pdf);
                verify();
                Check(stage,drawing,pdf);
                Vacant(output);
                Directory.Move(stage,output);
            }catch{
                Cleanup(stage,drawing,pdf);
                throw;
            }
        }
    }
}
