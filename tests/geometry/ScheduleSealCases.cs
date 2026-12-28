using System;
using System.IO;
using System.Linq;
using SWOffline.Layout;

internal static class ScheduleSealCases {
    internal static void Run(Action<bool,string> assert){
        // Same stock and axes throughout. A semantic edit can leave all geometry unchanged.
        var lines=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"X15.properties"));
        string Stamp(string[] rows)=>string.Join("\n",rows.OrderBy(s=>s.Split('=')[0],StringComparer.Ordinal));
        var stamp=Stamp(lines);
        var stored=ScheduleSeal.Digest(stamp);
        assert(ScheduleSeal.Digest(null)==null,"legacy unscheduled drawing");
        assert(stored!=null && stored.Length==67 && stored.StartsWith("v1-",StringComparison.Ordinal) &&
            stored.Skip(3).All(c=>"0123456789ABCDEF".Contains(c)),"versioned uppercase schedule digest");
        ScheduleSeal.Verify(null,null);
        ScheduleSeal.Verify(null,stamp);
        ScheduleSeal.Verify(stored,Stamp(lines.Reverse().ToArray()));
        void Reject(string seal,string current,string reason){
            try{ScheduleSeal.Verify(seal,current);}
            catch(InvalidDataException e){
                assert(e.Message.StartsWith("H20",StringComparison.Ordinal),reason+" diagnostic");
                return;
            }
            throw new Exception("accepted invalid schedule: "+reason);
        }
        Reject(stored,null,"entire design schedule removed");
        Reject(stored,Stamp(lines.Where(s=>!s.StartsWith("SWP_Hole_2=")).ToArray()),"thread record removed");
        Reject(stored,stamp.Replace("|H7|","|H8|"),"pin fit changed");
        Reject(stored,stamp.Replace("|6H|","|5H|"),"thread tolerance changed");
        Reject(stored,stamp.Replace("|R1|","|R2|"),"design revision changed");
        Reject(stored,stamp.Replace("|Plate|","|PlateB|"),"configuration changed");
        Reject(stored,stamp.Replace("|D2|","|D7|"),"design source changed");
        Reject("",stamp,"empty drawing property");
        Reject("v2-"+stored.Substring(3),stamp,"unsupported seal version");
        Reject(stored.Substring(0,66),stamp,"truncated seal");
        Reject(stored+"0",stamp,"extra digest data");
    }
}
