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
        public System.Collections.Generic.Dictionary<string,string> Trial(string drawing,string format,double width,double height,bool dense) => new DrawingTrial(app).Run(drawing,format,width,height,dense);
        public int GetProcessID() => app.GetProcessID();
        public string RevisionNumber() => app.RevisionNumber();
        public int GetDocumentCount() => app.GetDocumentCount();
        public int LoadAddIn(string dll) => app.LoadAddIn(dll);
        public int UnloadAddIn(string dll) => app.UnloadAddIn(dll);
        public void ExitApp() {
            if (app.GetDocumentCount() == 0) app.ExitApp();
        }
        public void Dispose() {
            if (app != null) Marshal.FinalReleaseComObject(app);
            app = null;
        }
    }
}
