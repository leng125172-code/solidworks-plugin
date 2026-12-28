using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class DraftPairCases {
    internal static void Run(Action<bool,string> assert){
        string root=Path.Combine(Path.GetTempPath(),"SWPairCases-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string output=Path.Combine(root,"示例板-复核");
        const string valid="%PDF-1.7\r\n1 0 obj\nendobj\n%%EOF\r\n";
        void Write(string name){
            File.WriteAllText(name+".SLDDRW","drawing");
            File.WriteAllText(name+".pdf",valid);
        }
        void Reject(Action<string> writer,Action verify){
            try{DraftPair.Publish(output,writer,verify);}
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is OperationCanceledException){return;}
            throw new Exception("unsafe draft published");
        }
        void Empty()=>assert(!Directory.EnumerateFileSystemEntries(root).Any(),"no output or partial staging directory");
        try{
            int reviewed=0;
            void Review(){reviewed++;}
            Reject(name=>File.WriteAllText(name+".SLDDRW","partial"),Review);
            Empty();
            Reject(name=>{Write(name);File.WriteAllText(name+".SLDDRW","");},Review);
            Empty();
            foreach(var text in new[]{"","not a PDF\n%%EOF","%PDF-1.7\ntruncated",valid+"garbage","%PDF-1.X\n%%EOF"}){
                Reject(name=>{Write(name);File.WriteAllText(name+".pdf",text);},Review);
                Empty();
            }
            Reject(name=>{Write(name);throw new IOException("export failed");},Review);
            Empty();
            assert(reviewed==0,"bad exports never reach final verification");
            Reject(Write,()=>{Review();throw new OperationCanceledException();});
            Empty();
            assert(reviewed==1,"failed review stops publication");
            string pending=null;
            Reject(name=>{Write(name);pending=name;},()=>File.WriteAllText(pending+".pdf",""));
            Empty();
            Reject(Write,()=>Directory.CreateDirectory(output));
            assert(Directory.Exists(output) && !Directory.EnumerateFileSystemEntries(output).Any(),"destination created during review preserved");
            Directory.Delete(output);
            File.WriteAllText(output,"original");
            Reject(name=>{throw new Exception("existing file reached writer");},Review);
            assert(File.ReadAllText(output)=="original","file collision protected");
            File.Delete(output);
            string extra=null;
            Reject(name=>{
                Write(name);
                extra=Path.Combine(Path.GetDirectoryName(name),"keep.txt");
                File.WriteAllText(extra,"keep");
            },Review);
            assert(File.ReadAllText(extra)=="keep" && Directory.GetFileSystemEntries(Path.GetDirectoryName(extra)).Length==1,
                "unexpected file retained out of published directory");
            File.Delete(extra);
            Directory.Delete(Path.GetDirectoryName(extra));
            DraftPair.Publish(output,Write,()=>{
                assert(!Directory.Exists(output),"not exposed before review");
                Review();
            });
            var path=Path.Combine(output,Path.GetFileName(output));
            assert(reviewed==2 && File.ReadAllText(path+".SLDDRW")=="drawing" && File.ReadAllText(path+".pdf")==valid &&
                Directory.GetFileSystemEntries(output).Length==2 && Directory.GetFileSystemEntries(root).Length==1,
                "verified draft and PDF appear together");
            Reject(name=>{throw new Exception("existing directory reached writer");},Review);
            assert(File.ReadAllText(path+".pdf")==valid,"second export cannot replace a pair");
        }finally{Directory.Delete(root,true);}
    }
}
