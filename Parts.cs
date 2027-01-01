// The pieces the control centre is made of.
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

// The volume of the speakers or headphones in use.
static class Sound
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class Finder { } // the only one: a second class for the same thing in Windows clashes with it
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFinder { [PreserveSig] int All(int flow, int mask, out IntPtr list); [PreserveSig] int Default(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        [PreserveSig] int Watch(IntPtr p); [PreserveSig] int Unwatch(IntPtr p); [PreserveSig] int Channels(out int n);
        [PreserveSig] int SetDb(float v, ref Guid c); [PreserveSig] int Set(float v, ref Guid c);
        [PreserveSig] int GetDb(out float v); [PreserveSig] int Get(out float v);
        [PreserveSig] int SetChannelDb(uint n, float v, ref Guid c); [PreserveSig] int SetChannel(uint n, float v, ref Guid c);
        [PreserveSig] int GetChannelDb(uint n, out float v); [PreserveSig] int GetChannel(uint n, out float v);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, ref Guid c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
    }
    static IVolume volume; static DateTime found; static Guid none = Guid.Empty;

    static IVolume Now()
    {
        if (volume != null && (DateTime.Now - found).TotalSeconds < 3) return volume; // looks again, in case headphones were plugged in
        found = DateTime.Now; volume = null;
        try
        {
            IDevice d; object o; var id = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            if (((IFinder)new Finder()).Default(0, 1, out d) == 0 && d.Activate(ref id, 23, IntPtr.Zero, out o) == 0) volume = (IVolume)o;
        }
        catch { }
        return volume;
    }
    // The microphones in use: the usual one and the one for calls. Muting here mutes them for every app.
    static IEnumerable<IVolume> Mics()
    {
        foreach (int role in new[] { 0, 2 })
        {
            IVolume v = null;
            try { IDevice d; object o; var id = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A"); if (((IFinder)new Finder()).Default(1, role, out d) == 0 && d.Activate(ref id, 23, IntPtr.Zero, out o) == 0) v = (IVolume)o; } catch { }
            if (v != null) yield return v;
        }
    }
    public static bool MicMuted() { bool m = false; foreach (var v in Mics()) { bool x; if (v.GetMute(out x) == 0 && x) m = true; } return m; }
    public static void MicMute(bool on) { foreach (var v in Mics()) v.SetMute(on, ref none); }

    public static bool Read(out double level, out bool mute)
    {
        level = 0; mute = false; float f; var v = Now();
        if (v == null || v.Get(out f) != 0) return false;
        v.GetMute(out mute); level = f; return true;
    }
    public static void Set(double level) { var v = Now(); if (v != null) { v.Set((float)Math.Max(0, Math.Min(1, level)), ref none); if (level > 0) v.SetMute(false, ref none); } }
    public static void Mute(bool on) { var v = Now(); if (v != null) v.SetMute(on, ref none); }
}

// The brightness of the laptop's own screen. Windows answers slowly here, so it is asked on its own thread.
static class Lamp
{
    static readonly AutoResetEvent go = new AutoResetEvent(false);
    static volatile int want = -1;
    static bool started;
    static Action<double> told;

    static ManagementEventWatcher eye;

    // Windows reports every change of brightness itself, so nothing has to be asked over and over.
    public static void Watch(Action<double> tell)
    {
        ThreadPool.QueueUserWorkItem(x =>
        {
            try
            {
                eye = new ManagementEventWatcher(new ManagementScope(@"root\wmi"), new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
                eye.EventArrived += (s, e) => { try { tell((byte)e.NewEvent["Brightness"] / 100.0); } catch { } };
                eye.Start();
            }
            catch { }
        });
    }

    public static void Ask(Action<double> tell)
    {
        told = tell;
        if (!started) { started = true; new Thread(Work) { IsBackground = true }.Start(); }
        go.Set();
    }
    public static void Set(double level) { want = (int)Math.Round(Math.Max(0.03, Math.Min(1, level)) * 100); go.Set(); }

    static void Work()
    {
        while (true)
        {
            go.WaitOne();
            try
            {
                int w = want; want = -1;
                if (w >= 0)
                    foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods").Get()) { o.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, (byte)w }); break; }
                else
                    foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness").Get()) { told((byte)o["CurrentBrightness"] / 100.0); break; }
            }
            catch { told(-1); }
        }
    }
}

static class Load
{
    [StructLayout(LayoutKind.Sequential)] struct Memory { public int Size, Used; public ulong A, B, C, D, E, F, G; }
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
    static long idle0, all0;
    public static double Cpu()
    {
        long i, k, u; if (!GetSystemTimes(out i, out k, out u)) return 0;
        long all = k + u; double r = all > all0 ? 1 - (double)(i - idle0) / (all - all0) : 0;
        idle0 = i; all0 = all; return Math.Max(0, Math.Min(1, r));
    }
    public static double Ram() { var m = new Memory { Size = 64 }; return GlobalMemoryStatusEx(ref m) ? m.Used / 100.0 : 0; }
}

// A thick slider with its sign inside, like the ones on an iPhone.
class Slide : FrameworkElement
{
    readonly TextBlock sign = new TextBlock { FontFamily = Ui.Signs, FontSize = 15 };
    public Action<double> Moved;
    public bool Held;
    double level; string shown = "";
    public Slide() { Height = 42; Cursor = Cursors.Hand; }
    public void Show(double v, string s) { if (Held) { shown = s; InvalidateVisual(); return; } if (Math.Abs(v - level) < 0.002 && s == shown) return; level = v; shown = s; InvalidateVisual(); }

    void Take(MouseEventArgs e) { level = Math.Max(0, Math.Min(1, e.GetPosition(this).X / Math.Max(1, ActualWidth))); InvalidateVisual(); if (Moved != null) Moved(level); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Held = true; CaptureMouse(); Take(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Held) Take(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Held = false; ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { Held = false; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; var box = new RectangleGeometry(new Rect(0, 0, w, h), 16, 16);
        dc.PushClip(box);
        dc.DrawRectangle(Ui.White(0.17), null, new Rect(0, 0, w, h));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w * level, h))); dc.DrawRectangle(Tone.Mix(Tone.Violet, Tone.Pink, 0), null, new Rect(0, 0, w, h)); dc.Pop();
        dc.Pop();
        var t = new FormattedText(shown, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Signs, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 17, Brushes.White);
        dc.DrawText(t, new Point(14, (h - t.Height) / 2));
    }
}

// A ring that fills up, like the activity rings on a watch.
class Ring : FrameworkElement
{
    readonly Color colour; double level; string text = "";
    public Ring(Color c) { colour = c; Width = Height = 42; }
    public void Show(double v, string s) { if (s == text && Math.Abs(v - level) < 0.004) return; level = v; text = s; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        double r = 18.5; var c = new Point(21, 21); double a = Math.Max(0.02, Math.Min(0.999, level)) * Math.PI * 2;
        dc.DrawEllipse(null, new Pen(Ui.Paint(56, colour.R, colour.G, colour.B), 4.6), c, r, r);
        var g = new StreamGeometry();
        using (var x = g.Open()) { x.BeginFigure(new Point(21, 21 - r), false, false); x.ArcTo(new Point(21 + r * Math.Sin(a), 21 - r * Math.Cos(a)), new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false); }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(colour), 4.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        var t = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Face, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 11.5, Brushes.White);
        dc.DrawText(t, new Point(21 - t.Width / 2, 21 - t.Height / 2));
    }
}

