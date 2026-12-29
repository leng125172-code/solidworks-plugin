# Match known error report captions only. Do not enumerate titles or read dialog contents.
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
public static class ExitMonitor {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls,string caption);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int owner);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
    public static volatile bool Seen;
    static Timer timer;
    public static void Check() {
        if (FindWindow(null,"SOLIDWORKS \u9519\u8bef\u62a5\u544a")!=IntPtr.Zero ||
            FindWindow(null,"SOLIDWORKS Error Report")!=IntPtr.Zero ||
            FindWindow(null,"SOLIDWORKS Error Reporting")!=IntPtr.Zero) Seen=true;
    }
    public static void Start() {
        Check();
        timer=new Timer(delegate(object unused){Check();},null,0,200);
    }
    public static void Stop() { timer.Dispose(); Check(); }
    delegate bool Callback(IntPtr h,IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback cb,IntPtr arg);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
    public static IntPtr Frame(int pid) {
        IntPtr target=IntPtr.Zero;
        int count=0;
        EnumWindows(delegate(IntPtr h,IntPtr arg) {
            if(Ready(h,pid) && GetWindow(h,4)==IntPtr.Zero) { count++; target=h; }
            return true;
        },IntPtr.Zero);
        return count==1 ? target : IntPtr.Zero;
    }
    [StructLayout(LayoutKind.Sequential)] struct InputInfo { public uint size, tick; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputInfo info);
    public static uint LastInput() {
        var info=new InputInfo {size=(uint)Marshal.SizeOf(typeof(InputInfo))};
        if(!GetLastInputInfo(ref info)) throw new InvalidOperationException("Input state unavailable");
        return info.tick;
    }
    // A separate empty-session control. Never fall back to another close method.
    public static bool CloseSystemMenu(int pid,uint inputAtLaunch) {
        IntPtr h=Frame(pid);
        return !Seen && Ready(h,pid) && LastInput()==inputAtLaunch &&
            PostMessage(h,0x0112,new IntPtr(0xF060),IntPtr.Zero);
    }
    public static bool CloseDedicatedFrame(int pid) {
        IntPtr h=Frame(pid);
        return !Seen && Ready(h,pid) && PostMessage(h,0x0112,new IntPtr(0xF060),IntPtr.Zero);
    }
    public static bool CloseFrame(int pid) {
        IntPtr h=Frame(pid);
        return !Seen && Ready(h,pid) && PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
    }
    public static bool Ready(IntPtr h,int pid) {
        int owner;
        if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out owner)==0 || owner!=pid ||
           !IsWindowVisible(h) || !IsWindowEnabled(h)) return false;
        var cls=new StringBuilder(128);
        return GetClassName(h,cls,128)>0 && cls.ToString().StartsWith("Afx:",StringComparison.Ordinal);
    }
}
'@
