using System;
using System.IO;
using System.Linq;
using System.Text;
using SWOffline.Layout;

internal static class DraftPairCases {
    internal static void Run(Action<bool,string> assert){
        try{
            DraftPair.Step("暂存和发布文件",()=>DraftPair.Step("导出PDF",()=>throw new IOException("secret path")));
            assert(false,"lost delivery exception");
        }catch(InvalidDataException ex){
            assert(ex.Message.StartsWith("G96 导出PDF失败（0x") && !ex.Message.Contains("secret path") &&
                ex.InnerException is IOException,"preserve failing step and redact paths");
            assert(SWOffline.SaveIssueTrial.Classify(ex.Message)=="G96/导出PDF/"+ex.InnerException.HResult.ToString("X8") &&
                SWOffline.SaveIssueTrial.Classify(ex.Message+" extra")==null &&
                SWOffline.SaveIssueTrial.Classify(ex.Message.Replace("导出PDF","unknown"))==null,"restricted stage receipt");
        }
        var reason=new InvalidDataException("G72");
        try{DraftPair.Step("复核导出结果",()=>throw reason);assert(false,"lost blocker");}
        catch(InvalidDataException ex){assert(ReferenceEquals(reason,ex),"retain known blocking reason");}
        string root=Path.Combine(Path.GetTempPath(),"SWPairCases-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string output=Path.Combine(root,"示例板-复核");
        const string valid="%PDF-1.7\r\n1 0 obj\nendobj\n%%EOF\r\n";
        const string ascii="999\r\nDWG export\r\n  0\r\nSECTION\r\n  2\r\nENTITIES\r\n  0\r\nLINE\r\n  0\r\nENDSEC\r\n  0\r\nEOF\r\n";
        const string binary="AutoCAD Binary DXF\r\n\u001a\0";
        void Write(string name){
            File.WriteAllText(name+".SLDDRW","drawing");
            File.WriteAllText(name+".pdf",valid);
        }
        void Reject(Action<string> writer,Action verify){
            try{DraftPair.Publish(output,writer,verify);}
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is OperationCanceledException){return;}
            throw new Exception("unsafe draft published");
        }
        void Refuse(DrawingFormats formats,Action<string> writer,Action verify){
            try{DraftPair.Publish(output,formats,writer,verify);}
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is OperationCanceledException){return;}
            throw new Exception("invalid format set published");
        }
        void Empty()=>assert(!Directory.EnumerateFileSystemEntries(root).Any(),"no output or partial staging directory");
        try{
            foreach(var mask in new[]{0,16,17,-1}){
                bool blocked=false;
                try{DraftPair.Publish(output,(DrawingFormats)mask,_=>throw new Exception("invalid choice reached export"),
                    ()=>throw new Exception("invalid choice reached review"));}
                catch(ArgumentOutOfRangeException){blocked=true;}
                assert(blocked,"empty or unknown format selection");
                Empty();
            }
            var extensions=new[]{".SLDDRW",".pdf",".dwg",".dxf"};
            var content=new[]{"drawing",valid,"AC1032\0payload",ascii};
            for(int mask=1;mask<=15;mask++){
                var formats=(DrawingFormats)mask;
                var selected=Enumerable.Range(0,4).Where(i=>(mask&(1<<i))!=0).ToArray();
                void Export(string stem){
                    foreach(var i in selected)File.WriteAllText(stem+extensions[i],content[i]);
                }
                int reviews=0;
                DraftPair.Publish(output,formats,Export,()=>{
                    assert(!Directory.Exists(output),"no partial publication for "+formats);
                    reviews++;
                });
                var stem=Path.Combine(output,Path.GetFileName(output));
                assert(reviews==1 && Directory.GetFileSystemEntries(output).Length==selected.Length &&
                    selected.All(i=>File.ReadAllText(stem+extensions[i])==content[i]),"exact format selection "+formats);
                Refuse(formats,_=>throw new Exception("overwrote destination"),()=>{});
                Directory.Delete(output,true);
                Empty();
                string temp=null;
                Refuse(formats,name=>{Export(name);temp=name;},()=>File.Delete(temp+extensions[selected.Last()]));
                Empty();
            }
            void NoReview()=>throw new Exception("invalid format reached verification");
            foreach(var bad in new[]{"","AC1032","AC1099invalid","AC10xxinvalid",ascii,valid}){
                Refuse(DrawingFormats.Dwg,name=>File.WriteAllText(name+".dwg",bad),NoReview);
                Empty();
            }
            foreach(var group in new[]{"\0","\0\0"}){
                var bytes=Encoding.ASCII.GetBytes(binary+group+"SECTION\0"+(group.Length==1?"\u0002":"\u0002\0")+
                    "ENTITIES\0"+group+"ENDSEC\0"+group+"EOF\0");
                DraftPair.Publish(output,DrawingFormats.Dxf,name=>File.WriteAllBytes(name+".dxf",bytes),()=>{});
                assert(File.ReadAllBytes(Path.Combine(output,Path.GetFileName(output)+".dxf")).SequenceEqual(bytes),
                    "binary DXF with group-code width "+group.Length);
                Directory.Delete(output,true);
                Refuse(DrawingFormats.Dxf,name=>File.WriteAllBytes(name+".dxf",bytes.Take(bytes.Length-1).ToArray()),NoReview);
                Empty();
            }
            foreach(var bad in new[]{"",valid,binary,binary+"invalid",ascii+"garbage",ascii.Replace("ENDSEC","LINE"),
                ascii.Replace("EOF",""),ascii.Replace("SECTION","LINE"),ascii.Replace("ENTITIES",""),
                "0\nEOF\n","999\nSECTION\n0\nENDSEC\n0\nEOF\n"}){
                Refuse(DrawingFormats.Dxf,name=>File.WriteAllText(name+".dxf",bad),NoReview);
                Empty();
            }
            Refuse(DrawingFormats.Dwg|DrawingFormats.Dxf,name=>File.WriteAllText(name+".dwg",content[2]),NoReview);
            Empty();
            // An unselected export must not appear as a successful delivery.
            string unexpected=null;
            Refuse(DrawingFormats.Dxf,name=>{
                File.WriteAllText(name+".dxf",ascii);
                unexpected=name+".dwg";
                File.WriteAllText(unexpected,"keep");
            },NoReview);
            assert(!Directory.Exists(output) && File.ReadAllText(unexpected)=="keep","preserve unexpected file in staging");
            File.Delete(unexpected);
            Directory.Delete(Path.GetDirectoryName(unexpected));
            Empty();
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