// The small battery ring next to the time.
class Cell : FrameworkElement
{
    double level = -1; bool plugged;
    public Cell() { Width = Height = 16; VerticalAlignment = VerticalAlignment.Center; }
    public void Show(double v, bool p) { if (v == level && p == plugged) return; level = v; plugged = p; InvalidateVisual(); }
    protected override void OnRender(DrawingContext dc)
    {
        var tone = level <= 0.2 && !plugged ? Color.FromRgb(0xFF, 0x45, 0x3A) : Color.FromRgb(0x34, 0xC7, 0x59);
        double r = 6.6; var c = new Point(8, 8); double a = Math.Max(0.03, Math.Min(0.999, level)) * Math.PI * 2;
        dc.DrawEllipse(null, new Pen(Ui.Paint(80, tone.R, tone.G, tone.B), 2.6), c, r, r);
        var g = new StreamGeometry();
        using (var x = g.Open()) { x.BeginFigure(new Point(8, 8 - r), false, false); x.ArcTo(new Point(8 + r * Math.Sin(a), 8 - r * Math.Cos(a)), new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false); }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(tone), 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }
}

// Wi-Fi and Bluetooth. Each is 1 when on, 0 when off and -1 when it cannot be reached.
static class Air
{
    static readonly object one = new object();

