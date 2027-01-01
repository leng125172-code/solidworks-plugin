using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SWOffline.Layout {
    [Flags]
    internal enum DrawingFormats {
        None=0, SolidWorks=1, Pdf=2, Dwg=4, Dxf=8, Default=SolidWorks|Pdf
    }

    // Export beside the destination. Only the final directory rename makes
    // the selected files visible under the engineer's output name.
    internal static class DraftPair {
        // Only fixed product step names and the numeric error reach the dialog.
        // Do not expose paths or exception text from COM or the file system.
        internal static void Step(string step,Action action){
            try{action();}
            catch(InvalidDataException){throw;}
            catch(Exception ex){
                throw new InvalidDataException($"G96 {step}失败（0x{ex.HResult:X8}）。请检查临时图和输出目录。",ex);
            }
        }
        static void Vacant(string path){
            if(Directory.Exists(path) || File.Exists(path))
                throw new IOException("交付目标已存在，未覆盖。");
        }
        static bool Redirect(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;

        static void CheckPdf(string path){
            using(var stream=File.OpenRead(path))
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

        static readonly HashSet<string> DwgVersions=new HashSet<string>(StringComparer.Ordinal){
            "AC1006","AC1009","AC1012","AC1014","AC1015","AC1018","AC1021","AC1024","AC1027","AC1032"
        };
        static void CheckDwg(string path){
            using(var stream=File.OpenRead(path))
            using(var input=new BinaryReader(stream)){
                var version=Encoding.ASCII.GetString(input.ReadBytes(6));
                if(stream.Length<=6 || !DwgVersions.Contains(version))
                    throw new InvalidDataException("DWG 文件头无效，未交付。");
            }
        }

        // ASCII DXF stores alternating group-code and value lines. A comment
        // (999) is not a section or end marker, even if its value says EOF.
        static bool TextDxf(Stream stream){
            using(var reader=new StreamReader(stream,Encoding.UTF8)){
                bool inside=false,sectionName=false,closed=false;
                string line;
                while((line=reader.ReadLine())!=null){
                    var value=reader.ReadLine()?.Trim();
                    if(value==null || !int.TryParse(line,out int code))return false;
                    if(code==999)continue;
                    if(sectionName){
                        if(code!=2 || value.Length==0)return false;
                        sectionName=false;
                    }else if(code==0 && value=="SECTION"){
                        if(inside)return false;
                        inside=true;
                        sectionName=true;
                    }else if(code==0 && value=="ENDSEC" && inside){
                        inside=false;
                        closed=true;
                    }else if(code==0 && value=="EOF"){
                        if(!closed || inside)return false;
                        while((line=reader.ReadLine())!=null)if(line.Trim().Length>0)return false;
                        return true;
                    }else if(!inside)return false;
                }
                return false;
            }
        }

        static void CheckDxf(string path){
            using(var stream=File.OpenRead(path))
            using(var input=new BinaryReader(stream)){
                const string sentinel="AutoCAD Binary DXF\r\n\u001a\0";
                if(Encoding.ASCII.GetString(input.ReadBytes(sentinel.Length))==sentinel){
                    // Release 13 widened binary group codes from one byte to two.
                    var head=Encoding.ASCII.GetString(input.ReadBytes(64));
                    var zero=head.StartsWith("\0\0",StringComparison.Ordinal)?"\0\0":"\0";
                    var start=zero+"SECTION\0"+(zero.Length==2?"\u0002\0":"\u0002");
                    var end=zero+"ENDSEC\0"+zero+"EOF\0";
                    if(head.StartsWith(start,StringComparison.Ordinal) && head.IndexOf('\0',start.Length)>start.Length &&
                        stream.Length>sentinel.Length+start.Length+end.Length+1){
                        stream.Seek(-end.Length,SeekOrigin.End);
                        if(Encoding.ASCII.GetString(input.ReadBytes(end.Length))==end)return;
                    }
                }else{
                    stream.Position=0;
                    if(TextDxf(stream))return;
                }
                throw new InvalidDataException("DXF 文件格式不符或内容不完整，未交付。");
            }
        }

        // Structural checks only. The drawing still needs content and print review.
        static void Check(string stage,List<string> files){
            if(Redirect(stage) || Directory.GetFileSystemEntries(stage).Length!=files.Count ||
                files.Exists(file=>!File.Exists(file) || Redirect(file)))
                throw new InvalidDataException("交付文件与勾选的格式不一致，请检查导出结果。");
            foreach(var file in files){
                switch(Path.GetExtension(file)){
                    case ".SLDDRW":
                        if(new FileInfo(file).Length==0)throw new InvalidDataException("工程图为空，未交付。");
                        break;
                    case ".pdf":CheckPdf(file);break;
                    case ".dwg":CheckDwg(file);break;
                    case ".dxf":CheckDxf(file);break;
                }
            }
        }

        static void Cleanup(string stage,List<string> files){
            // Never recursively remove an unexpected file, follow a redirect,
            // or replace the original export exception with a cleanup error.
            try{
                if(!Directory.Exists(stage) || Redirect(stage))return;
                foreach(var file in files)
                    if(File.Exists(file) && !Redirect(file))File.Delete(file);
                if(Directory.GetFileSystemEntries(stage).Length==0)Directory.Delete(stage,false);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }

        internal static void Publish(string output,Action<string> write,Action verify)=>
            Publish(output,DrawingFormats.Default,write,verify);

        internal static void Publish(string output,DrawingFormats formats,Action<string> write,Action verify){
            const DrawingFormats all=DrawingFormats.Default|DrawingFormats.Dwg|DrawingFormats.Dxf;
            if(formats==DrawingFormats.None || (formats&~all)!=0)
                throw new ArgumentOutOfRangeException(nameof(formats),"请至少选择一种有效的交付格式。");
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
            var files=new List<string>(4);
            if((formats&DrawingFormats.SolidWorks)!=0)files.Add(name+".SLDDRW");
            if((formats&DrawingFormats.Pdf)!=0)files.Add(name+".pdf");
            if((formats&DrawingFormats.Dwg)!=0)files.Add(name+".dwg");
            if((formats&DrawingFormats.Dxf)!=0)files.Add(name+".dxf");
            Vacant(stage);
            Directory.CreateDirectory(stage);
            try{
                if(Redirect(stage))throw new InvalidDataException("暂存目录重定向，未交付。");
                write(name);
                Check(stage,files);
                verify();
                Check(stage,files);
                Vacant(output);
                Directory.Move(stage,output);
            }catch{
                Cleanup(stage,files);
                throw;
            }
        }
    }
}
