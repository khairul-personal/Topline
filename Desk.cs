// Reads and presses the call buttons of the app itself, such as Mute and Deafen in Discord.
// It looks only for buttons with these names and reads nothing else in the window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

static class Desk
{
    delegate bool Each(IntPtr h, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    public static readonly AutoResetEvent Again = new AutoResetEvent(false); // asks for a fresh look right away
    static readonly object one = new object();
    static readonly string[] kinds = { "mic", "deaf", "camera", "leave" };
    static readonly Dictionary<string, string> names = new Dictionary<string, string>
    {
        { "mic", @"^(un)?mute( (your )?(mic|microphone))?$|^turn (on|off) (your )?(mic|microphone)\b|^microphone$" },
        { "deaf", @"^(un)?deafen$" },
        { "camera", @"^turn (on|off) (your )?(camera|video)\b|^(start|stop) (your )?(camera|video)$|^(camera|video)$" },
        { "leave", @"^(disconnect|end( the)? call|leave( the)?( call)?|hang up)$" }
    };
    static readonly Dictionary<string, AutomationElement> parts = new Dictionary<string, AutomationElement>();
    public static volatile bool Pressed; static Call call;
    static string app = ""; static DateTime looked;

    // ---- a call in an app or a tab that is not in front ----

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);

    public static volatile string Home = ""; // the tab the call was started in
    static string had = ""; static Action back;
    static readonly Regex phones = new Regex("^(discord|ms-?teams|teams|zoom|skype|viber)", RegexOptions.IgnoreCase), browsers = new Regex("^(chrome|msedge|firefox|brave|opera|vivaldi)$", RegexOptions.IgnoreCase);
    static readonly string[,] sites = { { @"^meet\b|google meet", "Google Meet" }, { @"\bdiscord\b", "Discord" }, { @"microsoft teams|\bteams\b", "Microsoft Teams" }, { @"\bzoom\b", "Zoom" }, { "whatsapp", "WhatsApp" }, { "messenger", "Messenger" }, { @"\bwebex\b", "Webex" }, { "whereby", "Whereby" }, { "jitsi", "Jitsi Meet" }, { "slack", "Slack" }, { "telegram", "Telegram" } };
    static bool Web(Call c) { return browsers.IsMatch(System.IO.Path.GetFileNameWithoutExtension(c.Key)); }

    // The service a tab belongs to, or nothing.
    public static string Site(string tab) { for (int i = 0; i < sites.GetLength(0); i++) if (Regex.IsMatch(tab, sites[i, 0], RegexOptions.IgnoreCase)) return sites[i, 1]; return ""; }

    // Is this the tab of the call?
    static bool Ours(string tab) { string s = Site(tab), home = Home; return home.Length == 0 ? s.Length > 0 : Here.Alike(tab, home) || (s.Length > 0 && s == Site(home)); }

