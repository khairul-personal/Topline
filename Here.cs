// Knows which app is in front and, in a browser, which tab. It reads the title of that one window and keeps nothing.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class Here
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string kind, string name);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int rights, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int n, StringBuilder s);

    public static string Exe = "", Path = "", Id = "", Tab = "";
    static IntPtr last; static int lastPid;
    static readonly int me = Process.GetCurrentProcess().Id;

    // True when another app or tab has come to the front.
    public static bool Look()
    {
        var h = GetForegroundWindow(); int pid;
        if (h == IntPtr.Zero) return false;
        GetWindowThreadProcessId(h, out pid); if (pid == me) return false;
        string before = Path + "|" + Id + "|" + Tab;
        if (h != last || pid != lastPid)
        {
            last = h; lastPid = pid;
            string path = Owner.Path(pid);
            if (path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) // the frame around some Store apps
            {
                var inner = FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (inner != IntPtr.Zero) { GetWindowThreadProcessId(inner, out pid); path = Owner.Path(pid); } else last = IntPtr.Zero;
            }
            Path = path; Exe = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant(); Id = Name(pid);
        }
        if (Browser) { var s = new StringBuilder(512); GetWindowText(h, s, 512); Tab = Clean(s.ToString()); } else Tab = "";
        return before != Path + "|" + Id + "|" + Tab;
    }

    public static string Name(int pid)
    {
        var p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return "";
        try { int n = 260; var s = new StringBuilder(n); return GetApplicationUserModelId(p, ref n, s) == 0 ? s.ToString() : ""; } finally { CloseHandle(p); }
    }

    public static bool Browser { get { return new[] { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" }.Contains(Exe); } }

    // "(3) A song - YouTube - Google Chrome" becomes "a song - youtube".
    public static string Clean(string title)
    {
        string t = Regex.Replace(title, "[\u200B-\u200F\u202A-\u202E]", "");
        t = Regex.Replace(t, @"\s[-\u2013\u2014]\s(Google Chrome|Microsoft Edge|(Mozilla )?Firefox|Brave|Opera|Vivaldi)( .*)?$", "");
        return Regex.Replace(t, @"^\(\d+\+?\)\s*", "").Trim().ToLowerInvariant();
    }

    // Is this the app that plays it?
    public static bool App(string source)
    {
        if (Exe.Length == 0) return false;
        if (source.Contains("!")) return string.Equals(source, Id, StringComparison.OrdinalIgnoreCase);
        return source.ToLowerInvariant().Split('.').Contains(Exe) || (Exe == "firefox" && Regex.IsMatch(source, "^[0-9A-Fa-f]{16}$"));
    }

    // home is the tab it was started in.
    public static bool Has(Song s, string home)
    {
        if (!App(s.Source)) return false;
        if (!Browser) return true;
        string t = s.Title.Trim().ToLowerInvariant(); var parts = Regex.Split(Tab, @"\s[-\u2013\u2014|]\s");
        bool site = parts.Length > 1 && parts.Last() == t; // only the name of the website, which every one of its tabs carries
        return (t.Length > 2 && !site && Tab != t && Tab.Contains(t)) || Alike(Tab, home);
    }

    public static bool Has(Call c, string home)
    {
        if (!string.Equals(c.Key, Path, StringComparison.OrdinalIgnoreCase) && !(c.Exe.Contains("!") && c.Exe == Id)) return false;
        return !Browser || home.Length == 0 || Alike(Tab, home);
    }

    // The same tab, even when its title has changed a little.
    public static bool Alike(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return false;
        if (a == b) return true;
        var x = new HashSet<string>(Regex.Split(a, @"\W+").Where(w => w.Length > 2)); var y = new HashSet<string>(Regex.Split(b, @"\W+").Where(w => w.Length > 2));
        int most = Math.Max(x.Count, y.Count); return most > 2 && x.Count(w => y.Contains(w)) >= 0.7 * most;
    }
}
