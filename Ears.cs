// Asks the microphones and cameras themselves which programs are using them. It never listens or looks.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

static class Ears
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFinder { [PreserveSig] int All(int flow, int mask, out IDevices list); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { [PreserveSig] int A(IntPtr a, int b, out IntPtr c); [PreserveSig] int B(IntPtr a, int b, out IntPtr c); [PreserveSig] int List(out ISessions s); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, [MarshalAs(UnmanagedType.IUnknown)] out object c); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        [PreserveSig] int State(out int s); [PreserveSig] int N1(out IntPtr a); [PreserveSig] int N2(IntPtr a, ref Guid g); [PreserveSig] int N3(out IntPtr a);
        [PreserveSig] int N4(IntPtr a, ref Guid g); [PreserveSig] int N5(out Guid g); [PreserveSig] int N6(ref Guid g, ref Guid h); [PreserveSig] int N7(IntPtr a);
        [PreserveSig] int N8(IntPtr a); [PreserveSig] int N9(out IntPtr a); [PreserveSig] int N10(out IntPtr a); [PreserveSig] int Pid(out int p);
    }

    // The programs recording from any microphone right now.
    public static List<int> Mic() { return Busy(1); }

    // The programs playing a sound right now.
    public static List<int> Playing() { return Busy(0); }

    static List<int> Busy(int flow)
    {
        var found = new List<int>(); IDevices all; int n;
        if (((IFinder)new Sound.Finder()).All(flow, 1, out all) != 0 || all.Count(out n) != 0) return found;
        for (int i = 0; i < n; i++)
            try
            {
                IDevice d; object o; ISessions s; int c; var id = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
                if (all.Item(i, out d) != 0 || d.Activate(ref id, 23, IntPtr.Zero, out o) != 0 || ((IManager)o).List(out s) != 0 || s.Count(out c) != 0) continue;
                for (int j = 0; j < c; j++)
                {
                    object x; int state, pid;
                    if (s.Item(j, out x) != 0) continue;
                    var k = (ISession)x; if (k.State(out state) != 0 || state != 1) continue;
                    k.Pid(out pid); if (pid > 0 && !found.Contains(pid)) found.Add(pid);
                }
            }
            catch { }
        return found;
    }
}

static class Eyes
{
    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUser { [PreserveSig] int Pid(out int p); [PreserveSig] int Streaming(out int on); }
    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICamera { [PreserveSig] int Name(IntPtr a, IntPtr b, IntPtr c); [PreserveSig] int Link(IntPtr a, IntPtr b, IntPtr c); [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, out IUser u); }
    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICameras { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, out ICamera c); }
    [ComImport, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IHear { [PreserveSig] int Report(ICameras all); }
    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMonitor { [PreserveSig] int Start(); [PreserveSig] int Stop(); }
    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int how);
    [DllImport("mfsensorgroup.dll")] static extern int MFCreateSensorActivityMonitor(IHear hear, out IMonitor monitor);

    static readonly object one = new object();
    static readonly Dictionary<int, HashSet<int>> users = new Dictionary<int, HashSet<int>>();
    static IMonitor monitor; static IHear hear; static bool tried;
    public static string Told = "not started";

    class Hear : IHear
    {
        public int Report(ICameras all)
        {
            try
            {
                int n; all.Count(out n); var now = new HashSet<int>();
                for (int i = 0; i < n; i++)
                {
                    ICamera c; int m; if (all.Item(i, out c) != 0 || c.Count(out m) != 0) continue;
                    for (int j = 0; j < m; j++) { IUser u; int pid, on; if (c.Item(j, out u) == 0 && u.Pid(out pid) == 0 && u.Streaming(out on) == 0 && on != 0) now.Add(pid); }
                }
                lock (one) { users[0] = now; Told = "cameras " + n + ", in use by " + now.Count; }
            }
            catch (Exception x) { Told = x.GetType().Name; }
            return 0;
        }
    }

    // The programs using a camera right now. Windows reports every change itself.
    public static List<int> Camera()
    {
        if (!tried)
        {
            tried = true;
            try { MFStartup(0x20070, 0); hear = new Hear(); int r = MFCreateSensorActivityMonitor(hear, out monitor); if (r == 0) r = monitor.Start(); if (Told == "not started") Told = "started " + r.ToString("X"); }
            catch (Exception x) { Told = x.GetType().Name; }
        }
        lock (one) return users.ContainsKey(0) ? new List<int>(users[0]) : new List<int>();
    }
}

static class Owner
{
    [StructLayout(LayoutKind.Sequential)] struct Basic { public IntPtr A, B, C, D, Id, Parent; }
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int what, ref Basic b, int size, out int got);

    // The program a process belongs to. Some apps, such as WhatsApp, do their calls in a helper they started.
    public static string Path(int pid)
    {
        try
        {
            for (int i = 0; i < 6; i++)
                using (var p = Process.GetProcessById(pid))
                {
                    if (!p.ProcessName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase)) return p.MainModule.FileName;
                    var b = new Basic(); int got; if (NtQueryInformationProcess(p.Handle, 0, ref b, Marshal.SizeOf(typeof(Basic)), out got) != 0) return "";
                    pid = b.Parent.ToInt32();
                }
        }
        catch { }
        return "";
    }
}