    static List<IntPtr> Windows(string key)
    {
        var ids = new HashSet<int>(); foreach (var p in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(key))) using (p) ids.Add(p.Id);
        var all = new List<IntPtr>(); EnumWindows((h, x) => { int pid; GetWindowThreadProcessId(h, out pid); if (ids.Contains(pid) && IsWindowVisible(h)) all.Add(h); return true; }, IntPtr.Zero); return all;
    }

    // Goes to the call: its tab in the browser, or its app. A browser shows the buttons of a page only while the tab is open and the window can be seen.
    static bool Reach(string kind, bool front)
    {
        var c = call; if (c == null) return false; back = null; var was = GetForegroundWindow();
        if (Web(c))
        {
            AutomationElement best = null, open = null; int most = 0; IntPtr window = IntPtr.Zero; var ask = new CacheRequest(); ask.Add(AutomationElement.NameProperty); ask.Add(AutomationElement.ClassNameProperty);
            foreach (var h in Windows(c.Key))
                try
                {
                    AutomationElementCollection all; using (ask.Activate()) all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                    AutomationElement now = null; bool mine = false; object p;
                    foreach (AutomationElement e in all)
                    {
                        if (!Regex.IsMatch(e.Cached.ClassName ?? "", "^(Edge)?Tab$|^tabbrowser-tab")) continue; // the tabs of the browser, not those inside a page
                        string t = Here.Clean(e.Cached.Name ?? ""); int v = Ours(t) ? 2 : 0; if (Regex.IsMatch(t, @"(camera|microphone).*(recording|in use)", RegexOptions.IgnoreCase)) v += v > 0 || Home.Length == 0 ? 3 : 1;
                        if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p) && ((SelectionItemPattern)p).Current.IsSelected) now = e;
                        if (v > most) { most = v; best = e; window = h; mine = true; }
                    }
                    if (mine) open = now;
                }
                catch { }
            if (best == null) { Note(kind, "its tab was not found"); return false; }
            object s; if (!best.TryGetCurrentPattern(SelectionItemPattern.Pattern, out s)) { Note(kind, "its tab cannot be opened"); return false; }
            bool small = IsIconic(window); if (small) ShowWindow(window, front ? 9 : 4); ((SelectionItemPattern)s).Select(); if (front) SetForegroundWindow(window);
            back = () => { try { object p; if (open != null && !Equals(open, best) && open.TryGetCurrentPattern(SelectionItemPattern.Pattern, out p)) ((SelectionItemPattern)p).Select(); if (small) ShowWindow(window, 7); } catch { } };
        }
        else { Apps.Front(c.Exe, c.Key); back = () => { }; }
        var go = back; back = () => { go(); if (was != IntPtr.Zero && GetForegroundWindow() != was) SetForegroundWindow(was); };
        if (kind == "open") return true;
        for (int i = 0; i < 25; i++) { Find(c); if (parts.ContainsKey(kind)) return true; Thread.Sleep(150); }
        return false;
    }

    public static void Open() { Later(() => Note("open", Reach("open", true) ? "opened" : "failed")); }

    // Adds what the app's own buttons say to the call.
    public static void Read(Call c)
    {
        lock (one)
        {
            call = c; if (c.Key != app) { app = c.Key; parts.Clear(); looked = DateTime.MinValue; }
            // Apps swap these buttons for others when they are pressed, so they are looked up again each time.
            if (Here.Path == c.Key || Callers.Holds(c.Key) || (DateTime.Now - looked).TotalSeconds > 4) Find(c);
            bool? mic = On("mic"), deaf = On("deaf"), cam = On("camera");
            c.Deaf = deaf == true; c.Muted |= mic == true || c.Deaf; c.HasDeaf = deaf != null; bool small = Callers.Mini(c.Key); c.HasCamera = cam != null || small; c.HasLeave = parts.ContainsKey("leave") || small; if (cam == true) c.Camera = true;
            // Once seen as a call it stays one, also when its tab or window is out of reach for a while.
            string mark = c.Key + c.Since.Ticks, exe = System.IO.Path.GetFileNameWithoutExtension(c.Key), site = Web(c) ? Site(Home) : ""; if (c.HasLeave) had = mark;
            if (had == mark || phones.IsMatch(exe) || site.Length > 0) { c.HasLeave = true; if (!parts.ContainsKey("leave")) c.HasCamera = true; } if (site.Length > 0) c.Name = site;
        }
    }

    // True while the app still shows its button to leave the call. Some apps let go of the microphone when muted.
    public static bool Going(Call c) { lock (one) { AutomationElement e; return c.Key == app && ((parts.TryGetValue("leave", out e) && Name(e) != null) || Callers.Mini(c.Key)); } }

    static string Name(AutomationElement e) { try { return e.Current.Name ?? ""; } catch { return null; } }

    static readonly Dictionary<string, string> yes = new Dictionary<string, string> { { "mic", "^unmute|^turn on" }, { "deaf", "^undeafen" }, { "camera", "^turn off|^stop" } };

    static bool? On(string kind)
    {
        AutomationElement e; if (!parts.TryGetValue(kind, out e)) return null;
        try
        {
            object t; if (Regex.IsMatch(e.Current.Name, yes[kind], RegexOptions.IgnoreCase)) return true;
            return e.TryGetCurrentPattern(TogglePattern.Pattern, out t) && ((TogglePattern)t).Current.ToggleState == ToggleState.On;
        }
        catch { return null; }
    }

    static void Find(Call c)
    {
        looked = DateTime.Now; string exe = System.IO.Path.GetFileNameWithoutExtension(c.Key); bool browser = Regex.IsMatch(exe, "^(chrome|msedge|firefox|brave|opera|vivaldi)$", RegexOptions.IgnoreCase);
        var windows = Windows(c.Key); if (browser) windows.RemoveAll(h => { var s = new System.Text.StringBuilder(512); GetWindowText(h, s, 512); return !Ours(Here.Clean(s.ToString())); }); // other tabs may have buttons with the same names
        var kind = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
        var ask = new CacheRequest(); ask.Add(AutomationElement.NameProperty); ask.Add(AutomationElement.IsTogglePatternAvailableProperty); ask.Add(AutomationElement.IsOffscreenProperty);
        parts.Clear();
        foreach (var h in windows)
            try
            {
                AutomationElementCollection all; using (ask.Activate()) all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, kind);
                foreach (AutomationElement e in all)
                {
                    string n = e.Cached.Name ?? ""; if (n.Length == 0 || n.Length > 60) continue;
                    foreach (var k in kinds)
                    {
                        if (!Regex.IsMatch(n, names[k], RegexOptions.IgnoreCase) || (browser && k == "mic" && !Regex.IsMatch(n, "mic", RegexOptions.IgnoreCase))) continue; // on a website, plain "Mute" is usually a video
                        if (!parts.ContainsKey(k) || Worth(e) > Worth(parts[k])) parts[k] = e;
                    }
                }
            }
            catch { }
    }

    // One that is on the screen comes first, then one that tells its state.
    static int Worth(AutomationElement e) { return (e.Cached.IsOffscreen ? 0 : 2) + ((bool)e.GetCachedPropertyValue(AutomationElement.IsTogglePatternAvailableProperty) ? 1 : 0); }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr x);

    // Presses the space bar on the button, as a person would. Only when the button really has the keyboard, so nothing is typed anywhere else.
    static bool Space(AutomationElement e)
    {
        int front; GetWindowThreadProcessId(GetForegroundWindow(), out front); if (front != e.Current.ProcessId) return false;
        AutomationElement before = null; try { before = AutomationElement.FocusedElement; } catch { }
        e.SetFocus(); bool there = false; for (int i = 0; i < 10 && !there; i++) { there = e.Current.HasKeyboardFocus; if (!there) Thread.Sleep(25); }
        GetWindowThreadProcessId(GetForegroundWindow(), out front); if (!there || front != e.Current.ProcessId) return false;
        keybd_event(0x20, 0x39, 0, IntPtr.Zero); Thread.Sleep(40); keybd_event(0x20, 0x39, 2, IntPtr.Zero); Thread.Sleep(60);
        try { if (before != null) before.SetFocus(); } catch { }
        return true;
    }

    static bool Native(AutomationElement e)
    {
        object p;
        if (e.TryGetCurrentPattern(InvokePattern.Pattern, out p)) { ((InvokePattern)p).Invoke(); return true; }
        // In Windows apps this turns the switch without telling the app, so it is only used for apps built like a website, such as Discord.
        if (e.Current.FrameworkId == "Chrome" && e.TryGetCurrentPattern(TogglePattern.Pattern, out p)) { ((TogglePattern)p).Toggle(); return true; }
        return false;
    }

    // Presses a button and looks whether it did something. Tries the other way when it did not.
    static bool Push(string kind, bool? want = null)
    {
        bool? was = null;
        for (int way = 0; way < 4; way++)
        {
            Find(call); AutomationElement e; if (!parts.TryGetValue(kind, out e) && (kind == "leave" || kind == "camera") && Callers.Mini(call.Key)) { Callers.Grow(call.Key); for (int i = 0; i < 10 && !parts.TryGetValue(kind, out e); i++) { Thread.Sleep(100); Find(call); } if (e == null && way == 0) Callers.Show(call.Key, "no " + kind + " button"); } // the small window does not have it
            if (e == null && way == 0 && (kind == "leave" || kind == "camera") && !Callers.Can(call.Key) && Reach(kind, true)) { parts.TryGetValue(kind, out e); Note(kind, "went to the call first"); }
            if (e == null) { Note(kind, "no button"); return false; }
            if (want != null && On(kind) == want) { Note(kind, "already " + want); return true; }
            if (way == 0) was = kind == "leave" ? null : On(kind); else if (kind != "leave" && On(kind) != null && On(kind) != was) { Note(kind, "worked late"); return true; } // slow apps are not pressed twice
            bool direct = way % 2 == 0; string how = direct ? "direct" : "space"; var clock = Stopwatch.StartNew(); bool sent = false;
            try { how += " " + e.Current.FrameworkId; sent = direct ? Native(e) : Space(e); } catch (Exception x) { how += " " + x.GetType().Name; }
            if (!sent) { Note(kind, how + " not possible"); continue; }
            if (kind == "leave") { Note(kind, how + " sent"); return true; }
            while (clock.ElapsedMilliseconds < 1200)
            {
                Thread.Sleep(80); Find(call); var now = On(kind);
                if (now != null && now != was) { Note(kind, how + " worked, now " + now + ", " + clock.ElapsedMilliseconds + " ms"); Thread.Sleep(350); return true; } // gives the app time to put the next button in place
            }
            Note(kind, how + " changed nothing");
        }
        return false;
    }

    // Keeps the last presses in presses.txt: only the button, the way it was pressed and the result.
    static void Note(string kind, string what) { Record(System.IO.Path.GetFileNameWithoutExtension(app), kind, what); }

    public static void Record(string who, string kind, string what)
    {
        try
        {
            string f = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(Desk).Assembly.Location), "presses.txt"); if (System.IO.File.Exists(f) && new System.IO.FileInfo(f).Length > 20000) System.IO.File.Delete(f);
            System.IO.File.AppendAllText(f, DateTime.Now.ToString("HH:mm:ss") + " " + who + " " + kind + ": " + what + "\r\n");
        }
        catch { }
    }

    static void Later(Action a) { ThreadPool.QueueUserWorkItem(x => { var front = Callers.Before(); try { lock (one) a(); } catch (Exception e) { Note("error", e.GetType().Name); } Callers.After(front); Pressed = true; Again.Set(); }); }

    public static void Press(string kind) { Later(() => { back = null; Push(kind); var b = back; back = null; if (b != null && kind == "leave") { Thread.Sleep(400); b(); } }); } // afterwards back to where the user was

    // Mutes in the app itself. Without such a button, or when it does not react, the microphone is muted in Windows.
    public static void Mute(bool want)
    {
        Later(() =>
        {
            Find(call); bool? now = On("mic");
            if (want)
            {
                if (now == null) { Sound.MicMute(true); Note("mic", "no button, muted in Windows"); }
                else if (!Push("mic", true)) { Sound.MicMute(true); Note("mic", "muted in Windows instead"); }
                return;
            }
            // Some apps, such as WhatsApp, follow the microphone of Windows by themselves. So that comes first, and the app's own button is only pressed when it is still muted after that.
            if (Sound.MicMuted())
            {
                Sound.MicMute(false); Note("mic", "unmuted in Windows");
                for (int i = 0; i < 10 && On("mic") == true; i++) { Thread.Sleep(80); Find(call); }
            }
            if (On("deaf") == true) Push("deaf", false); // silent because of Deafen
            if (On("mic") == true) Push("mic", false);
            if (Sound.MicMuted()) { Sound.MicMute(false); Note("mic", "unmuted in Windows again"); }
        });
    }
}