    static Radio Find(RadioKind kind) { foreach (var r in Program.Wait(Radio.GetRadiosAsync())) if (r.Kind == kind) return r; return null; }
    static int State(RadioKind kind) { var r = Find(kind); return r == null ? -1 : r.State == RadioState.On ? 1 : 0; }

    public static void Read(Action<int, int, string> tell) { ThreadPool.QueueUserWorkItem(x => { lock (one) Tell(tell); }); }

    static void Tell(Action<int, int, string> tell)
    {
        int w = -1, b = -1; string net = "";
        try { w = State(RadioKind.WiFi); b = State(RadioKind.Bluetooth); } catch { }
        try { var p = NetworkInformation.GetInternetConnectionProfile(); if (p != null) net = p.IsWlanConnectionProfile ? p.ProfileName ?? "" : "On"; } catch { }
        tell(w, b, net);
    }

    public static void Flip(bool wifi, Action<int, int, string> tell)
    {
        ThreadPool.QueueUserWorkItem(x =>
        {
            lock (one)
            {
                try
                {
                    Program.Wait(Radio.RequestAccessAsync());
                    var r = Find(wifi ? RadioKind.WiFi : RadioKind.Bluetooth);
                    if (r != null) Program.Wait(r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On));
                }
                catch { }
                Tell(tell);
            }
        });
    }
}

// A wide button with its state written under its name. The right button of the mouse opens its page in Windows Settings.
class Wide : Border
{
    readonly Border face; readonly TextBlock sign, state; 
    public Wide(string s, string name, Action act, Action more)
    {
        CornerRadius = new CornerRadius(18); Background = Brushes.Transparent; Padding = new Thickness(6, 0, 6, 0); Cursor = Cursors.Hand;
        sign = new TextBlock { Text = s, FontFamily = Ui.Signs, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        face = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), VerticalAlignment = VerticalAlignment.Center, Child = sign, Margin = new Thickness(0, 0, 10, 0) };
        var t = Ui.Text(13, 1, true); t.Text = name; state = Ui.Text(11.5, 0.62, false);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(t); words.Children.Add(state);
        var d = new DockPanel(); DockPanel.SetDock(face, Dock.Left); d.Children.Add(face); d.Children.Add(words); Child = d;
        Show(-2, "");
        MouseEnter += (x, e) => face.Opacity = 0.85; MouseLeave += (x, e) => face.Opacity = 1;
        MouseLeftButtonUp += (x, e) => { e.Handled = true; state.Text = "\u2026"; act(); };
        MouseRightButtonUp += (x, e) => { e.Handled = true; more(); };
    }
    public void Show(int on, string words)
    {
        face.Background = on == 1 ? Tone.Warm : Ui.White(0.14); sign.Foreground = on == 1 ? Brushes.White : Ui.White(0.7);
        state.Text = words ?? (on == 1 ? "On" : on == 0 ? "Off" : "Not available");
    }
}

// A round button with a word under it.
class Dot : StackPanel
{
    readonly Border face; readonly TextBlock sign, word;
    readonly Color tone;
    public Dot(string s, string w, int rgb, Action act)
    {
        tone = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        Cursor = Cursors.Hand; Background = Brushes.Transparent;
        sign = new TextBlock { Text = s, FontFamily = Ui.Signs, FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        face = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = Ui.White(0.13), Child = sign };
        word = Ui.Text(11, 0.78, false); word.Text = w; word.HorizontalAlignment = HorizontalAlignment.Center; word.Margin = new Thickness(0, 4, 0, 0);
        Children.Add(face); Children.Add(word);
        Tone.Feel(this, lit => face.Opacity = lit ? 0.8 : 1);
        MouseLeftButtonUp += (x, e) => { e.Handled = true; act(); };
    }
    public void Show(string s, string w, bool on)
    {
        sign.Text = s; word.Text = w;
        face.Background = on ? new SolidColorBrush(tone) : Ui.White(0.13);
    }
}
