using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swpublished;

[assembly: ComVisible(false)]
namespace SWOffline {
    [ComVisible(true), Guid("AE316C42-861B-409F-9284-C16D6321A673"),
     ProgId("SWOffline.Probe"), ClassInterface(ClassInterfaceType.AutoDispatch)]
    public sealed partial class Probe : ISwAddin {
        private static void Mark(string name, string value) {
            var folder = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),"SWOffline");
            File.WriteAllText(Path.Combine(folder,name+".txt"),Process.GetCurrentProcess().Id+" "+value);
        }
        public bool ConnectToSW(object app, int cookie) {
            string stage="cast";
            try {
                Mark("entry","entered");
                var sw=(ISldWorks)app;
                stage="revision";
                var rev=sw.RevisionNumber();
                stage="callback";
                if (!rev.StartsWith("29.5.1", StringComparison.Ordinal) ||
                    !sw.SetAddinCallbackInfo2(0,this,cookie)) { Mark("entry","rejected"); return false; }
                stage="menu";
                RegisterReview(sw,cookie);
                Mark("connected",rev);
                return true;
            } catch (Exception ex) { RemoveReview(); Mark("entry",stage+" "+ex.HResult.ToString()); return false; }
        }
        public bool DisconnectFromSW() {
            try {
                bool hadDraft=pending!=null;
                if(!RemoveReview() || pending!=null || manager!=null || application!=null)return false;
                if(hadDraft && Guid.TryParseExact(System.Environment.GetEnvironmentVariable("SWPLATE_TEST_PROFILE"),"N",out _))Mark("draft-detached","OK");
                Mark("disconnected","OK");
                return true;
            }
            catch { return false; }
        }
    }
}
