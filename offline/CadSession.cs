using System;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;

namespace SWOffline {
    // Keep the RCW inside C# so PowerShell never needs IDispatch type information.
    [ComVisible(false)]
    public sealed class CadSession : IDisposable {
        private ISldWorks app;
        public CadSession(int expectedPid) {
            app = (ISldWorks)Marshal.GetActiveObject("SldWorks.Application.29");
            if (app.GetProcessID() != expectedPid)
                throw new InvalidOperationException("Unexpected CAD instance");
        }
        public System.Collections.Generic.Dictionary<string,string> Trial(string drawing,string format,double width,double height,string mode) => new DrawingTrial(app).Run(drawing,format,width,height,mode);
        public int GetProcessID() => app.GetProcessID();
        public string RevisionNumber() => app.RevisionNumber();
        public int GetDocumentCount() => app.GetDocumentCount();
        public int LoadAddIn(string dll) => app.LoadAddIn(dll);
        public int UnloadAddIn(string dll) => app.UnloadAddIn(dll);
        // Test controller only. Drop unreachable document proxies while
        // the CAD server still runs. Never force a collection inside the add-in.
        public void DrainClient() => DrainController();
        internal static void DrainController() {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        public void Dispose() {
            if (app != null) Marshal.FinalReleaseComObject(app);
            app = null;
        }
    }
}
