using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class AssemblyBatchCases {
    internal static void Run(Action<bool,string> assert){
        const string file=@"D:\图纸\支架.02.SLDPRT";
        var plate=new AssemblyItem(file,"默认");
        void Reject(Action action){
            try{action();}
            catch(InvalidDataException){assert(true,"invalid assembly selection refused");return;}
            throw new Exception("unsafe assembly selection accepted");
        }
        Reject(()=>AssemblyBatch.Plan(null));
        Reject(()=>AssemblyBatch.Plan(Array.Empty<AssemblyItem>()));
        Reject(()=>AssemblyBatch.Plan(new[]{plate,null}));
        Reject(()=>AssemblyBatch.Summary(Array.Empty<AssemblyItem>()));
        Reject(()=>AssemblyBatch.Output(null));
        foreach(string bad in new[]{null,""," ","plate.SLDPRT",@"..\plate.SLDPRT",@"\plate.SLDPRT",
            @"D:plate.SLDPRT",@"D:\图纸\.SLDPRT",@"D:\图纸\清单.SLDASM",@"D:\图纸\a.SLDPRT.bak",
            @"D:\图纸\a.SLDDRW",@"D:\图纸\..\..\a.SLDPRT",@"\\host\share\..\a.SLDPRT",
            @"\\host\share.SLDPRT",@"\\.\GLOBALROOT\share\板.SLDPRT",@"\\host\\share\a.SLDPRT",
            @"D:\图纸\..\a:b.SLDPRT","D:\\bad\nfile.SLDPRT"}){
            var badPart=new AssemblyItem(bad,"默认");
            Reject(()=>AssemblyBatch.Plan(new[]{plate,badPart}));
            Reject(()=>AssemblyBatch.Output(badPart));
        }
        foreach(string blank in new[]{null,"","  ","\t"}){
            var missing=new AssemblyItem(file,blank);
            Reject(()=>AssemblyBatch.Plan(new[]{plate,missing}));
            Reject(()=>AssemblyBatch.Output(missing));
        }
        var one=AssemblyBatch.Plan(new[]{plate});
        assert(one.Length==1 && one[0].Path==file && one[0].Configuration=="默认" &&
            AssemblyBatch.Output(one[0])==@"D:\图纸\支架.02-默认-复核","single part keeps its directory and original spelling");
        var plan=AssemblyBatch.Plan(new[]{plate,
            new AssemblyItem("d:/图纸/子目录/../支架.02.sldprt","默认"),
            new AssemblyItem(@"D:\图纸\.\支架.02.SLDPRT","Left"),
            new AssemblyItem(@"D:\图纸\支架.02.SldPrt","LEFT"),
            new AssemblyItem(@"D:\副本\支架.02.SLDPRT","默认"),
            new AssemblyItem(@"\\server\share\件号\子件.sldprt","装配 1"),
            new AssemblyItem("//SERVER/Share/件号/子件.SLDPRT","装配 1")});
        assert(plan.Select(i=>i.Configuration).SequenceEqual(new[]{"默认","Left","默认","装配 1"}) &&
            plan[1].Path==file && plan[2].Path==@"D:\副本\支架.02.SLDPRT","path and configuration deduplication in selection order");
        assert(AssemblyBatch.Output(plan[3])==@"\\server\share\件号\子件-装配 1-复核","UNC path stays on its original share");
        var summary=AssemblyBatch.Summary(plan);
        assert(summary.Contains("逐份复核") && summary.Contains("4 份") &&
            summary.Contains(file) && summary.Contains(plan[2].Path) && summary.IndexOf("默认",StringComparison.Ordinal)<
            summary.IndexOf("Left",StringComparison.Ordinal) && summary.Contains("子件.sldprt") &&
            summary.Contains("装配 1") && summary.Count(c=>c=='\n')==plan.Length,"one visible row per configuration");
        var configs=new[]{"右/板","右:板","右~002F板","右_板","右?板",@"右\板","右*板","右|板","右<板",
            "右>板","右\"板","外形.2","../..","..\\..\\","..",@".\..\C:\temp","A\u0001B","A\r\nB"};
        var paths=configs.Select(c=>AssemblyBatch.Output(new AssemblyItem(file,c))).ToArray();
        assert(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()==paths.Length,"unsafe configuration names cannot collide");
        assert(AssemblyBatch.Output(new AssemblyItem(@"C:\A-B.SLDPRT","C"))!=
            AssemblyBatch.Output(new AssemblyItem(@"C:\A.SLDPRT","B-C")),"file and configuration separator is unambiguous");
        const string prefix=@"D:\图纸\支架.02-";
        foreach(var path in paths){
            var leaf=path.Substring(prefix.Length);
            assert(path.StartsWith(prefix,StringComparison.Ordinal) && leaf.EndsWith("-复核",StringComparison.Ordinal) &&
                !leaf.Contains("..") && leaf.All(c=>!char.IsControl(c) && "<>:\"/\\|?*".IndexOf(c)<0),
                "configuration stays inside a safe sibling name");
        }
        if(Path.DirectorySeparatorChar=='/'){
            var item=new AssemblyItem("/tmp/子目录/../板.SLDPRT","正面");
            assert(AssemblyBatch.Output(item)=="/tmp/板-正面-复核","absolute local paths are normalized without opening files");
        }
    }
}
