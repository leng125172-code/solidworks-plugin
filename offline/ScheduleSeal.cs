using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SWOffline.Layout {
    // Change detector only. The native geometry and current design still need validation.
    internal static class ScheduleSeal {
        internal static string Digest(string stamp){
            if(stamp==null)return null;
            if(stamp.Length==0)throw new InvalidDataException("H20 逐孔设计记录为空。");
            using(var sha=SHA256.Create())
                return "v1-"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(stamp))).Replace("-","");
        }
        internal static void Verify(string stored,string stamp){
            if(stored!=null && stored!=Digest(stamp))
                throw new InvalidDataException("H20 交付时的逐孔设计清单已缺失、变更或摘要异常。请核对引用配置和设计修订，重新出图。");
        }
    }
}
