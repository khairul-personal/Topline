// Notices a call that is ringing and presses the app's own Answer or Decline button.
// It looks only in the windows of calling apps and in the pop-ups of Windows, and only for a window that has both buttons.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

class Ringing
{
    public string Key = "", App = "", Id = "", Path = "", Who = "", What = "Incoming call";
    public byte[] Icon, Photo; public bool Buttons, Small; public IntPtr Window; public uint Note;
}

static class Callers
{
    delegate bool Each(IntPtr h, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each e, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int v, int size);

    [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr to, uint how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint how);

    // ---- the app's own pop-up ----

    delegate void Told(IntPtr hook, uint what, IntPtr h, int part, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, Told t, int pid, int thread, uint how);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint how);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    const int Away = -20000;
    class Spot { public Box At; public bool Hold; public string State = "maybe", Path = ""; public DateTime Seen = DateTime.MaxValue, Quiet = DateTime.MaxValue; } // maybe, ring, call
    static readonly object place = new object();
    static readonly Dictionary<IntPtr, Spot> parked = new Dictionary<IntPtr, Spot>();
    static readonly HashSet<IntPtr> keep = new HashSet<IntPtr>(), known = new HashSet<IntPtr>(); // windows to leave alone: asked for by the user, or not an incoming call
    static DateTime answeredAt; static Ringing talk;
    static readonly Dictionary<int, IntPtr> hooks = new Dictionary<int, IntPtr>(); static Told hear;

    // Windows tells about every new window of WhatsApp, before it is on the screen.
    public static void Guard()
    {
        hear = (hook, what, h, part, child, thread, time) => { if (part == 0 && child == 0 && (what == 0x8000 || what == 0x8002 || what == 0x800B)) try { Guess(h, what == 0x8002); } catch { } };
        Action look = () =>
        {
            try
            {
                var now = new HashSet<int>(); foreach (var p in Process.GetProcesses()) using (p) if (p.ProcessName.StartsWith("WhatsApp", StringComparison.OrdinalIgnoreCase)) now.Add(p.Id);
                foreach (int id in hooks.Keys.ToArray()) if (!now.Contains(id)) { UnhookWinEvent(hooks[id]); hooks.Remove(id); }
                foreach (int id in now) if (!hooks.ContainsKey(id))
                {
                    EnumWindows((h, x) => { int pid; GetWindowThreadProcessId(h, out pid); if (pid == id && IsWindowVisible(h)) lock (place) known.Add(h); return true; }, IntPtr.Zero); // already there
                    hooks[id] = SetWinEventHook(0x8000, 0x800B, IntPtr.Zero, hear, id, 0, 0);
                }
            }
            catch { }
        };
        fronts = (hook, what, h, part, child, thread, time) => { try { var was = lastWas = lastFront; lastFront = h; Fronted(h, parked.ContainsKey(h) && ByUser(was)); } catch { } };
        lock (place) lately.Add(GetForegroundWindow()); SetWinEventHook(3, 3, IntPtr.Zero, fronts, 0, 0, 0);
        look(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += (s, e) => look(); t.Start();
        System.Windows.Threading.Dispatcher.Run();
    }

    // A new small window of WhatsApp is most likely an incoming call, so it waits outside the screen until that is known.
    static void Guess(IntPtr h, bool shown)
    {
        if (!Prefs.On("calls") || GetAncestor(h, 2) != h) return;
        if (Label(h)) return;
        Box b; if (!GetWindowRect(h, out b) || b.L < -15000 && b.L != Away) return; int w = b.R - b.L, t = b.B - b.T;
        bool move = false;
        lock (place)
        {
            Spot s; bool fits = w >= 300 && w <= 560 && t >= 300 && t <= 620, after = waiting && (DateTime.Now - answeredAt).TotalSeconds < 10 && (DateTime.Now - openingAt).TotalSeconds > 10 && w >= 300 && w <= 900 && t >= 200;
            if (parked.TryGetValue(h, out s))
            {
                if (s.State == "maybe" && !fits && !after) { if (b.L == Away) Put(h, s.At); parked.Remove(h); known.Add(h); return; } // it grew: an ordinary window
                if (b.L != Away) { s.At = b; move = !(s.Hold && Small(h)); } // the app moved it itself
            }
            else if (keep.Contains(h) || known.Contains(h) || (!fits && !after) || Island.Game()) return;
            else
            {
            var front = GetForegroundWindow(); int a, c; GetWindowThreadProcessId(front, out a); GetWindowThreadProcessId(h, out c);
            if (!after && front != h && a == c) { known.Add(h); return; } // WhatsApp is in use: the user is calling somebody
            parked[h] = new Spot { At = b, Path = Owner.Path(c) }; move = true;
            }
        }
        if (move) Move(h, b.T); if (shown) again.Set();
    }

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint how);
    static volatile bool waiting;

    // The little labels that belong to the hidden window stay away as well.
    static bool Label(IntPtr h)
    {
        Box b; if (!GetWindowRect(h, out b) || b.R - b.L > 420 || b.B - b.T > 200) return false;
        IntPtr front = GetForegroundWindow(); bool mine = false;
        lock (place) { Spot s; var owner = h; for (int i = 0; i < 4 && !mine && (owner = GetWindow(owner, 4)) != IntPtr.Zero; i++) mine = parked.ContainsKey(owner); mine = mine || (parked.TryGetValue(front, out s) && Kind(h).Contains("PopupWindowSiteBridge")); }
        if (mine && b.L > -15000) SetWindowPos(h, IntPtr.Zero, Away, b.T, 0, 0, 0x0415); return mine;
    }

    // Moves at once, without waiting for the app to agree. Never called while holding the lock, because a busy app can make it wait.
    static void Move(IntPtr h, int top) { SetWindowPos(h, IntPtr.Zero, Away, top, 0, 0, 0x0415); SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x4013); } // and behind everything, so that closing another window does not pick it
    static void Put(IntPtr h, Box b) 
    {
        if (!IsWindow(h)) return; int x = b.L == Away ? 200 : b.L, y = b.T, wide = GetSystemMetrics(0), high = GetSystemMetrics(1); Box now;
        if (x >= 0 && x < wide && GetWindowRect(h, out now)) { x = Math.Max(0, Math.Min(x, wide - (now.R - now.L))); y = Math.Max(0, Math.Min(y, high - 48 - (now.B - now.T))); } // it may have grown: all of it on the screen
        SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x4015);
    }
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);

    // The window of a call that rings. Its buttons still work outside the screen.
    static void Park(Ringing r)
    {
        Box b; if (!r.Buttons || !r.Small || Island.Game() || !GetWindowRect(r.Window, out b)) return;
        bool move;
        lock (place)
        {
            if (keep.Contains(r.Window)) return; Spot s;
            if (!parked.TryGetValue(r.Window, out s)) { parked[r.Window] = s = new Spot { At = b, Path = r.Path }; }
            if (s.State == "maybe") s.State = "ring"; s.Quiet = DateTime.MaxValue; known.Remove(r.Window); move = b.L != Away;
        }
        if (move) Move(r.Window, b.T);
    }

    static void Return(IntPtr h) { lock (place) { Spot s; if (parked.TryGetValue(h, out s)) { parked.Remove(h); Put(h, s.At); } } }

    // Puts every window back, for when the island is closed.
    public static void Back() { try { lock (place) foreach (var h in parked.Keys.ToArray()) Return(h); } catch { } }

    static readonly Dictionary<IntPtr, string> shown = new Dictionary<IntPtr, string>(); // calls whose window the user has brought back
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

    // Is its call going on with its window hidden?
    public static bool Hidden(string path) { lock (place) return parked.Values.Any(s => s.State == "call" && Same(s.Path, path)); }
    // A call that the island takes care of, hidden or brought back.
    public static bool Holds(string path) { lock (place) return Hidden(path) || shown.Values.Any(p => Same(p, path)); }
    public static Ringing Talk(string path) { return talk != null && Holds(path) ? talk : null; }
    public static bool Can(string path) { return System.IO.Path.GetFileName(path ?? "").StartsWith("WhatsApp", StringComparison.OrdinalIgnoreCase); }

    // Brings the window of the call back.
    public static bool Show(string path, string why = "button")
    {
        IntPtr h = IntPtr.Zero;
        lock (place)
        {
            foreach (var p in parked) if (p.Value.State == "call" && Same(p.Value.Path, path)) h = p.Key;
            if (h == IntPtr.Zero) return false; waiting = false; keep.Add(h); shown[h] = path; Return(h);
        }
        if (IsIconic(h)) ShowWindow(h, 9); SetForegroundWindow(h); Write("WhatsApp", "window", "shown, " + why);
        // it often shrinks right after coming back: made big once, after that it is up to the user
        ThreadPool.QueueUserWorkItem(x => { for (int i = 0; i < 9; i++) { lock (place) if (!shown.ContainsKey(h)) return; if (Small(h)) { Grow(h); break; } Thread.Sleep(200); } Desk.Again.Set(); });
        return true;
    }

    // Puts it away again. Works for a call that was started or answered in WhatsApp itself, too.
    public static void Hide(string path)
    {
        ThreadPool.QueueUserWorkItem(x =>
        {
            try
            {
                IntPtr best = IntPtr.Zero; double size = double.MaxValue; Box at = new Box();
                foreach (var h in Windows(path)) { Box b; int n; if (parked.ContainsKey(h) || !GetWindowRect(h, out b) || b.R - b.L < 200) continue; double s = (double)(b.R - b.L) * (b.B - b.T); if (s < size && Live(h, out n)) { best = h; size = s; at = b; } }
                if (best == IntPtr.Zero) { Write("WhatsApp", "window", "no call window to hide"); return; }
                if (IsIconic(best)) { ShowWindow(best, 4); GetWindowRect(best, out at); }
                lock (place) { shown.Remove(best); keep.Remove(best); parked[best] = new Spot { At = at, Path = path, State = "call", Seen = DateTime.Now }; }
                Write("WhatsApp", "window", "hidden"); if (Small(best)) Grow(best); Move(best, at.T); Desk.Again.Set();
                // what is typed next belongs to the app that was used before, not to the hidden call
                bool had = false; for (int i = 0; i < 4 && GetForegroundWindow() == best; i++) { had = true; SetForegroundWindow(Earlier(best)); Thread.Sleep(120); }
                if (had) Write("WhatsApp", "keyboard", GetForegroundWindow() == best ? "still with the hidden call" : "given back");
            }
            catch (Exception e) { Write("WhatsApp", "window", e.GetType().Name); }
        });
    }

    static List<IntPtr> Windows(string path)
    {
        var all = new List<IntPtr>(); string name = System.IO.Path.GetFileNameWithoutExtension(path);
        EnumWindows((h, x) => { int pid; if (IsWindowVisible(h)) { GetWindowThreadProcessId(h, out pid); if (Same(ProcessOf(pid), name)) all.Add(h); } return true; }, IntPtr.Zero); return all;
    }
    static string ProcessOf(int pid) { try { using (var p = Process.GetProcessById(pid)) return p.ProcessName; } catch { return ""; } }

    // Opens WhatsApp itself, for writing messages during the call. The call stays as it is.
    public static void Messages(string path)
    {
        ThreadPool.QueueUserWorkItem(x =>
        {
            try
            {
                IntPtr best = IntPtr.Zero; double size = 0;
                foreach (var h in Windows(path)) { lock (place) if (parked.ContainsKey(h) || shown.ContainsKey(h)) continue; Box b; if (!GetWindowRect(h, out b)) continue; double s = IsIconic(h) ? 1e6 : (double)(b.R - b.L) * (b.B - b.T); if (s > size && (s > 90000)) { best = h; size = s; } }
                if (best != IntPtr.Zero) { if (IsIconic(best)) ShowWindow(best, 9); SetForegroundWindow(best); Write("WhatsApp", "messages", "window in front"); return; }
                string id = ""; foreach (var p in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(path))) using (p) if (id.Length == 0) id = Here.Name(p.Id);
                if (id.Length > 0) { lock (place) openingAt = DateTime.Now; Process.Start("explorer.exe", "\"shell:AppsFolder\\" + id + "\""); } Write("WhatsApp", "messages", id.Length > 0 ? "opened" : "not found");
            }
            catch (Exception e) { Write("WhatsApp", "messages", e.GetType().Name); }
        });
    }
    static DateTime openingAt;

    // A press on the island must not hand the keyboard to the hidden window.
    public static IntPtr Before() { Interlocked.Increment(ref busy); return GetForegroundWindow(); }
    public static void After(IntPtr before)
    {
        Interlocked.Decrement(ref busy);
        for (int i = 0; i < 3; i++)
        {
            var now = GetForegroundWindow(); bool mine; lock (place) mine = parked.ContainsKey(now);
            if (mine && now != before && before != IntPtr.Zero) { SetForegroundWindow(before); return; }
            Thread.Sleep(90);
        }
    }
    [StructLayout(LayoutKind.Sequential)] struct Dot2 { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Dot2 p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Dot2 p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    static readonly List<IntPtr> lately = new List<IntPtr>(); static int busy, backs; static DateTime backAt; static Told fronts;

    // Chosen in the taskbar or with Alt+Tab?
    static bool ByUser(IntPtr last)
    {
        string was = Kind(last); if (was == "XamlExplorerHostIslandWindow" || was == "MultitaskingViewFrame" || was == "TaskSwitcherWnd" || GetAsyncKeyState(0x12) < 0) return true;
        Dot2 p; if (!GetCursorPos(out p)) return false; string under = Kind(GetAncestor(WindowFromPoint(p), 2));
        return under == "Shell_TrayWnd" || under == "Shell_SecondaryTrayWnd" || under == "TaskListThumbnailWnd" || under == "XamlExplorerHostIslandWindow";
    }

    // The window that was used before this one. Without one, the desktop.
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    static IntPtr Earlier(IntPtr h)
    {
        lock (place) foreach (var x in lately) if (x != h && !parked.ContainsKey(x) && IsWindowVisible(x) && !IsIconic(x)) return x; return GetShellWindow();
    }

    // Another window came to the front. When it is the hidden call and the user did not choose it, the keyboard goes back to where it was.
    static IntPtr lastFront, lastWas;
    public static void Fronted(IntPtr h, bool user)
    {
        string path = null; bool mine; Spot s; string why = "taskbar after " + Kind(lastWas);
        lock (place) { mine = parked.TryGetValue(h, out s); if (!mine) { if (IsWindowVisible(h) && !Kind(h).StartsWith("Shell_") && !Kind(h).StartsWith("XamlExplorer")) { lately.Remove(h); lately.Insert(0, h); if (lately.Count > 12) lately.RemoveAt(12); } return; } if (busy > 0) return; if (user && s.State == "call") path = s.Path; }
        if (path != null) { ThreadPool.QueueUserWorkItem(x => Show(path, why)); return; }
        if ((DateTime.Now - backAt).TotalSeconds > 10) { backAt = DateTime.Now; backs = 0; }
        if (backs++ < 4) SetForegroundWindow(Earlier(h)); // not for ever, when the app insists
    }

    // Decides about the windows that are put away, once in every round.
    static void Sort(Ringing r)
    {
        KeyValuePair<IntPtr, Spot>[] all; lock (place) { all = parked.ToArray(); keep.RemoveWhere(h => !IsWindowVisible(h)); known.RemoveWhere(h => !IsWindow(h)); }
        var now = DateTime.Now; bool off = !Prefs.On("calls");
        lock (place) foreach (var h in shown.Keys.ToArray()) if (!IsWindowVisible(h)) shown.Remove(h);
        foreach (var p in all)
        {
            var h = p.Key; var s = p.Value;
            if (off) { Return(h); continue; }
            if (!IsWindow(h)) { lock (place) parked.Remove(h); continue; }
            if (!IsWindowVisible(h)) { if (s.Seen != DateTime.MaxValue) Return(h); continue; } // closed by the app: nobody sees it go back
            if (s.Seen == DateTime.MaxValue) s.Seen = now;
            if (r != null && r.Window == h) continue;
            int count; bool on = s.State == "call" ? Live(h, out count) : Talking(h, out count);
            if (on && (s.State != "maybe" || (waiting && (now - answeredAt).TotalSeconds < 12))) { if (s.State != "ring") waiting = false; s.State = "call"; s.Quiet = DateTime.MaxValue; continue; }
            double age = (now - s.Seen).TotalSeconds;
            if (s.State == "maybe") { if (on || age > 3 || (count > 4 && age > 1.5)) { lock (place) known.Add(h); Return(h); } continue; }
            // It ended, and the app is still showing its last words. That stays away too, but not for ever.
            if (s.Quiet == DateTime.MaxValue) s.Quiet = now; else if ((now - s.Quiet).TotalSeconds > 60) { lock (place) known.Add(h); Return(h); }
        }
        lock (place) if (r == null && parked.Count == 0 && shown.Count == 0) talk = null;
    }

    // WhatsApp shrinks a call to a small floating window, which has only the microphone button.
    static bool Small(IntPtr h) { Box b; return IsWindowVisible(h) && !IsIconic(h) && GetWindowRect(h, out b) && b.R - b.L >= 150 && b.R - b.L < 300 && b.B - b.T >= 120 && b.B - b.T < 300; }
    public static bool Mini(string path) { IntPtr h = Mine(path); return h != IntPtr.Zero && Small(h); }
    static IntPtr Mine(string path)
    {
        lock (place) { foreach (var p in parked) if (p.Value.State == "call" && Same(p.Value.Path, path)) return p.Key; foreach (var p in shown) if (Same(p.Value, path)) return p.Key; } return Can(path) ? Windows(path).FirstOrDefault(Small) : IntPtr.Zero;
    }

    static bool Live(IntPtr h, out int count)
    {
        if (Talking(h, out count)) return true; bool small = Small(h);
        try
        {
            var kind = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox));
            foreach (AutomationElement e in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, kind)) if (e.Current.AutomationId == "MicMuteButton" || small && Regex.IsMatch(Plain(e.Current.Name), "^(un)?mute (mic|microphone)$", Any)) return true;
        }
        catch { }
        return false;
    }

    // Makes the small window big again with its own button, because only the big one has Camera and End call.
    public static bool Grow(string path) { var h = Mine(path); return h != IntPtr.Zero && Grow(h); }
    static readonly object growing = new object();
    static bool Grow(IntPtr h)
    {
        lock (growing)
        {
            if (!Small(h)) return false; Spot s; Box b; bool away;
            lock (place) { if (parked.TryGetValue(h, out s)) s.Hold = true; } // a hidden one has to be on the screen for the tap
            try
            {
                GetWindowRect(h, out b); away = b.L < -15000; if (away) { if (s == null) return false; Put(h, s.At); Thread.Sleep(60); }
                for (int n = 0; n < 2 && Small(h); n++) { if (!Tap(h)) break; for (int i = 0; i < 18 && Small(h); i++) Thread.Sleep(50); }
            }
            catch (Exception x) { Write("WhatsApp", "window", "make big " + x.GetType().Name); }
            finally { if (s != null) { lock (place) s.Hold = false; if (GetWindowRect(h, out b) && b.L != Away && parked.ContainsKey(h)) Move(h, b.T); } }
            GetWindowRect(h, out b); bool small = Small(h); if (!small) SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, 0x4013); Write("WhatsApp", "window", (small ? "stayed small " : "made big ") + (b.R - b.L) + "x" + (b.B - b.T)); return !small;
        }
    }

    // A touch in the middle of the small window, which is how WhatsApp makes it big. The mouse stays where it is.
    [StructLayout(LayoutKind.Sequential)] struct Finger
    {
        public int Type; public uint Id, Frame, Flags; public IntPtr Device, Target; public Dot2 At, AtHi, Raw, RawHi; public uint Time, History; public int Data; public uint Keys; public ulong Count; public int Change, Gap;
        public uint TouchFlags, Mask; public Box Contact, ContactRaw; public uint Orientation, Pressure;
    }
    [DllImport("user32.dll", SetLastError = true)] static extern bool InitializeTouchInjection(uint max, uint look);
    [DllImport("user32.dll", SetLastError = true)] static extern bool InjectTouchInput(uint count, [In] Finger[] all);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    static bool touch;
    static bool Tap(IntPtr h)
    {
        Box b; if (!GetWindowRect(h, out b)) return false; var p = new Dot2 { X = (b.L + b.R) / 2, Y = b.T + (b.B - b.T) * 42 / 100 };
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); // in front of the others, without taking the keyboard
        if (GetAncestor(WindowFromPoint(p), 2) != h) { Write("WhatsApp", "window", "small, something is in front of it"); return false; } // nothing else may be touched
        if (!touch && !(touch = InitializeTouchInjection(1, 3))) { Write("WhatsApp", "window", "no touch, error " + Marshal.GetLastWin32Error()); return false; }
        Dot2 was, now; GetCursorPos(out was);
        var f = new Finger { Type = 2, Flags = 0x10006, At = p, Mask = 1, Contact = new Box { L = p.X - 2, T = p.Y - 2, R = p.X + 2, B = p.Y + 2 } };
        bool ok = InjectTouchInput(1, new[] { f }); int error = ok ? 0 : Marshal.GetLastWin32Error(); Thread.Sleep(50); f.Flags = 0x40000; if (ok) InjectTouchInput(1, new[] { f });
        Thread.Sleep(40); GetCursorPos(out now); if (now.X == p.X && now.Y == p.Y && (was.X != p.X || was.Y != p.Y)) SetCursorPos(was.X, was.Y);
        if (!ok) Write("WhatsApp", "window", "touch failed, error " + error); return ok;
    }
    // Has the window a button to end the call?
    static bool Talking(IntPtr h, out int count)
    {
        count = 0;
        try
        {
            var ask = new CacheRequest(); ask.Add(AutomationElement.NameProperty); AutomationElementCollection all;
            using (ask.Activate()) all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            count = all.Count; foreach (AutomationElement e in all) if (Regex.IsMatch(Plain(e.Cached.Name), "^(end|leave|hang up)( (the|this))?( call)?$", Any)) return true;
        }
        catch { }
        return false;
    }
    // ---- the picture of who is calling ----

    static IntPtr faceOf; static byte[] face; static int looks;

    // Taken from the app's own window, only to show it. It is never saved.
    static byte[] Face(IntPtr h)
    {
        if (faceOf != h) { faceOf = h; face = null; looks = 0; }
        if (looks >= (face == null ? 8 : 4)) return face; // looks a few times, because the picture often loads a moment later
        looks++;
        try
        {
            Box w; if (!GetWindowRect(h, out w)) return face; int wide = w.R - w.L, high = w.B - w.T; if (wide < 80 || high < 60 || wide > 3000) return face;
            var ask = new CacheRequest(); ask.Add(AutomationElement.BoundingRectangleProperty); ask.Add(AutomationElement.ControlTypeProperty); AutomationElementCollection all;
            using (ask.Activate()) all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, Condition.TrueCondition);
            System.Windows.Rect best = System.Windows.Rect.Empty; double worth = 0; var seen = new List<string>();
            foreach (AutomationElement e in all)
            {
                var b = e.Cached.BoundingRectangle; if (b.IsEmpty || b.Width < 30 || b.Height < 30 || Math.Abs(b.Width - b.Height) > b.Width * 0.12 || b.Width > wide * 0.75) continue;
                var type = e.Cached.ControlType; seen.Add(type.ProgrammaticName.Replace("ControlType.", "") + " " + Math.Round(b.Width));
                bool picture = type == ControlType.Image, middle = Math.Abs(b.X + b.Width / 2 - w.L - wide / 2.0) < wide * 0.12 && b.Width >= 48 && type != ControlType.Button && type != ControlType.Text;
                double v = picture ? 10000 + b.Width : middle ? b.Width : 0; if (v > worth) { worth = v; best = b; }
            }
            if (looks == 1) Write("", "picture", (worth == 0 ? "none of " : worth > 9999 ? "image of " : "middle of ") + string.Join(", ", seen.Take(12)));
            if (worth == 0) return face;
            using (var whole = new System.Drawing.Bitmap(wide, high, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
            {
                using (var g = System.Drawing.Graphics.FromImage(whole)) { var dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc); if (!ok) return face; }
                var cut = System.Drawing.Rectangle.Intersect(new System.Drawing.Rectangle((int)Math.Round(best.X - w.L), (int)Math.Round(best.Y - w.T), (int)Math.Round(best.Width), (int)Math.Round(best.Height)), new System.Drawing.Rectangle(0, 0, wide, high));
                if (cut.Width < 24 || cut.Height < 24) return face;
                using (var part = whole.Clone(cut, whole.PixelFormat))
                {
                    int low = 255, top = 0; for (int i = 1; i < 12; i++) for (int j = 1; j < 12; j++) { var p = part.GetPixel(part.Width * i / 12, part.Height * j / 12); int l = (p.R + p.G + p.B) / 3; low = Math.Min(low, l); top = Math.Max(top, l); }
                    if (top - low < 10) return face; // one flat colour is not a picture
                    using (var m = new System.IO.MemoryStream()) { part.Save(m, System.Drawing.Imaging.ImageFormat.Png); face = m.ToArray(); }
                }
            }
        }
        catch (Exception x) { if (looks == 1) Write("", "picture", x.GetType().Name); }
        return face;
    }

    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    static readonly Regex apps = new Regex(@"^(whatsapp|discord|telegram|ms-?teams|teams|zoom|messenger|skype|signal|viber|slack|phoneexperiencehost)", Any), popups = new Regex("^shellexperiencehost$", Any);
    // "Ignore" is left out on purpose: Discord's friend requests have Accept and Ignore.
    static readonly Regex yes = new Regex(@"^(accept|answer|join)( (with|the|a|by))?( (voice|video|audio))?( call)?$", Any), no = new Regex(@"^(decline|reject|dismiss|hang up)( the)?( (voice|video|audio))?( call)?$", Any);
    static readonly Regex dull = new Regex(@"^(incoming|ringing|calling|is calling|whatsapp|discord|telegram|voice|video|audio|accept|answer|decline|reject|dismiss|join|call|now|mute|close|settings|end-to-end|microphone|camera|\W*\d|\W*$)", Any);
    static readonly Regex says = new Regex(@"^\W*(incoming( \w+){0,3} call|(is )?calling( you)?)\W*$", Any);

    static readonly Dictionary<IntPtr, DateTime> since = new Dictionary<IntPtr, DateTime>(); static bool begun;
    static readonly Dictionary<int, string> programs = new Dictionary<int, string>();
    static volatile Ringing noted; static DateTime notedAt, quietUntil; static readonly object one = new object();
    static readonly AutoResetEvent again = new AutoResetEvent(false);

    public static void Loop(Action<Ringing> show)
    {
        string last = ""; int misses = 0;
        while (true)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                Ringing r = null;
                if (Prefs.On("calls"))
                {
                    lock (one) r = Find();
                    var n = noted; if (n != null && (DateTime.Now - notedAt).TotalSeconds > 60) noted = n = null;
                    if (r == null) r = n; else if (n != null && r.Who == r.App) r.Who = n.Who;
                    if (DateTime.Now < quietUntil) r = null;
                }
                string plain = r == null ? "" : r.Key + "|" + r.Who + "|" + r.What + "|" + r.Buttons, key = plain + (r == null || r.Photo == null ? "" : "|" + r.Photo.Length);
                misses = r == null ? misses + 1 : 0;
                if (key != last && (r != null || misses > 1 || DateTime.Now < quietUntil)) { bool more = last.StartsWith(plain) && plain.Length > 0; last = key; show(r); if (r != null && !more) Write(r.App, "ring", r.Buttons ? "answer and decline found" : "only its message, no buttons"); }
                if (r != null) Park(r);
                lock (one) Sort(r);
                if (r == null && misses > 3) { faceOf = IntPtr.Zero; face = null; }
            }
            catch (Exception x) { string s = x.GetType().Name + x.StackTrace; if (s != told) { told = s; Write("island", "error", s); } }
            again.WaitOne((int)Math.Max(700, Math.Min(3000, clock.ElapsedMilliseconds * 12)));
        }
    }

    static string Program(int pid)
    {
        string s; if (programs.TryGetValue(pid, out s)) return s; if (programs.Count > 400) programs.Clear();
        try { using (var p = Process.GetProcessById(pid)) s = p.ProcessName; } catch { s = ""; }
        return programs[pid] = s;
    }

    static string told = "";

    static Ringing Find()
    {
        var here = new List<KeyValuePair<IntPtr, int>>();
        EnumWindows((h, x) =>
        {
            int pid, hidden; if (!IsWindowVisible(h)) return true; GetWindowThreadProcessId(h, out pid); string p = Program(pid);
            if (!apps.IsMatch(p) && !popups.IsMatch(p)) return true;
            if (DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0) return true;
            here.Add(new KeyValuePair<IntPtr, int>(h, pid)); return true;
        }, IntPtr.Zero);
        if (!begun) foreach (var w in here) { Box b; if (GetWindowRect(w.Key, out b) && b.L == Away) SetWindowPos(w.Key, IntPtr.Zero, 200, 120, 0, 0, 0x4015); } // left outside the screen when the island was stopped by force
        foreach (var h in since.Keys.ToArray()) if (!here.Any(x => x.Key == h)) since.Remove(h);
        HashSet<string> loud = null; Ringing found = null;
        foreach (var w in here)
        {
            string p = Program(w.Value); bool popup = popups.IsMatch(p), fresh = !since.ContainsKey(w.Key); if (fresh) since[w.Key] = begun ? DateTime.Now : DateTime.MinValue;
            // A window that was there before is only searched while its app makes a sound, as it does when it rings.
            if (!popup && noted == null && (DateTime.Now - since[w.Key]).TotalSeconds > 60)
            {
                if (loud == null) { loud = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (int id in Ears.Playing()) loud.Add(System.IO.Path.GetFileNameWithoutExtension(Owner.Path(id))); }
                if (!loud.Contains(p)) continue;
            }
            int count; AutomationElement a, d; if (!Pair(w.Key, out a, out d, out count)) { string s = Kind(w.Key) + ", buttons " + count + why; if (begun && !popup && (fresh || why.Length > 0) && s != told) { told = s; Write(p, "window", s); } continue; }
            if (found == null)
                try { found = Tell(w.Key, w.Value, p, popup, a, d); }
                catch (Exception x) { found = new Ringing { Window = w.Key, Buttons = true, Key = w.Key.ToString(), App = p.Split('.')[0], Who = p.Split('.')[0] }; if (told != x.GetType().Name) { told = x.GetType().Name; Write(p, "window", told + x.StackTrace); } }
        }
        begun = true; return found;
    }

    static string Kind(IntPtr h) { var s = new StringBuilder(80); GetClassName(h, s, 80); return s.ToString(); }

    // Without invisible characters and odd spaces, which some apps put in their names.
    static string Plain(string s) { return Regex.Replace(Regex.Replace(s ?? "", @"[\p{Cf}\p{Cc}]", ""), @"[\s\p{Z}]+", " ").Trim(); }
    static string why = "";

    // The two buttons, when the window has both.
    static bool Pair(IntPtr h, out AutomationElement a, out AutomationElement d, out int count)
    {
        a = d = null; count = 0; why = "";
        try
        {
            var ask = new CacheRequest(); ask.Add(AutomationElement.NameProperty); AutomationElementCollection all;
            using (ask.Activate()) all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            count = all.Count;
            foreach (AutomationElement e in all)
            {
                string n = Plain(e.Cached.Name); if (n.Length == 0 || n.Length > 40) continue;
                if (yes.IsMatch(n)) { if (a == null || Regex.IsMatch(a.Cached.Name ?? "", "video", Any)) a = e; } // a plain answer comes before one with the camera on
                else if (no.IsMatch(n)) d = e;
                else if (Regex.IsMatch(n, "^(accept|answer|decline|reject)", Any)) why += " unknown button of " + n.Length + " letters";
            }
        }
        catch (Exception x) { why = " " + x.GetType().Name; }
        return a != null && d != null;
    }

    static Ringing Tell(IntPtr h, int pid, string program, bool popup, AutomationElement a, AutomationElement d)
    {
        var r = new Ringing { Window = h, Buttons = true, Key = h.ToString() }; var words = new List<string>(); string who = "";
        try
        {
            var text = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text); var up = d;
            for (int i = 0; i < 7 && who.Length == 0; i++)
            {
                up = TreeWalker.ControlViewWalker.GetParent(up); if (up == null || up == AutomationElement.RootElement) break;
                words = up.FindAll(TreeScope.Descendants, text).Cast<AutomationElement>().Take(40).Select(e => Plain(e.Current.Name)).ToList();
                if (popup) { var app = words.FirstOrDefault(x => apps.IsMatch(x)); if (app != null) program = app; }
                who = words.FirstOrDefault(x => x.Length < 60 && !dull.IsMatch(x)) ?? "";
            }
        }
        catch { }
        var c = new Call();
        if (!popup) c.Key = Owner.Path(pid);
        else if (apps.IsMatch(program)) foreach (var p in Process.GetProcesses()) using (p) if (c.Key.Length == 0 && p.ProcessName.StartsWith(program, StringComparison.OrdinalIgnoreCase)) c.Key = Owner.Path(p.Id);
        if (c.Key.Length > 0) { c.Exe = System.IO.Path.GetFileName(c.Key); Uses.Describe(c); }
        r.App = c.Name.Length > 0 ? c.Name : "Call"; r.Icon = c.Icon; r.Path = c.Key; r.Id = c.Exe; r.Who = who.Length > 0 ? who : r.App;
        r.What = words.Any(x => Regex.IsMatch(x, @"\bvideo\b", Any)) ? "Incoming video call" : "Incoming call";
        Box size; if (!popup && GetWindowRect(h, out size)) { r.Small = size.R - size.L <= 640 && size.B - size.T <= 700; if (r.Small) r.Photo = Face(h); }
        return r;
    }

    // A message that says somebody is calling. It is shown as a call instead of as a message.
    public static bool Heard(Note n)
    {
        if (!Prefs.On("calls") || !(says.IsMatch(n.Body.Split('\n')[0]) || says.IsMatch(n.Title))) return false;
        bool named = !says.IsMatch(n.Title) && n.Title.Length > 0;
        notedAt = DateTime.Now; noted = new Ringing { Key = "note" + n.Id, Note = n.Id, App = n.App, Id = n.AppId, Icon = n.Icon, Who = named ? n.Title : n.Body.Length > 0 && !says.IsMatch(n.Body) ? n.Body.Split('\n')[0] : n.App, What = Regex.IsMatch(n.Title + n.Body, @"\bvideo\b", Any) ? "Incoming video call" : "Incoming call" };
        again.Set(); return true;
    }

    public static void Gone(uint id) { var n = noted; if (n != null && n.Note == id) { noted = null; again.Set(); } }

    public static void Press(Ringing r, bool answer)
    {
        quietUntil = DateTime.Now.AddSeconds(3); noted = null; var front = GetForegroundWindow(); if (answer) { talk = r; answeredAt = DateTime.Now; waiting = true; }
        ThreadPool.QueueUserWorkItem(x =>
        {
            string kind = answer ? "answer" : "decline";
            if (!r.Buttons) { if (answer) Apps.Front(r.Id, r.Path); Write(r.App, kind, answer ? "app opened" : "hidden here only"); return; }
            bool done = false; var clock = Stopwatch.StartNew(); string how = "";
            lock (one)
                try
                {
                    AutomationElement a, d; int count; object p; // looked up again right before the press
                    if (!Pair(r.Window, out a, out d, out count)) { Write(r.App, kind, "it had already stopped ringing"); return; }
                    var e = answer ? a : d; how = e.Current.FrameworkId;
                    if (e.TryGetCurrentPattern(InvokePattern.Pattern, out p)) ((InvokePattern)p).Invoke(); else how += " cannot be pressed";
                    while (!done && clock.ElapsedMilliseconds < 2500) { Thread.Sleep(120); done = !IsWindowVisible(r.Window) || !Pair(r.Window, out a, out d, out count); }
                }
                catch (Exception error) { how += " " + error.GetType().Name; try { done = !IsWindowVisible(r.Window); } catch { } }
            Write(r.App, kind, how + (done ? " worked, " : " changed nothing, ") + clock.ElapsedMilliseconds + " ms");
            if (!done) lock (place) { keep.Add(r.Window); Return(r.Window); } // for answering there
            else if (answer) { lock (place) { Spot s; if (parked.TryGetValue(r.Window, out s)) s.State = "call"; } answeredAt = DateTime.Now; Interlocked.Increment(ref busy); After(front); if (r.What.Contains("video")) Show(r.Path, "video call"); } // typing goes on where it was; a video call is for looking at
            if (!done) { if (answer) Apps.Front(r.Id, r.Path); quietUntil = DateTime.MinValue; } // still ringing: it comes back, and the app is opened for answering there
            again.Set();
        });
    }

    static void Write(string app, string kind, string what) { Desk.Record(app, kind, what); }
}