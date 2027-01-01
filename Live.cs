// Notices which app is using the camera or the microphone, and brings apps to the front.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

class Call
{
    public string Key = "", Name = "", Exe = "";
    public bool Camera, Mic, Muted, Deaf, HasDeaf, HasCamera, HasLeave;
    public DateTime Since;
    public byte[] Icon;
}

static class Uses
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static readonly Dictionary<string, Call> known = new Dictionary<string, Call>();

    // Windows notes when an app starts and stops using the camera or microphone. A stop time of 0 means it is still in use.
    public static Call Now()
    {
        var found = new Dictionary<string, Call>();
        foreach (var what in new[] { "webcam", "microphone" })
            using (var k = Registry.CurrentUser.OpenSubKey(Root + what))
            {
                if (k == null) continue;
                foreach (var n in k.GetSubKeyNames()) if (n != "NonPackaged") Look(k, n, n, what, found);
                using (var o = k.OpenSubKey("NonPackaged")) if (o != null) foreach (var n in o.GetSubKeyNames()) Look(o, n, n.Replace('#', '\\'), what, found);
            }
        // Newer versions of Windows leave that list empty, so the microphones and cameras are asked as well.
        foreach (int pid in Ears.Mic()) Take(pid, false, found);
        foreach (int pid in Eyes.Camera()) Take(pid, true, found);
        foreach (var k in begun.Keys.ToArray()) if (!found.ContainsKey(k)) begun.Remove(k);
        var c = found.Values.OrderByDescending(x => string.Equals(x.Key, Here.Path, StringComparison.OrdinalIgnoreCase)).ThenByDescending(x => x.Camera).ThenByDescending(x => x.Since).FirstOrDefault();
        if (c != null) { Describe(c); if (c.Mic) c.Muted = Sound.MicMuted(); }
        return c;
    }

    static readonly Dictionary<string, DateTime> begun = new Dictionary<string, DateTime>();

    public static void Take(int pid, bool camera, Dictionary<string, Call> found)
    {
        string path = Owner.Path(pid); if (path.Length == 0 || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.System), StringComparison.OrdinalIgnoreCase)) return;
        Call c;
        if (!found.TryGetValue(path, out c))
        {
            if (!begun.ContainsKey(path)) begun[path] = DateTime.Now;
            found[path] = c = new Call { Key = path, Exe = Path.GetFileName(path), Since = begun[path] };
        }
        if (camera) c.Camera = true; else c.Mic = true;
    }

    static void Look(RegistryKey k, string sub, string key, string what, Dictionary<string, Call> found)
    {
        using (var s = k.OpenSubKey(sub))
        {
            if (s == null) return;
            object a = s.GetValue("LastUsedTimeStart"), b = s.GetValue("LastUsedTimeStop");
            if (!(a is long) || !(b is long) || (long)b != 0 || (long)a <= 0) return;
            string exe = key.Contains("\\") ? Path.GetFileNameWithoutExtension(key) : "";
            if (exe.Length > 0 && Process.GetProcessesByName(exe).Length == 0) return; // it was closed without saying so
            var since = DateTime.FromFileTime((long)a); Call c;
            if (!found.TryGetValue(key, out c)) found[key] = c = new Call { Key = key, Exe = exe, Since = since };
            if (since < c.Since) c.Since = since;
            if (what == "webcam") c.Camera = true; else c.Mic = true;
        }
    }

    public static void Describe(Call c) { lock (known) Fill(c); }

    static void Fill(Call c)
    {
        Call old;
        if (!known.TryGetValue(c.Key, out old))
        {
            old = new Call();
            try
            {
                if (c.Exe.Length > 0)
                {
                    old.Name = FileVersionInfo.GetVersionInfo(c.Key).FileDescription;
                    using (var i = System.Drawing.Icon.ExtractAssociatedIcon(c.Key)) using (var b = i.ToBitmap()) using (var m = new MemoryStream()) { b.Save(m, System.Drawing.Imaging.ImageFormat.Png); old.Icon = m.ToArray(); }
                }
                else
                    foreach (var tail in new[] { "!App", "!" + c.Key.Split('_')[0] })
                        try { var a = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(c.Key + tail); old.Name = a.DisplayInfo.DisplayName; old.Exe = c.Key + tail; old.Icon = Program.Bytes(a.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64))); break; } catch { }
            }
            catch { }
            // The program file of a Store app, such as WhatsApp, has only a plain picture. The real logo is in its package.
            var store = System.Text.RegularExpressions.Regex.Match(c.Key, @"\\WindowsApps\\([^_\\]+)_[^\\]*_([^_\\]+)\\");
            if (store.Success) try { old.Icon = Program.Bytes(Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(store.Groups[1].Value + "_" + store.Groups[2].Value + "!App").DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64))); } catch { }
            if (string.IsNullOrWhiteSpace(old.Name)) old.Name = c.Exe.Length > 0 ? c.Exe : c.Key.Split('_')[0].Split('.').Last();
            foreach (var tail in new[] { ".exe", ".Root" }) if (old.Name.Length > tail.Length && old.Name.EndsWith(tail, StringComparison.OrdinalIgnoreCase)) old.Name = old.Name.Substring(0, old.Name.Length - tail.Length);
            known[c.Key] = old;
        }
        c.Name = old.Name; c.Icon = old.Icon; if (c.Exe.Length == 0) c.Exe = old.Exe;
    }
}

static class Apps
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);

    // id is a program's name, such as Chrome, or the full name of a Store app.
    public static void Front(string id, string path = "")
    {
        if (string.IsNullOrEmpty(id)) return;
        try
        {
            if (!id.Contains("!"))
            {
                string name = id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? id.Substring(0, id.Length - 4) : id.Split('.')[0];
                var p = Process.GetProcessesByName(name).FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
                if (p == null && path.Length > 0 && File.Exists(path)) { Process.Start(path); return; } // hidden next to the clock: starting it again brings it back
                if (p != null) { if (IsIconic(p.MainWindowHandle)) ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); return; }
            }
            Process.Start("explorer.exe", "\"shell:AppsFolder\\" + id.Replace("\"", "") + "\"");
        }
        catch { }
    }
}
