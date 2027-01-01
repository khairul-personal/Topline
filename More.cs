// Notices headphones, USB drives, finished downloads and the internet coming and going.
// It only looks at what Windows already knows. Nothing is sent or saved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;
using Windows.Networking.Connectivity;

static class Happens
{
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint how, IntPtr who, out IntPtr path);
    static FileSystemWatcher eye;

    public static string Downloads()
    {
        IntPtr p; if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) != 0) return "";
        string s = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return s;
    }

    // A browser saves under a temporary name and gives the file its real name when it is complete.
    public static void Files(string folder, Action<Note> tell)
    {
        if (!Directory.Exists(folder)) return;
        var half = new[] { ".crdownload", ".part", ".partial", ".opdownload" };
        Func<string, bool> unfinished = n => half.Any(x => n.EndsWith(x, StringComparison.OrdinalIgnoreCase));
        eye = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName };
        eye.Renamed += (s, e) =>
        {
            try
            {
                if (e.OldName == null || e.Name == null || !unfinished(e.OldName) || unfinished(e.Name) || !Prefs.On("downloads")) return;
                tell(new Note { App = "Download", Title = "Downloaded", Body = Prefs.On("private") ? "Click to see it" : e.Name, Sign = "\uE896", Path = e.FullPath });
            }
            catch { }
        };
        eye.EnableRaisingEvents = true;
    }

    public static void Loop(Action<Note> tell)
    {
        HashSet<string> drives = null; string speaker = null; int online = -1, doubt = 0;
        while (true)
        {
            try
            {
                var now = new HashSet<string>(DriveInfo.GetDrives().Where(There).Select(d => d.Name));
                if (drives != null && Prefs.On("devices"))
                {
                    foreach (var n in now.Except(drives)) tell(Plugged(n));
                    foreach (var n in drives.Except(now)) tell(new Note { App = "Drive", Title = "Drive removed", Body = n.Substring(0, 2), Sign = "\uE88E" });
                }
                drives = now;
            }
            catch { }
            try
            {
                string id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default) ?? "";
                if (speaker != null && id != speaker && id.Length > 0 && Prefs.On("devices"))
                    tell(new Note { App = "Sound", Title = Program.Wait(DeviceInformation.CreateFromIdAsync(id)).Name, Body = "Sound plays here now", Sign = "\uE7F6" });
                speaker = id;
            }
            catch { }
            try
            {
                int on = Online(); // has to stay the same for a few seconds, so a short drop says nothing
                if (on == online) doubt = 0;
                else if (online < 0) online = on;
                else if (++doubt >= 3)
                {
                    online = on; doubt = 0;
                    if (Prefs.On("internet")) tell(new Note { App = on == 1 ? "Internet" : "Low", Title = on == 1 ? "Back online" : "No internet", Body = on == 1 ? "" : "Check your Wi-Fi", Sign = on == 1 ? "\uE701" : "\uF384" });
                }
            }
            catch { }
            Thread.Sleep(1500);
        }
    }

    public static int Online()
    {
        var p = NetworkInformation.GetInternetConnectionProfile();
        return p != null && p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess ? 1 : 0;
    }

    static bool There(DriveInfo d) { return d.DriveType == DriveType.Fixed || (d.DriveType == DriveType.Removable && d.IsReady); }

    static Note Plugged(string root)
    {
        string name = "", room = "";
        try { var d = new DriveInfo(root); name = d.VolumeLabel; room = Math.Round(d.AvailableFreeSpace / 1073741824.0) + " GB free, "; } catch { }
        return new Note { App = "Drive", Title = string.IsNullOrEmpty(name) ? "Drive connected" : name, Body = root.Substring(0, 2) + "  " + room + "click to open", Sign = "\uE88E", Path = root };
    }
}
