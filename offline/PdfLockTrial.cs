using System;
using System.IO;
using System.Text.RegularExpressions;

namespace SWOffline {
    // Controller only. A fresh, exclusively owned file in the test stage
    // forces the real PDF exporter to encounter a sharing violation.
    internal sealed class PdfLockTrial : IDisposable {
        readonly string root,fixtures,folder;
        readonly FileSystemWatcher watch;
        readonly object gate=new object();
        FileStream target;
        string stage;
        bool stopped;

        static bool Plain(string dir)=>
            (File.GetAttributes(dir)&(FileAttributes.ReparsePoint|FileAttributes.Directory))==FileAttributes.Directory;
        bool Safe()=>Plain(root) && Plain(fixtures) && Plain(folder);
        public PdfLockTrial(string root,string folder,string id){
            this.root=root;
            fixtures=Path.Combine(root,"fixtures");
            this.folder=folder;
            if(!Regex.IsMatch(id,@"\A[a-f0-9]{32}\z") || folder!=Path.Combine(fixtures,id) ||
                !Safe() || Directory.GetDirectories(folder).Length!=0)throw new InvalidDataException("PDF fixture directory");
            watch=new FileSystemWatcher(folder,"SWPair-*.tmp"){NotifyFilter=NotifyFilters.DirectoryName};
            watch.Created+=Created;
            watch.EnableRaisingEvents=true;
        }
        void Created(object sender,FileSystemEventArgs e){
            lock(gate){
                if(stopped || stage!=null || !Regex.IsMatch(e.Name,@"\ASWPair-[a-f0-9]{32}\.tmp\z") ||
                    e.FullPath!=Path.Combine(folder,e.Name))return;
                // Never call SOLIDWORKS, touch a pre-existing file, or remove
                // a non-empty directory on this worker thread.
                try{
                    if(!Safe() || !Plain(e.FullPath))return;
                    stage=e.FullPath;
                    target=new FileStream(Path.Combine(stage,"demo-复核.pdf"),FileMode.CreateNew,
                        FileAccess.ReadWrite,FileShare.None,4096,FileOptions.DeleteOnClose);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        public bool ReleaseAfterError(){
            lock(gate){
                stopped=true;
                if(target==null)return false;
                target.Dispose();
                target=null;
                if(!Safe() || !Plain(stage) || Directory.GetFileSystemEntries(stage).Length!=0)return false;
                Directory.Delete(stage,false);
                return !Directory.Exists(stage);
            }
        }
        public void Dispose(){
            lock(gate){
                stopped=true;
                target?.Dispose();
            }
            watch.Dispose();
        }
    }
}
