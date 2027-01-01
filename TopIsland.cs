// TopIsland: a floating glass island at the top centre of the screen.
//   Idle     the time                    (pure black and attached to the top edge, unless Settings says otherwise)
//   Pointed at   the control centre: sliders, rings, calendar or player, timer, recent messages, buttons
//   Running      while music, a video, the camera or a call is on, pointing at it shows the controls for that instead
//   Music    cover and moving bars
//   Message  grows sideways into one slim line; point at it to read more, click to open the app
// Settings: right-click the island while it shows something, or start TopIsland.exe again.
// No network use. Only the choices made in Settings are saved (settings.txt next to the program).
// The glass is made from a blurred picture of the screen behind the island. That picture stays in
// memory only. To keep the island out of its own picture it is left out of all screenshots.
// Stop it with:  TopIsland.exe --quit     See a sample with:  TopIsland.exe --demo
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

class Note
{
    public string App = "", AppId = "", Title = "", Body = "", Sign = "", Path = ""; public uint Id; public bool Done;
    public byte[] Icon;
}

class Song
{
    public string Title = "", Artist = "", Source = "";
    public bool Playing;
    public byte[] Cover;
}

// What is chosen in Settings.
static class Prefs
{
    static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.txt");
    static readonly Dictionary<string, string> all = new Dictionary<string, string>
    {
        { "look", "Black" }, { "tint", "Balanced" }, { "shape", "Notch" }, { "size", "Medium" }, { "idle", "Full" }, { "hover", "on" }, { "volume", "on" }, { "brightness", "on" }, { "calls", "on" }, { "follow", "on" }, { "movies", "on" }, { "devices", "on" }, { "downloads", "on" }, { "internet", "on" }, { "caps", "on" }, { "stay", "6 s" },
        { "messages", "on" }, { "private", "off" }, { "music", "on" }, { "battery", "on" }
    };
    static Prefs()
    {
        try
        {
            foreach (var l in File.ReadAllLines(file))
            {
                int i = l.IndexOf('=');
                if (i > 0 && all.ContainsKey(l.Substring(0, i))) all[l.Substring(0, i)] = l.Substring(i + 1);
            }
        }
        catch { }
    }
    public static string Get(string k) { lock (all) return all[k]; }
    public static bool On(string k) { return Get(k) == "on"; }
    public static void Set(string k, string v)
    {
        lock (all) { all[k] = v; try { File.WriteAllLines(file, all.Select(x => x.Key + "=" + x.Value)); } catch { } }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoStart
    {
        get { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("TopIsland") != null; }
        set
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                if (value) k.SetValue("TopIsland", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\""); else k.DeleteValue("TopIsland", false);
        }
    }
}

static class Ui
{
    public static SolidColorBrush Paint(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
    public static SolidColorBrush White(double a) { return Paint((byte)(a * 255), 255, 255, 255); }
    public static TextBlock Text(double size, double strength, bool strong)
    {
        return new TextBlock { FontSize = size, Foreground = White(strength), FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
    }
    public static readonly FontFamily Face = new FontFamily("Segoe UI Variable Text, Segoe UI, Nirmala UI");
    public static readonly FontFamily Signs = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
}

// Moves like something with weight: quick start, a very small overshoot, soft stop.
class Spring : IEasingFunction
{
    public double Ease(double t) { return t >= 1 ? 1 : 1 - Math.Exp(-8 * t) * (Math.Cos(7.06 * t) + 1.133 * Math.Sin(7.06 * t)); }
}

// The island's body: shadow, glass, sheen and a thin light edge.
class Shell : FrameworkElement
{
    public const double W = 480, H = 580, Gap = 8, Ear = 8;
    public BitmapSource Glass;
    public double Light;
    static readonly Pen rim = Edge(0.62, 0.12, 0.34), faint = Edge(0.20, 0.07, 0.12), glow = Line(3, 0.05), hair = Line(1, 0.11);
    static readonly Brush sheen = Sheen();

    static Pen Line(double w, double a) { var p = new Pen(Ui.White(a), w); p.Freeze(); return p; }
    static Pen Edge(double a, double b, double c)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0.1, 0), EndPoint = new Point(0.9, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 255), 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(b * 255), 255, 255, 255), 0.5));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(c * 255), 255, 255, 255), 1));
        var p = new Pen(g, 1); p.Freeze(); return p;
    }
    static Brush Sheen()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(44, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(8, 255, 255, 255), 0.45));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.75));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 255, 255), 1));
        g.Freeze(); return g;
    }

    static Geometry Shape(double w, double h, double grow, bool floating)
    {
        double r = Math.Max(1, Math.Min(26, h / 2) + grow);
        if (floating) return new RectangleGeometry(new Rect(-grow, -grow, w + grow * 2, h + grow * 2), r, r);
        double e = Ear; r = Math.Min(28, (h - e) * 0.66);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, 0), true, true);
            c.ArcTo(new Point(e, e), new Size(e, e), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new Point(e, h - r), true, true);
            c.ArcTo(new Point(e + r, h), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(w - e - r, h), true, true);
            c.ArcTo(new Point(w - e, h - r), new Size(r, r), 0, false, SweepDirection.Counterclockwise, true, true);
            c.LineTo(new Point(w - e, e), true, true);
            c.ArcTo(new Point(w, 0), new Size(e, e), 0, false, SweepDirection.Clockwise, true, true);
        }
        return g;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 30 || h < 12) return;
        bool floating = Prefs.Get("shape") == "Floating", glass = Prefs.Get("look") == "Glass" && Glass != null;
        if (floating)
        {
            var dark = Ui.Paint(5, 0, 0, 0);
            dc.PushTransform(new TranslateTransform(0, 3));
            for (int i = 1; i <= 11; i++) dc.DrawGeometry(dark, null, Shape(w, h, i * 0.9, true));
            dc.Pop();
        }
        var g = Shape(w, h, 0, floating);
        if (!glass)
        {
            if (!floating && h > 50) // a soft shadow once it is open
            {
                var soft = Ui.Paint(7, 0, 0, 0);
                for (int i = 1; i <= 16; i++) dc.DrawGeometry(soft, null, new RectangleGeometry(new Rect(Ear - i, -60, w - Ear * 2 + i * 2, h + 60 + i * 1.2), 28 + i, 28 + i));
            }
            dc.DrawGeometry(Brushes.Black, floating ? null : hair, g);
        }
        if (!glass) { if (floating) dc.DrawGeometry(null, faint, Shape(w, h, -0.5, true)); return; }

        var behind = new ImageBrush(Glass) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(-(W - w) / 2, floating ? -Gap : 0, W, H), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(behind, BitmapScalingMode.HighQuality);
        dc.DrawGeometry(behind, null, g);
        // The brighter the screen behind it, the darker the glass, so the white text stays readable.
        string t = Prefs.Get("tint");
        double tint = (t == "Clear" ? 0.18 : t == "Dark" ? 0.55 : 0.34) + Light * (t == "Clear" ? 0.36 : t == "Dark" ? 0.22 : 0.30);
        dc.DrawGeometry(Ui.Paint((byte)(tint * 255), 10, 10, 14), null, g);
        dc.DrawGeometry(sheen, null, g);
        if (floating)
        {
            dc.DrawGeometry(null, glow, Shape(w, h, -2, true));
            dc.DrawGeometry(null, rim, Shape(w, h, -0.5, true));
        }
    }
}

// Takes a small blurred picture of what is behind the island.
class Backdrop
{
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, X, Y, Used, Important, Extra; }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Info i, uint use, out IntPtr bits, IntPtr s, uint o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint op);

    const int W = 80, H = 97;
    readonly IntPtr dc, bits;
    readonly byte[] raw = new byte[W * H * 4], last = new byte[W * H * 4];
    bool any;
    public double Light;

    public Backdrop()
    {
        var i = new Info { Size = 40, Width = W, Height = -H, Planes = 1, Bits = 32 };
        dc = CreateCompatibleDC(IntPtr.Zero);
        SelectObject(dc, CreateDIBSection(dc, ref i, 0, out bits, IntPtr.Zero, 0));
        SetStretchBltMode(dc, 4);
    }

    // Returns null when nothing behind the island has changed.
    public BitmapSource Take(Int32Rect area)
    {
        var screen = GetDC(IntPtr.Zero);
        bool ok = StretchBlt(dc, 0, 0, W, H, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020);
        ReleaseDC(IntPtr.Zero, screen);
        if (!ok) return null;
        Marshal.Copy(bits, raw, 0, raw.Length);
        bool same = any;
        for (int i = 0; same && i < raw.Length; i++) if (Math.Abs(raw[i] - last[i]) > 2) same = false;
        if (same) return null;
        any = true; Buffer.BlockCopy(raw, 0, last, 0, raw.Length);

        var a = new float[raw.Length]; var b = new float[raw.Length];
        for (int i = 0; i < raw.Length; i++) a[i] = raw[i];
        for (int pass = 0; pass < 2; pass++) { Box(a, b, W, H, 4, W * 4); Box(b, a, H, W, W * 4, 4); }
        var px = new byte[raw.Length]; double sum = 0; int count = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            float l = a[i] * 0.11f + a[i + 1] * 0.59f + a[i + 2] * 0.3f;
            for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Max(0, Math.Min(255, l + (a[i + c] - l) * 1.7f)); // richer colours, like real glass
            px[i + 3] = 255;
            int x = i / 4 % W, y = i / 4 / W;
            if (x > W / 4 && x < W * 3 / 4 && y < H / 8) { sum += l; count++; }
        }
        Light = sum / count / 255;
        var s = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgr32, null, px, W * 4);
        s.Freeze();
        return s;
    }

    static void Box(float[] from, float[] to, int n, int lines, int step, int next)
    {
        const int R = 2;
        for (int l = 0; l < lines; l++)
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < n; i++)
                {
                    float s = 0;
                    for (int k = -R; k <= R; k++) s += from[l * next + Math.Max(0, Math.Min(n - 1, i + k)) * step + c];
                    to[l * next + i * step + c] = s / (R * 2 + 1);
                }
    }
}

// A rounded picture, a sign, or the first letter when there is no picture.
class Badge : Border
{
    readonly Image image = new Image { Stretch = Stretch.Uniform };
    readonly TextBlock letter;
    readonly double size;
    public Badge(double size, double radius)
    {
        this.size = size; Width = Height = size; CornerRadius = new CornerRadius(radius); VerticalAlignment = VerticalAlignment.Center;
        letter = Ui.Text(size * 0.48, 1, true);
        letter.HorizontalAlignment = HorizontalAlignment.Center; letter.VerticalAlignment = VerticalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var g = new Grid(); g.Children.Add(image); g.Children.Add(letter); Child = g;
    }
    public void Logo(Note n)
    {
        string name = n.App.Length > 0 ? n.App : n.Title;
        var p = n.Sign.Length > 0 ? null : Pictures.Load(n.Icon, true);
        image.Source = p; image.Width = image.Height = size > 24 ? size * 0.64 : size;
        letter.FontFamily = n.Sign.Length > 0 ? Ui.Signs : Ui.Face;
        letter.Text = n.Sign.Length > 0 ? n.Sign : p == null && name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "";
        Background = n.Sign.Length > 0 ? (n.App == "Low" ? Ui.Paint(255, 0xFF, 0x45, 0x3A) : Ui.Paint(255, 0x34, 0xC7, 0x59)) : p == null ? Ui.Paint(255, 0x5E, 0x5C, 0xE6) : size > 24 ? Ui.White(0.14) : Brushes.Transparent;
    }
    public void Cover(ImageSource p)
    {
        letter.Text = p == null ? "\u266A" : "";
        Background = p == null ? Ui.White(0.18) : (Brush)new ImageBrush(p) { Stretch = Stretch.UniformToFill };
    }
}

static class Pictures
{
    public static BitmapSource Load(byte[] data, bool trim)
    {
        if (data == null || data.Length == 0) return null;
        try
        {
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad;
            if (!trim) b.DecodePixelWidth = 140;
            b.StreamSource = new MemoryStream(data); b.EndInit(); b.Freeze();
            return trim ? Trim(b) : b;
        }
        catch { return null; }
    }

    // Cuts away the empty margin that many app logos have.
    static BitmapSource Trim(BitmapSource source)
    {
        var f = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = f.PixelWidth, h = f.PixelHeight, l = w, t = h, r = -1, b = -1;
        var px = new byte[w * h * 4];
        f.CopyPixels(px, w * 4, 0);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[(y * w + x) * 4 + 3] > 24) { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
        if (r < l) return source;
        var cut = new CroppedBitmap(f, new Int32Rect(l, t, r - l + 1, b - t + 1));
        cut.Freeze();
        return cut;
    }

    // A bright colour taken from a cover.
    public static Brush Tint(BitmapSource p)
    {
        if (p == null) return Brushes.White;
        try
        {
            var f = new FormatConvertedBitmap(new TransformedBitmap(p, new ScaleTransform(8.0 / p.PixelWidth, 8.0 / p.PixelHeight)), PixelFormats.Bgra32, null, 0);
            int w = f.PixelWidth, h = f.PixelHeight; var px = new byte[w * h * 4]; f.CopyPixels(px, w * 4, 0);
            double r = 0, g = 0, b = 0;
            for (int i = 0; i < px.Length; i += 4) { b += px[i]; g += px[i + 1]; r += px[i + 2]; }
            double k = 245 / Math.Max(1, Math.Max(r, Math.Max(g, b)));
            return Ui.Paint(255, (byte)(60 + r * k * 0.76), (byte)(60 + g * k * 0.76), (byte)(60 + b * k * 0.76));
        }
        catch { return Brushes.White; }
    }
}

// The small moving bars.
class Beat : StackPanel
{
    bool moving;
    public Beat(double height)
    {
        Orientation = Orientation.Horizontal; VerticalAlignment = VerticalAlignment.Center; Height = height;
        for (int i = 0; i < 5; i++)
            Children.Add(new Border { Width = 2.4, Height = height, CornerRadius = new CornerRadius(1.2), Margin = new Thickness(1, 0, 1, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 0.2) });
    }
    public void Colour(Brush b) { foreach (Border x in Children) x.Background = b; }
    public void Run(bool on)
    {
        if (on == moving) return;
        moving = on;
        int[] speed = { 410, 330, 470, 360, 440 };
        for (int i = 0; i < Children.Count; i++)
        {
            var s = (ScaleTransform)((Border)Children[i]).RenderTransform;
            if (!on) { s.BeginAnimation(ScaleTransform.ScaleYProperty, null); continue; }
            var a = new DoubleAnimation(0.22, i == 2 ? 1 : 0.8, TimeSpan.FromMilliseconds(speed[i])) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 90), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            Timeline.SetDesiredFrameRate(a, 20);
            s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }
}

class Island : Window
{
    [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct Power { public byte Line, Flag, Percent, Saver; public int Life, Full; }
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Power p);
    [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Spot p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr x);

    const double IdleH = 30, LineH = 40, MaxLine = 360, FullW = 360, HubW = 430, Side = 16;
    public Action<int> Control; // -1 previous, 0 play or pause, 1 next
    public Action Settings;
    public static bool Test; // for checking the look: one still picture behind the glass, and visible in screenshots

    readonly Queue<Note> queue = new Queue<Note>();
    readonly Grid stage = new Grid { Width = Shell.W, Height = Shell.H }, notch = new Grid();
    readonly Shell shell = new Shell();
    readonly DispatcherTimer hold = new DispatcherTimer();
    readonly List<FrameworkElement> layers = new List<FrameworkElement>();
    readonly Spring spring = new Spring();

    readonly TextBlock clock, lineTitle, lineBody, fullTitle, fullBody, songTitle, songArtist, play, gone, left;
    readonly Badge lineBadge = new Badge(22, 6.5), fullBadge = new Badge(42, 11), smallCover = new Badge(20, 6), bigCover = new Badge(56, 13);
    readonly Beat smallBeat = new Beat(14), bigBeat = new Beat(18);
    readonly FrameworkElement music, line, full, player, idle, hud, hub;
    readonly TextBlock idleTime, musicTime, countdown, bigTime, bigDate, hudSign, hudText;
    readonly Cell cell = new Cell();
    readonly Border hudFill;
    readonly Grid week = new Grid { Height = 48, Margin = new Thickness(0, 14, 0, 2) };
    readonly Tall volume = new Tall(Tone.Violet, Tone.Pink), light = new Tall(Tone.Pink, Tone.Orange);
    readonly Arc battery = new Arc(Tone.Green, Color.FromRgb(0x9B, 0xEE, 0x5A)), cpu = new Arc(Tone.Orange, Color.FromRgb(0xFF, 0xC0, 0x4A)), ram = new Arc(Tone.Pink, Tone.Violet);
    readonly StackPanel minutes = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 12, 0, 0) }, latest = new StackPanel();
    readonly List<Note> recent = new List<Note>();
    FrameworkElement live, callRow, callTile, callDots, songDots; Badge callBadge = new Badge(44, 12); TextBlock callName, callWhat, callTime, rowTime, rowSpent, camSign, micSign; Dot chatDot, micDot, soundDot, deafDot, camDot, leaveDot; Slide loud = new Slide();
    Call call; bool wide; FrameworkElement hudBar; int caps = -1;
    Call anyCall; string callHome = "", songHome = ""; bool songHere; int beat; TextBlock bigHalf; readonly List<Dot> openers = new List<Dot>();
    Btn mute, timer; Wide wifi, blue; double lastLight = -1;
    TextBlock bigDay, idleDay; Border songTile; int lastPercent = -1;
    DateTime ends = DateTime.MinValue, hudUntil, entered = DateTime.MaxValue, leftAt = DateTime.MaxValue;
    double lastLevel = -1; bool lastMute, shut;
    readonly Border done;
    Ringing ringing; FrameworkElement ringRow; readonly Badge ringBadge = new Badge(28, 14), ringLogo = new Badge(13, 4); TextBlock ringWho, ringSign; Border ringNo, ringYes, ringMark;

    Note current;
    Song song;
    DateTime pausedAt;
    double position, length;
    bool over;
    int plugged = -1;
    IntPtr handle;
    volatile bool wantGlass; bool canGlass;
    Int32Rect area;

    public Island()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
        Title = "TopIsland"; FontFamily = Ui.Face; Top = 0;

        clock = Ui.Text(13, 1, true);
        clock.HorizontalAlignment = HorizontalAlignment.Center; clock.VerticalAlignment = VerticalAlignment.Top; clock.Margin = new Thickness(0, 6, 0, 0);

        musicTime = Ui.Text(13, 1, true); musicTime.HorizontalAlignment = HorizontalAlignment.Center; musicTime.VerticalAlignment = VerticalAlignment.Center; musicTime.Margin = new Thickness(0, 0, 0, 1);
        music = Row(smallCover, smallBeat, musicTime, IdleH);

        idleDay = Ui.Text(13, 1, true); idleDay.Foreground = Ui.Paint(255, 0xFF, 0x7A, 0x2F); idleDay.VerticalAlignment = VerticalAlignment.Center; idleDay.Margin = new Thickness(0, 0, 7, 1);
        idleTime = Ui.Text(13, 1, true); idleTime.VerticalAlignment = VerticalAlignment.Center; idleTime.Margin = new Thickness(0, 0, 9, 1);
        countdown = Ui.Text(13, 1, true); countdown.Foreground = Ui.Paint(255, 0xFF, 0x9F, 0x0A); countdown.VerticalAlignment = VerticalAlignment.Center; countdown.Margin = new Thickness(0, 0, 9, 1);
        var calm = new StackPanel { Orientation = Orientation.Horizontal, Height = IdleH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        calm.Children.Add(idleDay); calm.Children.Add(idleTime); calm.Children.Add(countdown); calm.Children.Add(cell);
        idle = calm;

        hudSign = new TextBlock { FontFamily = Ui.Signs, FontSize = 15, Foreground = Brushes.White, Width = 26, VerticalAlignment = VerticalAlignment.Center };
        hudText = Ui.Text(12.5, 0.8, true); hudText.Width = 32; hudText.TextAlignment = TextAlignment.Right; hudText.VerticalAlignment = VerticalAlignment.Center;
        hudFill = new Border { Width = 0, Height = 6, CornerRadius = new CornerRadius(3), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
        var rail = new Grid { Height = 6, Width = 150, VerticalAlignment = VerticalAlignment.Center };
        rail.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Ui.White(0.24) }); rail.Children.Add(hudFill);
        hudBar = rail; hud = Row(hudSign, hudText, rail, 36);

        lineTitle = Ui.Text(13, 1, true); lineTitle.MaxWidth = 140; lineTitle.Margin = new Thickness(10, 0, 7, 1); lineTitle.VerticalAlignment = VerticalAlignment.Center;
        lineBody = Ui.Text(13, 0.78, false); lineBody.VerticalAlignment = VerticalAlignment.Center; lineBody.Margin = new Thickness(0, 0, 2, 1);
        var words = new DockPanel(); DockPanel.SetDock(lineTitle, Dock.Left); words.Children.Add(lineTitle); words.Children.Add(lineBody);
        line = Row(lineBadge, null, words, LineH);

        fullTitle = Ui.Text(14, 1, true); fullBody = Ui.Text(13, 0.82, false); fullBody.TextWrapping = TextWrapping.Wrap; fullBody.MaxHeight = 160;
        var read = new StackPanel { Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        read.Children.Add(fullTitle); read.Children.Add(fullBody);
        full = Row(fullBadge, null, read, double.NaN); full.Margin = new Thickness(0, 12, 0, 0);

        songTitle = Ui.Text(14, 1, true); songArtist = Ui.Text(12.5, 0.66, false);
        var info = new StackPanel { Margin = new Thickness(13, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(songTitle); info.Children.Add(songArtist);
        gone = Ui.Text(10.5, 0.6, false); left = Ui.Text(10.5, 0.6, false); gone.Width = left.Width = 36; left.TextAlignment = TextAlignment.Right;
        done = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.White(0.92), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        var track = new Grid { Height = 4, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Ui.White(0.22) }); track.Children.Add(done);
        var time = Row(gone, left, track, 14);
        play = Key("\uF8AE", 20, 0);
        var keys = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
        keys.Children.Add(Key("\uF8AC", 15, -1)); keys.Children.Add(play); keys.Children.Add(Key("\uF8AD", 15, 1));
        var deck = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        deck.Children.Add(Row(bigCover, bigBeat, info, 56)); time.Margin = new Thickness(0, 8, 0, 0); time.HorizontalAlignment = HorizontalAlignment.Stretch;
        deck.Children.Add(time); deck.Children.Add(keys);
        ((FrameworkElement)deck.Children[0]).HorizontalAlignment = HorizontalAlignment.Stretch;
        player = deck;

        // the control centre
        bigDay = Ui.Text(13.5, 1, true); bigDay.Foreground = Tone.Warm; bigDay.Margin = new Thickness(2, 0, 0, 0); bigDay.HorizontalAlignment = HorizontalAlignment.Left;
        bigTime = Ui.Text(56, 1, true); bigTime.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); bigTime.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; bigTime.LineHeight = 58;
        bigHalf = Ui.Text(15, 0.55, true); bigHalf.VerticalAlignment = VerticalAlignment.Bottom; bigHalf.Margin = new Thickness(6, 0, 0, 9); bigDate = Ui.Text(13.5, 0.6, false); bigDate.Margin = new Thickness(2, 1, 0, 0);
        var clockRow = new StackPanel { Orientation = Orientation.Horizontal }; clockRow.Children.Add(bigTime); clockRow.Children.Add(bigHalf);
        var when = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; when.Children.Add(bigDay); when.Children.Add(clockRow); when.Children.Add(bigDate);
        var list = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(15, 0, 0, 0), Width = 52 };
        list.Children.Add(Count("Battery", battery)); list.Children.Add(Count("CPU", cpu)); list.Children.Add(Count("Memory", ram));
        var sums = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        sums.Children.Add(new Rings(battery, cpu, ram)); sums.Children.Add(list);
        var head = new Grid { Margin = new Thickness(8, 2, 4, 0), Height = 104 };
        var shine = new RadialGradientBrush(Color.FromArgb(70, 0xEC, 0x3F, 0x8C), Color.FromArgb(0, 0xEC, 0x3F, 0x8C)); shine.Freeze(); // a soft light behind the rings
        head.Children.Add(new System.Windows.Shapes.Ellipse { Width = 200, Height = 150, Fill = shine, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -23, 14, -23), IsHitTestVisible = false });
        head.Children.Add(when); head.Children.Add(sums);
        songTile = Tile(player, 14, 13);
        for (int i = 0; i < 7; i++) week.ColumnDefinitions.Add(new ColumnDefinition());
        volume.Moved = v => { Sound.Set(v); lastLevel = v; lastMute = v <= 0 && lastMute; }; light.Moved = v => Lamp.Set(v);
        wifi = new Wide("\uE701", "Wi-Fi", () => Air.Flip(true, Aired), () => { Shut(); Start("ms-settings:network-wifi"); });
        blue = new Wide("\uE702", "Bluetooth", () => Air.Flip(false, Aired), () => { Shut(); Start("ms-settings:bluetooth"); });
        Lamp.Watch(v => Dispatcher.BeginInvoke(new Action(() => Lit(v))));
        foreach (int m in new[] { 1, 5, 10, 25, 0 })
        {
            int n = m; var x = Ui.Text(12.5, 1, true); x.Text = m == 0 ? "Stop" : m + " min"; x.VerticalAlignment = VerticalAlignment.Center;
            var b = new Border { Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.White(0.17), Padding = new Thickness(13, 0, 13, 1), Margin = new Thickness(3, 0, 3, 0), Child = x };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; ends = n == 0 ? DateTime.MinValue : DateTime.Now.AddMinutes(n); minutes.Visibility = Visibility.Collapsed; Tick(); Arrange(); };
            minutes.Children.Add(b);
        }
        mute = new Btn("\uE767", "Mute", true, () => { Sound.Mute(!lastMute); lastMute = !lastMute; Fresh(); });
        timer = new Btn("\uE916", "Timer", false, () => { minutes.Visibility = minutes.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; Arrange(); });
        var snip = new Btn("\uE8C6", "Snip", false, () => { Shut(); Start("ms-screenclip:"); });
        var net = new Grid(); net.RowDefinitions.Add(new RowDefinition()); net.RowDefinitions.Add(new RowDefinition()); Grid.SetRow(blue, 1); net.Children.Add(wifi); net.Children.Add(blue);
        var pair = new Grid(); foreach (var g in new[] { new GridLength(1, GridUnitType.Star), new GridLength(10), new GridLength(1, GridUnitType.Star) }) pair.RowDefinitions.Add(new RowDefinition { Height = g });
        Grid.SetRow(snip, 2); pair.Children.Add(timer); pair.Children.Add(snip);
        var board = new Grid { Height = 150, Margin = new Thickness(0, 12, 0, 0) };
        board.ColumnDefinitions.Add(new ColumnDefinition()); foreach (int g in new[] { 10, 62, 10, 62, 10, 72 }) board.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(g) });
        int at = 0; foreach (var x in new FrameworkElement[] { new Border { CornerRadius = new CornerRadius(22), Background = Tone.Panel, Padding = new Thickness(7), Child = net }, light, volume, pair }) { Grid.SetColumn(x, at); at += 2; board.Children.Add(x); }
        var foot = new Grid { Height = 40, Margin = new Thickness(0, 10, 0, 0) }; at = 0;
        foreach (var x in new[] { mute,
            new Btn("\uEA8F", "Alerts", true, () => { Shut(); keybd_event(0x5B, 0, 0, IntPtr.Zero); keybd_event(0x4E, 0, 0, IntPtr.Zero); keybd_event(0x4E, 0, 2, IntPtr.Zero); keybd_event(0x5B, 0, 2, IntPtr.Zero); }),
            new Btn("\uE72E", "Lock", true, () => { Shut(); LockWorkStation(); }),
            new Btn("\uE713", "Settings", true, () => { Shut(); if (Settings != null) Settings(); }) })
        {
            if (at > 0) foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            foot.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(x, at); at += 2; foot.Children.Add(x);
        }
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 13, 0, 0), Width = HubW - 26 };
        foreach (var x in new FrameworkElement[] { head, week, board, minutes, foot, latest }) all.Children.Add(x);
        hub = all;

        // the controls of what is running: a call, the camera, music or a video
        callName = Ui.Text(14, 1, true); callWhat = Ui.Text(12.5, 0.66, false); callTime = Ui.Text(14, 1, true); callTime.Foreground = Ui.Paint(255, 0x30, 0xD1, 0x58); callTime.VerticalAlignment = VerticalAlignment.Center;
        var about = new StackPanel { Margin = new Thickness(13, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center }; about.Children.Add(callName); about.Children.Add(callWhat);
        callTile = Tile(Row(callBadge, callTime, about, 44), 14, 12);
        Action wider = () => { wide = true; Fresh(); AskAir(); Arrange(); };
        micDot = new Dot("\uE720", "Mute", 0xFF453A, () => { if (call == null) return; call.Muted = !call.Muted; if (!call.Muted) call.Deaf = false; Desk.Mute(call.Muted); Fresh(); });
        deafDot = new Dot("\uE7F6", "Deafen", 0xFF453A, () => { if (call == null) return; call.Deaf = !call.Deaf; call.Muted = call.Deaf; Desk.Press("deaf"); Fresh(); });
        leaveDot = new Dot("\uE778", "Leave", 0xFF453A, () => { Shut(); Desk.Press("leave"); }); leaveDot.Show("\uE778", "Leave", true);
        camDot = new Dot("\uE722", "Camera", 0x30D158, () => { if (call != null && call.HasCamera) { if (!call.Camera) Callers.Show(call.Key, "camera"); Desk.Press("camera"); } else { Shut(); Start("ms-settings:camera"); } });
        soundDot = new Dot("\uE767", "Sound", 0x0A84FF, () => { Sound.Mute(!lastMute); lastMute = !lastMute; Fresh(); });
        var a1 = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 }; var a2 = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var x in new[] { micDot,
            camDot,
            new Dot("\uE7F5", "Devices", 0x0A84FF, () => { Shut(); Start("ms-settings:sound"); }),
            new Dot("\uE8A7", "Open app", 0xBF5AF2, () => { string id = call == null ? "" : call.Exe, path = call == null ? "" : call.Key; Shut(); if (Callers.Show(path)) return; if (Callers.Can(path)) Callers.Hide(path); else if (path.Contains("\\")) Desk.Open(); else Apps.Front(id, path); }),
            new Dot("\uE80A", "Widgets", 0xAEAEB2, wider) }) a1.Children.Add(x);
        foreach (var x in new[] {
            new Dot("\uED3C", "Back 10 s", 0xFF9F0A, () => { if (Control != null) Control(-10); }),
            new Dot("\uED3D", "Skip 30 s", 0xFF9F0A, () => { if (Control != null) Control(30); }), soundDot,
            new Dot("\uE8A7", "Open app", 0xBF5AF2, () => { string id = song == null ? "" : song.Source; Shut(); Apps.Front(id); }),
            new Dot("\uE80A", "Widgets", 0xAEAEB2, wider) }) a2.Children.Add(x);
        chatDot = new Dot("\uE8BD", "Messages", 0x30D158, () => { string path = call == null ? "" : call.Key; Shut(); Callers.Messages(path); });
        openers.Add((Dot)a1.Children[3]); openers.Add((Dot)a2.Children[3]); // not needed while the island follows the app in front
        a1.Children.Insert(4, chatDot); a1.Children.Insert(1, deafDot); a1.Children.Insert(a1.Children.Count - 1, leaveDot);
        callDots = Tile(a1, 4, 11); songDots = Tile(a2, 4, 11); loud.Margin = new Thickness(0, 10, 0, 0); loud.Moved = volume.Moved;
        var now = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0), Width = HubW - 26 };
        foreach (var x in new FrameworkElement[] { callTile, callDots, songTile, songDots, loud }) now.Children.Add(x);
        live = now;

        // the closed notch while the camera or microphone is in use
        camSign = new TextBlock { Text = "\uE714", FontFamily = Ui.Signs, FontSize = 14, Foreground = Ui.Paint(255, 0x30, 0xD1, 0x58), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
        micSign = new TextBlock { Text = "\uE720", FontFamily = Ui.Signs, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        rowTime = Ui.Text(13, 1, true); rowTime.VerticalAlignment = VerticalAlignment.Center; rowTime.Margin = new Thickness(0, 0, 9, 1);
        rowSpent = Ui.Text(13, 1, true); rowSpent.Foreground = camSign.Foreground; rowSpent.VerticalAlignment = VerticalAlignment.Center; rowSpent.Margin = new Thickness(0, 0, 0, 1);
        var busyRow = new StackPanel { Orientation = Orientation.Horizontal, Height = IdleH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        foreach (var x in new FrameworkElement[] { camSign, micSign, rowTime, rowSpent }) busyRow.Children.Add(x);
        callRow = busyRow;

        // a call that is ringing
        ringWho = Ui.Text(13, 1, true); ringWho.MaxWidth = 150; ringWho.VerticalAlignment = VerticalAlignment.Center; ringWho.Margin = new Thickness(10, 0, 14, 1);
        ringNo = Round("\uE778", 0xFF, 0x45, 0x3A, false); ringYes = Round("\uE717", 0x30, 0xD1, 0x58, true); ringYes.Margin = new Thickness(8, 0, 0, 0); ringSign = (TextBlock)ringYes.Child;
        var choices = new StackPanel { Orientation = Orientation.Horizontal }; choices.Children.Add(ringNo); choices.Children.Add(ringYes);
        ringMark = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(6), Background = Brushes.Black, Padding = new Thickness(2), Child = ringLogo, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -4, -3) };
        var faces = new Grid { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center }; faces.Children.Add(ringBadge); faces.Children.Add(ringMark);
        ringRow = Row(faces, choices, ringWho, LineH);

        var inside = new Grid { ClipToBounds = true };
        foreach (var l in new FrameworkElement[] { clock, idle, music, callRow, ringRow, line, full, hud, live, hub })
        {
            l.Opacity = 0; l.IsHitTestVisible = false; l.RenderTransformOrigin = new Point(0.5, 0.5); l.RenderTransform = new ScaleTransform(1, 1);
            layers.Add(l); inside.Children.Add(l);
        }
        notch.Children.Add(shell); notch.Children.Add(inside); notch.Width = 104; notch.Height = IdleH;
        notch.HorizontalAlignment = HorizontalAlignment.Center; notch.VerticalAlignment = VerticalAlignment.Top; notch.Cursor = Cursors.Hand;
        notch.MouseLeftButtonUp += (s, e) => { if (current != null && ringing == null) { Finish(current); Open(current); Leave(); } };
        notch.MouseRightButtonUp += (s, e) => { if (Settings != null) Settings(); };
        stage.Children.Add(notch); Content = stage;
        hold.Tick += (s, e) => Leave();

        SourceInitialized += (s, e) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000000 | 0x80); // never takes focus, not in Alt+Tab
            
            Apply();
            new Thread(Look) { IsBackground = true }.Start();
        };
        var feel = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        feel.Tick += (s, e) => Feel();
        feel.Start();
        var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (s, e) => Tick();
        tick.Start();
        Tick();
    }

    // A soft raised panel that holds one group of things.
    static Border Tile(FrameworkElement inside, double x, double y)
    {
        inside.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(x, y, x, y), Margin = new Thickness(0, 10, 0, 0), Child = inside, Background = Tone.Panel };
    }
    static Brush Fade(double a, double b) { return Blend(Color.FromArgb((byte)(a * 255), 255, 255, 255), Color.FromArgb((byte)(b * 255), 255, 255, 255), 90); }
    static Brush Blend(Color a, Color b, double angle) { var g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }

    static FrameworkElement Count(string name, Arc a)
    {
        var s = new StackPanel { Margin = new Thickness(0, 1.5, 0, 1.5) }; var t = Ui.Text(10.5, 0.55, false); t.Text = name; a.Value.Foreground = Tone.Mix(a.A, a.B, 0); a.Value.Margin = new Thickness(0, -2, 0, 0);
        s.Children.Add(t); s.Children.Add(a.Value); return s;
    }


    Border Round(string sign, byte r, byte g, byte b, bool answer)
    {
        var t = new TextBlock { Text = sign, FontFamily = Ui.Signs, FontSize = 13, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var k = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.Paint(255, r, g, b), Child = t, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        Tone.Feel(k, lit => k.Opacity = lit ? 0.85 : 1);
        k.MouseLeftButtonUp += (s, e) => { e.Handled = true; var now = ringing; if (now == null) return; ringing = null; shut = true; Arrange(); Callers.Press(now, answer); };
        return k;
    }

    // Stays for as long as it rings, above everything else on the island.
    public void Ring(Ringing r)
    {
        ringing = r;
        if (r != null)
        {
            bool secret = Prefs.On("private"); var logo = new Note { App = r.App, Icon = r.Icon };
            var photo = secret ? null : Pictures.Load(r.Photo, false); if (photo != null) ringBadge.Cover(photo); else ringBadge.Logo(logo);
            ringLogo.Logo(logo); ringMark.Visibility = photo != null ? Visibility.Visible : Visibility.Collapsed;
            ringWho.Text = secret ? r.App : r.Who; ringSign.Text = !r.Buttons ? "\uE8A7" : r.What.Contains("video") ? "\uE714" : "\uE717"; // opens the app, a video call, a call
            over = false; entered = DateTime.MaxValue; minutes.Visibility = Visibility.Collapsed; hold.Stop();
        }
        else { Weigh(); if (current != null) hold.Start(); }
        Tick(); if (r != null) { Topmost = false; Topmost = true; } Arrange();
    }

    bool Live { get { return call != null || HasMusic; } }

    // An app began or stopped using the camera or the microphone.
    public void Using(Call c)
    {
        if (c != null && (anyCall == null || anyCall.Key != c.Key)) callHome = string.Equals(Here.Path, c.Key, StringComparison.OrdinalIgnoreCase) ? Here.Tab : ""; Desk.Home = c == null ? "" : callHome;
        anyCall = c; Weigh();
    }

    // Shows only what belongs to the app, or the tab of the browser, that is in front.
    void Weigh()
    {
        bool all = !Prefs.On("follow");
        var c = anyCall != null && Prefs.On("calls") && (all || Here.Has(anyCall, callHome) || Callers.Holds(anyCall.Key) || anyCall.HasLeave) ? anyCall : null;
        bool s = song != null && (all || Here.Has(song, songHome));
        if (c == call && s == songHere) return;
        if (c != null && c != call) { var w = Prefs.On("private") ? null : Callers.Talk(c.Key); var face = w == null ? null : Pictures.Load(w.Photo, false); if (face != null) callBadge.Cover(face); else callBadge.Logo(new Note { App = c.Name, Icon = c.Icon }); }
        call = c; songHere = s; Tick(); Settle();
    }

    // When what is running ends under the mouse, the notch closes instead of turning into the widgets.
    void Settle() { if (over && !wide && !Live && current == null) Shut(); else { if (over) Fresh(); Arrange(); } }

    void Spent()
    {
        if (call == null) return;
        string s = Clock((DateTime.Now - call.Since).TotalSeconds); bool other = s.Length != (rowSpent.Text ?? "").Length;
        rowSpent.Text = callTime.Text = s; rowTime.Text = DateTime.Now.ToString("h:mm", CultureInfo.InvariantCulture);
        camSign.Visibility = call.Camera ? Visibility.Visible : Visibility.Collapsed; micSign.Visibility = call.Mic ? Visibility.Visible : Visibility.Collapsed;
        micSign.Text = call.Muted ? "\uF781" : "\uE720"; micSign.Foreground = call.Muted ? Ui.Paint(255, 0xFF, 0x45, 0x3A) : Ui.Paint(255, 0xFF, 0x9F, 0x0A);
        var with = Prefs.On("private") ? null : Callers.Talk(call.Key); callName.Text = with != null ? with.Who : call.Name; callWhat.Text = (call.Camera && call.Mic ? "Camera and microphone" : call.Camera ? "Camera" : "Microphone") + (call.Deaf ? ", deafened" : call.Muted ? ", muted" : " in use");
        micDot.Show(call.Muted ? "\uF781" : "\uE720", call.Muted ? "Unmute" : "Mute", call.Muted);
        deafDot.Show("\uE7F6", call.Deaf ? "Undeafen" : "Deafen", call.Deaf); camDot.Show("\uE722", "Camera", call.HasCamera && call.Camera);
        deafDot.Visibility = call.HasDeaf ? Visibility.Visible : Visibility.Collapsed; bool phone = Callers.Can(call.Key); leaveDot.Show("\uE778", "End call", true); leaveDot.Visibility = call.HasLeave || (phone && Callers.Holds(call.Key)) ? Visibility.Visible : Visibility.Collapsed;
        if (other && !over) Arrange();
    }

    static void Start(string what) { try { Process.Start(what); } catch { } }

    void AskAir() { Air.Read(Aired); }

    void Aired(int w, int b, string net)
    {
        Dispatcher.BeginInvoke(new Action(() => { wifi.Show(w, w == 1 ? (net.Length > 0 ? net : "Not connected") : null); blue.Show(b, null); }));
    }

    // The brightness was changed, by its keys or in Windows.
    void Lit(double v)
    {
        bool changed = Math.Abs(v - lastLight) > 0.004; lastLight = v;
        if (over) light.Show(v, "\uE706"); else if (changed && Prefs.On("brightness")) Pop("\uE706", v, v);
    }

    // Shows a level for a moment.
    void Pop(string sign, double level, double bar)
    {
        hudBar.Visibility = Visibility.Visible; hudText.Width = 32; hudText.TextAlignment = TextAlignment.Right;
        hudUntil = DateTime.Now.AddSeconds(1.5); hudSign.Text = sign; hudText.Text = Math.Round(level * 100) + "%";
        Move(hudFill, WidthProperty, 150 * bar, 120, 0, null); Arrange();
    }

    // Shows a few words for a moment.
    void Say(string sign, string words)
    {
        hudBar.Visibility = Visibility.Collapsed; hudText.Width = 92; hudText.TextAlignment = TextAlignment.Left;
        hudUntil = DateTime.Now.AddSeconds(1.5); hudSign.Text = sign; hudText.Text = words; Arrange();
    }
    [DllImport("user32.dll")] static extern short GetKeyState(int k);

    // Closes the control centre until the mouse has left and come back.
    void Shut() { shut = true; over = false; minutes.Visibility = Visibility.Collapsed; Arrange(); }

    // Watches the mouse and the volume. The mouse has to rest on the notch for a moment, so passing over it opens nothing.
    void Feel()
    {
        if (++beat % 5 == 0) { if (Here.Look()) Weigh(); Visited(); }
        // pointed at long enough to read it, with its text shown
        if (!over || current == null || current != reading) { reading = over ? current : null; readFrom = DateTime.Now; }
        else if (!current.Done && current.Sign.Length == 0 && !Prefs.On("private") && (DateTime.Now - readFrom).TotalMilliseconds > 1000) Finish(current);
        double level; bool quiet;
        if (Sound.Read(out level, out quiet))
        {
            bool changed = lastLevel >= 0 && (Math.Abs(level - lastLevel) > 0.004 || quiet != lastMute);
            lastLevel = level; lastMute = quiet;
            if (changed && over) Fresh();
            else if (changed && Prefs.On("volume")) Pop(quiet ? "\uE74F" : "\uE767", level, quiet ? 0 : level);
        }
        int lk = GetKeyState(0x14) & 1;
        if (caps >= 0 && lk != caps && !over && Prefs.On("caps")) Say("\uE752", lk == 1 ? "Caps Lock on" : "Caps Lock off");
        caps = lk;
        if (hudUntil != DateTime.MinValue && DateTime.Now > hudUntil) { hudUntil = DateTime.MinValue; Arrange(); }

        if (ringing != null) return;
        Spot p;
        if (!IsVisible || !GetCursorPos(out p)) return;
        var src = PresentationSource.FromVisual(this); if (src == null) return;
        double k = ((ScaleTransform)stage.LayoutTransform).ScaleX, dpi = src.CompositionTarget.TransformToDevice.M11, room = over ? 8 : 0;
        double x = p.X / dpi, y = p.Y / dpi, half = notch.ActualWidth * k / 2 + room, mid = Left + Width / 2;
        bool on = Math.Abs(x - mid) <= half && y <= (notch.Margin.Top + notch.ActualHeight) * k + room;
        if (!on) shut = false;
        bool held = volume.Held || light.Held || loud.Held || (GetAsyncKeyState(1) & 0x8000) != 0;
        var now = DateTime.Now;
        if (!over)
        {
            if (!on || (shut && current == null) || held || (current == null && (hudUntil != DateTime.MinValue || !Prefs.On("hover")))) { entered = DateTime.MaxValue; return; }
            if (entered == DateTime.MaxValue) entered = now;
            if ((now - entered).TotalMilliseconds < (current != null ? 60 : 200)) return;
            over = true; loud.Held = false; leftAt = DateTime.MaxValue; hold.Stop();
            wide = !Live;
            Fresh(); AskAir(); Lamp.Ask(v => Dispatcher.BeginInvoke(new Action(() => { light.Opacity = v < 0 ? 0.35 : 1; light.Show(Math.Max(0, v), "\uE706"); })));
            Arrange();
        }
        else if (on || held) leftAt = DateTime.MaxValue;
        else
        {
            if (leftAt == DateTime.MaxValue) leftAt = now;
            if ((now - leftAt).TotalMilliseconds < 260) return;
            over = false; entered = DateTime.MaxValue; minutes.Visibility = Visibility.Collapsed;
            if (current != null) { hold.Interval = TimeSpan.FromSeconds(current.Done ? 0.3 : 2); hold.Start(); }
            Arrange();
        }
    }

    // Fills in the control centre.
    void Fresh()
    {
        var d = DateTime.Now; var en = CultureInfo.InvariantCulture;
        Spent();
        callTile.Visibility = callDots.Visibility = call != null ? Visibility.Visible : Visibility.Collapsed;
        songTile.Visibility = songDots.Visibility = HasMusic ? Visibility.Visible : Visibility.Collapsed;
        loud.Show(lastMute ? 0 : Math.Max(0, lastLevel), lastMute ? "\uE74F" : "\uE767"); soundDot.Show(lastMute ? "\uE74F" : "\uE767", lastMute ? "Muted" : "Sound", lastMute);
        bigTime.Text = d.ToString("h:mm", en); bigHalf.Text = d.ToString("tt", en); foreach (var x in openers) x.Visibility = Prefs.On("follow") ? Visibility.Collapsed : Visibility.Visible;
        bool own = call != null && Callers.Can(call.Key), away = own && Callers.Hidden(call.Key); openers[0].Show(own && !away ? "\uED1A" : "\uE8A7", away ? "Show call" : own ? "Hide call" : "Open app", false); if (own || (call != null && !Here.Has(call, callHome))) openers[0].Visibility = Visibility.Visible;
        chatDot.Visibility = own ? Visibility.Visible : Visibility.Collapsed; bigDay.Text = d.ToString("dddd", en); bigDate.Text = d.ToString("d MMMM yyyy", en);
        volume.Show(lastMute ? 0 : Math.Max(0, lastLevel), lastMute ? "\uE74F" : "\uE767");
        mute.Show(lastMute ? "\uE74F" : "\uE767", lastMute ? "Muted" : "Mute", lastMute);
        bool runs = ends > d; timer.Show("\uE916", runs ? Clock((ends - d).TotalSeconds) : "Timer", runs);
        if (week.Tag == null || (DateTime)week.Tag != d.Date)
        {
            week.Tag = d.Date; week.Children.Clear();
            var first = d.Date.AddDays(-(int)d.DayOfWeek);
            for (int i = 0; i < 7; i++)
            {
                var day = first.AddDays(i); bool today = day == d.Date;
                var a = Ui.Text(10.5, 0.5, false); a.Text = day.ToString("ddd", en); a.HorizontalAlignment = HorizontalAlignment.Center;
                var b = Ui.Text(12.5, today ? 1 : 0.85, true); b.Text = day.Day.ToString(); b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center;
                var c = new StackPanel(); c.Children.Add(a); c.Children.Add(new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = today ? Tone.Warm : null, Child = b });
                Grid.SetColumn(c, i); week.Children.Add(c);
            }
        }
        latest.Children.Clear();
        if (!Prefs.On("private"))
            foreach (var n in recent)
            {
                var note = n; var logo = new Badge(20, 6); logo.Logo(n); var who = Ui.Text(12.5, 1, true); who.Text = n.Title.Length > 0 ? n.Title : n.App; who.MaxWidth = 120; who.Margin = new Thickness(9, 0, 7, 0);
                var what = Ui.Text(12.5, 0.68, false); what.Text = n.Body.Replace("\r", "").Replace("\n", " "); who.VerticalAlignment = what.VerticalAlignment = VerticalAlignment.Center;
                var text = new DockPanel(); DockPanel.SetDock(who, Dock.Left); text.Children.Add(who); text.Children.Add(what);
                var r = Row(logo, null, text, 34); r.HorizontalAlignment = HorizontalAlignment.Stretch;
                var b = new Border { CornerRadius = new CornerRadius(17), Background = Tone.Panel, Padding = new Thickness(12, 2, 12, 2), Margin = new Thickness(0, latest.Children.Count == 0 ? 10 : 6, 0, 0), Child = r };
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; Finish(note); Shut(); Open(note); };
                latest.Children.Add(b);
            }
    }

    // Uses what is chosen in Settings.
    public void Apply()
    {
        string z = Prefs.Get("size"); double k = z == "Small" ? 0.88 : z == "Large" ? 1.18 : 1;
        stage.LayoutTransform = new ScaleTransform(k, k);
        Width = Shell.W * k; Height = Shell.H * k; Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        notch.Margin = new Thickness(0, Prefs.Get("shape") == "Floating" ? Shell.Gap : 0, 0, 0);
        var src = PresentationSource.FromVisual(this);
        double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
        area = new Int32Rect((int)(Left * dpi), 0, (int)(Width * dpi), (int)(Height * dpi));
        // Only the glass needs to be left out of pictures of the screen. In black it shows in screenshots as usual.
        bool glass = Prefs.Get("look") == "Glass";
        canGlass = SetWindowDisplayAffinity(handle, glass ? 0x11u : 0) && glass;
        if (!glass) shell.Glass = null;
        wantGlass = canGlass && IsVisible;
        if (!Prefs.On("messages")) { queue.Clear(); if (current != null) Leave(); }
        Weigh(); shell.InvalidateVisual(); Tick(); Arrange();
    }

    // Keeps the glass in step with what is behind it.
    void Look()
    {
        var back = new Backdrop(); int quiet = 0;
        while (true)
        {
            try
            {
                if (wantGlass)
                {
                    var p = back.Take(area);
                    quiet = p == null ? quiet + 1 : 0;
                    if (p != null)
                    {
                        double l = back.Light;
                        Dispatcher.Invoke(new Action(() => { shell.Glass = p; shell.Light = l; shell.InvalidateVisual(); }), DispatcherPriority.Render);
                        if (Test) { Dispatcher.Invoke(new Action(() => SetWindowDisplayAffinity(handle, 0))); return; }
                    }
                }
            }
            catch { }
            Thread.Sleep(!wantGlass ? 400 : quiet > 10 ? 200 : 60);
        }
    }

    static FrameworkElement Row(FrameworkElement start, FrameworkElement end, FrameworkElement middle, double height)
    {
        var d = new DockPanel { LastChildFill = middle != null, Height = height, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(start, Dock.Left); d.Children.Add(start);
        if (end != null) { DockPanel.SetDock(end, Dock.Right); d.Children.Add(end); }
        if (middle != null) d.Children.Add(middle);
        return d;
    }

    TextBlock Key(string sign, double size, int what)
    {
        var k = new TextBlock { Text = sign, FontFamily = Ui.Signs, FontSize = size, Foreground = Brushes.White, Padding = new Thickness(14, 5, 14, 5), Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.92, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
        Action<double> grow = to =>
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(300)) { EasingFunction = spring };
            k.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, a); k.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        };
        k.MouseEnter += (s, e) => grow(1.14); k.MouseLeave += (s, e) => grow(1); k.MouseLeftButtonDown += (s, e) => grow(0.86);
        k.MouseLeftButtonUp += (s, e) => { e.Handled = true; grow(1.14); if (Control != null) Control(what); };
        return k;
    }

    bool HasMusic { get { return songHere && Playable; } }
    bool Playable { get { return Prefs.On("music") && song != null && (song.Playing || (DateTime.Now - pausedAt).TotalMinutes < 30); } }

    // Chooses what to show and how big the island is for it.
    void Arrange()
    {
        FrameworkElement show; double w, h; bool empty = false;
        if (ringing != null) { UpdateLayout(); ringRow.Measure(new Size(400, LineH)); show = ringRow; w = Math.Ceiling(ringRow.DesiredSize.Width) + 22; h = LineH; }
        else if (current != null && over)
        {
            full.Width = FullW - Side * 2; UpdateLayout(); full.Measure(new Size(FullW, 300));
            show = full; w = FullW; h = Math.Max(66, full.DesiredSize.Height + 13);
        }
        else if (current != null)
        {
            line.Width = double.NaN; UpdateLayout(); line.Measure(new Size(1000, LineH));
            w = Math.Min(MaxLine, Math.Max(150, Math.Ceiling(line.DesiredSize.Width) + 6 + Side * 2)); line.Width = w - Side * 2 + 4;
            show = line; h = LineH;
        }
        else if (over && !wide) { UpdateLayout(); live.Measure(new Size(HubW, 600)); show = live; w = HubW; h = live.DesiredSize.Height + 13; }
        else if (over) { UpdateLayout(); hub.Measure(new Size(HubW, 600)); show = hub; w = HubW; h = hub.DesiredSize.Height + 13; }
        else if (hudUntil != DateTime.MinValue) { show = hud; w = hudBar.Visibility == Visibility.Visible ? 250 : 150; h = 36; }
        else if (call != null) { UpdateLayout(); callRow.Measure(new Size(400, IdleH)); w = Math.Ceiling(callRow.DesiredSize.Width) + 28; show = callRow; h = IdleH; }
        else if (HasMusic) { w = 186; music.Width = w - 22; show = music; h = IdleH; }
        else if (Prefs.Get("idle") == "Full") { UpdateLayout(); idle.Measure(new Size(400, IdleH)); w = Math.Ceiling(idle.DesiredSize.Width) + 28; show = idle; h = IdleH; }
        else
        {
            clock.Measure(new Size(300, 40)); show = clock; h = IdleH; w = Math.Ceiling(clock.DesiredSize.Width) + 34;
            empty = Prefs.Get("idle") == "Nothing"; if (empty) { w = 60; h = 20; }
        }
        if (Prefs.Get("shape") == "Notch") w += Shell.Ear * 2; // room for the curved shoulders
        Move(notch, WidthProperty, w, 650, 0, spring);
        Move(notch, HeightProperty, h, 600, 0, spring);
        Move(notch, OpacityProperty, empty ? 0 : 1, 200, 0, null);
        foreach (var l in layers)
        {
            bool on = l == show && !empty;
            l.IsHitTestVisible = on;
            Move(l, OpacityProperty, on ? 1 : 0, on ? 260 : 100, on ? 110 : 0, null);
            var a = new DoubleAnimation(on ? 1 : 0.92, TimeSpan.FromMilliseconds(on ? 520 : 160)) { EasingFunction = on ? spring : null };
            l.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, a); l.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        ClicksPass(current == null && !over && ringing == null);
        smallBeat.Run(show == music && song.Playing); bigBeat.Run(show == live && HasMusic && song.Playing);
    }

    static void Move(FrameworkElement what, DependencyProperty p, double to, int ms, int wait, IEasingFunction ease)
    {
        what.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = ease });
    }

    // With only the time on it, the mouse goes through the island to whatever is behind it.
    void ClicksPass(bool on)
    {
        if (handle == IntPtr.Zero) return;
        int s = GetWindowLong(handle, -20);
        SetWindowLong(handle, -20, on ? s | 0x20 : s & ~0x20);
    }

    void Tick()
    {
        string now = DateTime.Now.ToString(Prefs.Get("idle") == "Date" ? "ddd d MMM   h:mm tt" : "h:mm tt", CultureInfo.InvariantCulture);
        if (clock.Text != now) { clock.Text = now; if (current == null && !HasMusic) Arrange(); }
        string plain = DateTime.Now.ToString("h:mm", CultureInfo.InvariantCulture);
        Spent();
        bool moved = idleTime.Text.Length != plain.Length; string today = DateTime.Now.ToString("ddd", CultureInfo.InvariantCulture); moved |= idleDay.Text != today;
        idleTime.Text = musicTime.Text = plain; idleDay.Text = today;
        string count = "";
        if (ends != DateTime.MinValue)
        {
            double s = (ends - DateTime.Now).TotalSeconds;
            if (s > 0) count = Clock(Math.Ceiling(s));
            else { ends = DateTime.MinValue; System.Media.SystemSounds.Exclamation.Play(); Add(new Note { Title = "Timer", Body = "Time is up", Sign = "\uE916" }); }
        }
        bool wider = moved || count.Length != countdown.Text.Length; countdown.Text = count; countdown.Visibility = count.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (wider) Arrange();
        double busy = Load.Cpu();
        if (over && current == null && DateTime.Now.Second % 3 == 0) AskAir();
        if (over && current == null) { double m = Load.Ram(); cpu.Show(busy, Math.Round(busy * 100) + ""); ram.Show(m, Math.Round(m * 100) + ""); Fresh(); }
        if (song != null && !song.Playing && !Playable && !over) { song = null; Arrange(); }
        Power p;
        if (GetSystemPowerStatus(out p) && p.Line <= 1)
        {
            if (plugged >= 0 && plugged != p.Line && Prefs.On("battery"))
                Add(new Note { Title = p.Line == 1 ? "Charging" : "On battery", Body = p.Percent <= 100 ? p.Percent + "%" : "", Sign = p.Line == 1 ? "\uE945" : "\uE83F" });
            if (p.Percent <= 100)
            {
                if (Prefs.On("battery") && p.Line == 0 && lastPercent > 20 && p.Percent <= 20) Add(new Note { App = "Low", Title = "Battery low", Body = p.Percent + "%", Sign = "\uE850" });
                lastPercent = p.Percent;
            }
            plugged = p.Line;
            double full = p.Percent <= 100 ? p.Percent / 100.0 : 0; cell.Show(full, p.Line == 1); battery.Show(full, p.Percent <= 100 ? p.Percent + "" : "");
        }
        bool whole = FullScreen(), show = current != null || ringing != null || !whole || (Prefs.On("movies") && !Game());
        if (show && !IsVisible) { Show(); Topmost = false; Topmost = true; }
        else if (!show && IsVisible) Hide();
        if (show && whole && handle != IntPtr.Zero) SetWindowPos(handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); // stays above the movie without taking the keyboard
        wantGlass = show && canGlass && !(Prefs.Get("idle") == "Nothing" && current == null && !HasMusic);
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint how);

    // A game that has taken over the whole screen, or a presentation. The island stays out of those.
    internal static bool Game() { int state; return SHQueryUserNotificationState(out state) == 0 && (state == 3 || state == 4); }

    static bool FullScreen()
    {
        var h = GetForegroundWindow();
        Rect32 r;
        if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return false;
        if (r.L > 0 || r.T > 0 || r.R < GetSystemMetrics(0) || r.B < GetSystemMetrics(1)) return false;
        var c = new System.Text.StringBuilder(64); GetClassName(h, c, 64);
        string n = c.ToString();
        return n != "Progman" && n != "WorkerW" && n != "Windows.UI.Core.CoreWindow" && n != "XamlExplorerHostIslandWindow";
    }

    public void Play(Song s)
    {
        if (s == null) { if (song != null) { song = null; songHere = false; Settle(); } return; }
        // remembers the tab it was started in, for websites that give the video another name than the tab
        if (s.Playing && Here.App(s.Source) && (song == null || (song.Source == s.Source && (song.Playing ? song.Title != s.Title && songHere : (DateTime.Now - pausedAt).TotalSeconds > 2.5)))) songHome = Here.Tab;
        bool same = song != null && song.Title == s.Title && song.Artist == s.Artist && (song.Cover == null) == (s.Cover == null);
        if (!s.Playing && (song == null || song.Playing)) pausedAt = DateTime.Now;
        song = s; songHere = !Prefs.On("follow") || Here.Has(s, songHome);
        play.Text = s.Playing ? "\uF8AE" : "\uF5B0";
        if (!same)
        {
            songTitle.Text = s.Title; songArtist.Text = s.Artist.Length > 0 ? s.Artist : s.Source.Contains("!") ? "" : s.Source;
            songArtist.Visibility = songArtist.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var p = Pictures.Load(s.Cover, false);
            smallCover.Cover(p); bigCover.Cover(p);
            var tint = Pictures.Tint(p); smallBeat.Colour(tint); bigBeat.Colour(tint);
            var tone = ((SolidColorBrush)tint).Color; bool plain = p == null; // the player takes on the colour of its cover
            songTile.Background = plain ? Tone.Panel : Blend(Color.FromArgb(120, tone.R, tone.G, tone.B), Color.FromArgb(38, tone.R, tone.G, tone.B), 35);
        }
        Tick(); if (over) Fresh(); Arrange();
    }

    public void Progress(double at, double of)
    {
        position = at; length = of;
        if (!over || song == null) return;
        bool known = length > 1;
        gone.Text = known ? Clock(position) : ""; left.Text = known ? "-" + Clock(length - position) : "";
        double room = ((FrameworkElement)done.Parent).ActualWidth;
        Move(done, WidthProperty, known ? Math.Max(4, room * Math.Min(1, position / length)) : 0, 400, 0, null);
    }

    static string Clock(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); }

    public void Add(Note n)
    {
        int state;
        if (SHQueryUserNotificationState(out state) == 0 && (state == 3 || state == 4)) return; // full-screen game or presentation
        if (n.Sign.Length == 0) { recent.Insert(0, n); if (recent.Count > 2) recent.RemoveAt(2); }
        queue.Enqueue(n);
        if (current == null) Next();
    }

    void Next()
    {
        current = queue.Count > 0 ? queue.Dequeue() : null;
        if (current != null)
        {
            bool secret = Prefs.On("private") && current.Sign.Length == 0;
            lineTitle.Text = fullTitle.Text = secret || current.Title.Length == 0 ? current.App : current.Title;
            string body = secret ? "New message" : current.Body;
            lineBody.Text = body.Replace("\r", "").Replace('\n', ' '); fullBody.Text = body;
            fullBody.Visibility = body.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            lineBadge.Logo(current); fullBadge.Logo(current);
            int stay = int.Parse(Prefs.Get("stay").Split(' ')[0]);
            hold.Stop(); hold.Interval = TimeSpan.FromSeconds(queue.Count > 2 ? 3 : stay);
            if (!over && ringing == null) hold.Start();
        }
        Tick();
        if (current != null) { Topmost = false; Topmost = true; }
        Arrange();
    }

    Note reading; DateTime readFrom; string visited = ""; int visits;

    // A message that was read or opened: it leaves the list here and the one of Windows.
    void Finish(Note n)
    {
        if (n.Done) return; n.Done = true; recent.Remove(n);
        if (n.Id != 0) Program.Forget(n.Id);
    }

    // Windows no longer has it, for example because it was read in the app itself.
    public void Gone(uint id) { if (recent.RemoveAll(n => n.Id == id) > 0 && over) Fresh(); }

    // When its app has been in front for two seconds, its messages leave the list here. A browser says nothing about which website was read.
    void Visited()
    {
        string now = Here.Path + Here.Id; if (now != visited) { visited = now; visits = 0; }
        if (++visits >= 5 && !Here.Browser && recent.RemoveAll(n => n.AppId.Length > 0 && Here.App(n.AppId)) > 0 && over) Fresh();
    }

    void Leave()
    {
        hold.Stop(); if (current == null) return;
        Next();
        if (current == null && over) Shut(); // a message never turns into the widgets; the mouse has to leave first
    }

    static void Open(Note n)
    {
        if (n.Path.Length > 0)
        {
            // a drive is opened; a download is only pointed out in its folder, never started
            try { if (Directory.Exists(n.Path)) Process.Start("explorer.exe", n.Path); else Process.Start("explorer.exe", "/select,\"" + n.Path + "\""); } catch { }
            return;
        }
        if (n.AppId.Length == 0) return;
        try { Process.Start("explorer.exe", "\"shell:AppsFolder\\" + n.AppId.Replace("\"", "") + "\""); } catch { }
    }
}

class SettingsWindow : Window
{
    readonly Action changed;
    StackPanel page = new StackPanel { Width = 386, Margin = new Thickness(22, 0, 22, 22) };
    StackPanel group;

    public SettingsWindow(Action changed, Action sample, Action quit)
    {
        this.changed = changed;
        Title = "TopIsland Settings"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterScreen; FontFamily = Ui.Face; UseLayoutRounding = true;

        var top = new Grid { Height = 54, Background = Brushes.Transparent, Margin = new Thickness(22, 0, 16, 0) };
        var name = Ui.Text(16, 1, true); name.Text = "TopIsland"; name.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(name);
        var x = Ui.Text(11, 0.8, false); x.Text = "\u2715"; x.HorizontalAlignment = HorizontalAlignment.Center; x.VerticalAlignment = VerticalAlignment.Center;
        var close = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.White(0.1), Child = x, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        close.MouseLeftButtonDown += (s, e) => e.Handled = true; close.MouseLeftButtonUp += (s, e) => Close(); top.Children.Add(close);
        top.MouseLeftButtonDown += (s, e) => DragMove();

        Group("Look");
        Choice("Material", "look", "Glass", "Black");
        Choice("Glass", "tint", "Clear", "Balanced", "Dark");
        Choice("Shape", "shape", "Floating", "Notch");
        Choice("Size", "size", "Small", "Medium", "Large");
        Choice("When idle, show", "idle", "Full", "Time", "Date", "Nothing");
        Switch("Open when I point at it", "hover");
        Group("Messages");
        Switch("Show messages", "messages");
        Switch("Hide the message text", "private");
        Choice("Stay open for", "stay", "4 s", "6 s", "10 s");
        var first = page; page = new StackPanel { Width = 386, Margin = new Thickness(0, 0, 22, 22) }; // the second column
        Group("Show on the island");
        Switch("Only the app or tab I am in", "follow");
        Switch("Music player", "music");
        Switch("Camera and microphone", "calls");
        Switch("Stay visible in full screen", "movies");
        Switch("Volume changes", "volume");
        Switch("Brightness changes", "brightness");
        Switch("Charging", "battery");
        Switch("Headphones and USB drives", "devices");
        Switch("Finished downloads", "downloads");
        Switch("Internet lost or back", "internet");
        Switch("Caps Lock", "caps");
        Toggle("Start with Windows", Prefs.AutoStart, on => { try { Prefs.AutoStart = on; } catch { } });

        var ends = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        ends.Children.Add(Button("Show a sample", 0.14, sample, HorizontalAlignment.Left)); ends.Children.Add(Button("Quit TopIsland", 0.07, quit, HorizontalAlignment.Right));
        page.Children.Add(ends);

        var all = new StackPanel(); all.Children.Add(top);
        var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(first); both.Children.Add(page); all.Children.Add(both);
        Content = new Border
        {
            Width = 838, Margin = new Thickness(26), CornerRadius = new CornerRadius(20), Background = Ui.Paint(255, 0x1C, 0x1C, 0x1E), BorderBrush = Ui.White(0.14), BorderThickness = new Thickness(1), Child = all,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0.5 }
        };
        KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
    }

    void Group(string title)
    {
        var t = Ui.Text(12.5, 0.55, true); t.Text = title; t.Margin = new Thickness(12, page.Children.Count == 0 ? 0 : 16, 0, 7); page.Children.Add(t);
        group = new StackPanel();
        page.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Ui.Paint(255, 0x2A, 0x2A, 0x2D), Child = group });
    }

    void Line(string label, FrameworkElement control)
    {
        if (group.Children.Count > 0) group.Children.Add(new Border { Height = 1, Background = Ui.White(0.07), Margin = new Thickness(14, 0, 0, 0) });
        var g = new Grid { Height = 43, Margin = new Thickness(14, 0, 12, 0) };
        var t = Ui.Text(13.5, 0.96, false); t.Text = label; t.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(t);
        control.HorizontalAlignment = HorizontalAlignment.Right; control.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(control);
        group.Children.Add(g);
    }

    void Switch(string label, string key) { Toggle(label, Prefs.On(key), on => { Prefs.Set(key, on ? "on" : "off"); changed(); }); }

    void Toggle(string label, bool on, Action<bool> set)
    {
        var knob = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(10.5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0), RenderTransform = new TranslateTransform(on ? 17 : 0, 0) };
        Color green = Color.FromRgb(0x34, 0xC7, 0x59), grey = Color.FromRgb(0x4A, 0x4A, 0x4E);
        var fill = new SolidColorBrush(on ? green : grey);
        var b = new Border { Width = 42, Height = 25, CornerRadius = new CornerRadius(12.5), Background = fill, Child = knob, Cursor = Cursors.Hand };
        b.MouseLeftButtonUp += (s, e) =>
        {
            on = !on;
            knob.RenderTransform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(on ? 17 : 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new Spring() });
            fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(on ? green : grey, TimeSpan.FromMilliseconds(180)));
            set(on);
        };
        Line(label, b);
    }

    void Choice(string label, string key, params string[] options)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var o in options)
        {
            string value = o;
            var t = Ui.Text(12.5, 1, false); t.Text = o; t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            var b = new Border { MinWidth = 58, Height = 25, Padding = new Thickness(9, 0, 9, 1), CornerRadius = new CornerRadius(7), Child = t, Cursor = Cursors.Hand, Background = Prefs.Get(key) == o ? Ui.White(0.24) : Brushes.Transparent };
            b.MouseLeftButtonUp += (s, e) =>
            {
                foreach (Border c in row.Children) c.Background = c == b ? Ui.White(0.24) : Brushes.Transparent;
                Prefs.Set(key, value); changed();
            };
            row.Children.Add(b);
        }
        Line(label, new Border { CornerRadius = new CornerRadius(9), Background = Ui.Paint(90, 0, 0, 0), Padding = new Thickness(2), Child = row });
    }

    static Border Button(string label, double strength, Action act, HorizontalAlignment side)
    {
        var t = Ui.Text(13, 0.96, true); t.Text = label; t.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { Height = 34, Padding = new Thickness(16, 0, 16, 1), CornerRadius = new CornerRadius(17), Background = Ui.White(strength), Child = t, HorizontalAlignment = side, Cursor = Cursors.Hand };
        b.MouseLeftButtonUp += (s, e) => act();
        return b;
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool first, made;
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "TopIsland.Quit", out first);
        if (args.Contains("--quit")) { if (!first) quit.Set(); return; }
        var demo = new EventWaitHandle(false, EventResetMode.AutoReset, "TopIsland.Demo", out made);
        var settings = new EventWaitHandle(false, EventResetMode.AutoReset, "TopIsland.Settings", out made);
        if (args.Contains("--demo")) demo.Set(); else if (!first || args.Contains("--settings")) settings.Set();
        if (!first) return; // already running

        Island.Test = args.Contains("--test");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // One failed drawing must not stop the notifications. The kind of error is noted in errors.txt, never any message text.
        app.DispatcherUnhandledException += (s, e) => { e.Handled = true; try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "errors.txt"), DateTime.Now + " " + e.Exception.GetType().Name + e.Exception.StackTrace + "\r\n"); } catch { } };
        var island = new Island();
        SettingsWindow open = null;
        island.Settings = () =>
        {
            if (open == null) { open = new SettingsWindow(island.Apply, () => demo.Set(), app.Shutdown); open.Closed += (s, e) => open = null; open.Show(); }
            open.Activate();
        };
        island.Control = what => ThreadPool.QueueUserWorkItem(x => Press(what));
        Run(() => Messages(island));
        Run(() => Music(island));
        Run(() => Watching(island));
        Run(Callers.Guard);
        Run(() => Callers.Loop(r => island.Dispatcher.BeginInvoke(new Action(() => island.Ring(r)))));
        Action<Note> tell = n => island.Dispatcher.BeginInvoke(new Action(() => island.Add(n)));
        Run(() => { try { Happens.Files(Happens.Downloads(), tell); } catch { } Happens.Loop(tell); });
        Run(() => { while (true) { demo.WaitOne(); var n = Sample(); island.Dispatcher.BeginInvoke(new Action(() => island.Add(n))); } });
        Run(() => { while (true) { settings.WaitOne(); island.Dispatcher.BeginInvoke(island.Settings); } });
        Run(() => { quit.WaitOne(); app.Dispatcher.Invoke(new Action(app.Shutdown)); });
        app.Exit += (s, e) => Callers.Back();
        app.Run();
    }

    static void Run(Action a) { new Thread(() => a()) { IsBackground = true }.Start(); }

    public static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
    {
        for (int i = 0; op.Status == Windows.Foundation.AsyncStatus.Started && i < 1000; i++) Thread.Sleep(5);
        return op.GetResults();
    }

    public static byte[] Bytes(Windows.Storage.Streams.IRandomAccessStreamReference from)
    {
        var s = Wait(from.OpenReadAsync());
        var reader = new Windows.Storage.Streams.DataReader(s.GetInputStreamAt(0));
        uint size = Wait(reader.LoadAsync((uint)s.Size));
        var bytes = new byte[size];
        reader.ReadBytes(bytes);
        return bytes;
    }

    // ---- music ----

    static GlobalSystemMediaTransportControlsSessionManager players;

    static void Music(Island island)
    {
        string last = null; byte[] cover = null; string coverOf = null; int tries = 0;
        while (true)
        {
            Song s = null; double at = 0, of = 0;
            try
            {
                if (players == null) players = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                var now = player = Prefs.On("music") ? Choose() : null;
                if (now != null)
                {
                    var status = now.GetPlaybackInfo().PlaybackStatus;
                    bool playing = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    if (playing || status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                    {
                        var p = Wait(now.TryGetMediaPropertiesAsync());
                        s = new Song { Title = p.Title ?? "", Artist = p.Artist ?? "", Playing = playing, Source = now.SourceAppUserModelId ?? "" };
                        string id = s.Title + "|" + s.Artist;
                        if (id != coverOf) { jumpOf = null; coverOf = id; cover = null; tries = 0; }
                        if (cover == null && tries < 4) { tries++; try { if (p.Thumbnail != null) cover = Bytes(p.Thumbnail); } catch { } }
                        s.Cover = cover;
                        if (s.Title.Length == 0) s.Title = s.Source.Contains("!") || s.Source.Length == 0 ? "Playing" : s.Source;
                        var t = now.GetTimelineProperties();
                        of = (t.EndTime - t.StartTime).TotalSeconds; at = (t.Position - t.StartTime).TotalSeconds;
                        if (playing && t.LastUpdatedTime.Year > 2000) at += (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds;
                        if (Sought(now, t)) at = (jumpTo - t.StartTime).TotalSeconds + (playing ? (DateTimeOffset.Now - jumpAt).TotalSeconds : 0);
                        at = Math.Max(0, Math.Min(of, at));
                    }
                }
            }
            catch { players = null; }
            string key = s == null ? "" : s.Source + "|" + s.Title + "|" + s.Artist + "|" + s.Playing + "|" + (s.Cover != null);
            if (key != last) { last = key; var x = s; island.Dispatcher.BeginInvoke(new Action(() => island.Play(x))); }
            if (s != null) { double a = at, o = of; island.Dispatcher.BeginInvoke(new Action(() => island.Progress(a, o))); }
            Thread.Sleep(1000);
        }
    }

    static GlobalSystemMediaTransportControlsSession player;

    // The one that is playing, or else the one Windows used last.
    static GlobalSystemMediaTransportControlsSession Choose()
    {
        foreach (var x in players.GetSessions()) if (Here.App(x.SourceAppUserModelId ?? "")) return x; // the app in front comes first
        var last = players.GetCurrentSession(); Func<GlobalSystemMediaTransportControlsSession, bool> plays = x => x.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (last != null && plays(last)) return last;
        foreach (var x in players.GetSessions()) if (plays(x)) return x;
        return last;
    }

    static void Watching(Island island)
    {
        string last = ""; Call before = null;
        while (true)
        {
            try
            {
                var c = Prefs.On("calls") ? Uses.Now() : null;
                if (c == null && before != null && Prefs.On("calls") && Desk.Going(before)) c = new Call { Key = before.Key, Name = before.Name, Exe = before.Exe, Icon = before.Icon, Since = before.Since, Mic = true, Muted = Sound.MicMuted() };
                if (c != null) { if (before != null && before.Key == c.Key) c.Since = before.Since; Desk.Read(c); }
                before = c;
                string key = c == null ? "" : c.Key + c.Camera + c.Mic + c.Muted + c.Deaf + c.HasDeaf + c.HasCamera + c.HasLeave + c.Name;
                if (key != last || Desk.Pressed) { Desk.Pressed = false; last = key; island.Dispatcher.BeginInvoke(new Action(() => island.Using(c))); } // after a press also when nothing changed, so the button shows the truth
            }
            catch { }
            Desk.Again.WaitOne(1000);
        }
    }

    static TimeSpan jumpTo; static DateTimeOffset jumpAt; static volatile string jumpOf;

    // True while Windows still has the place from before the last skip.
    static bool Sought(GlobalSystemMediaTransportControlsSession s, GlobalSystemMediaTransportControlsSessionTimelineProperties t) { return jumpOf != null && jumpOf == s.SourceAppUserModelId && t.LastUpdatedTime <= jumpAt; }

    static void Press(int what)
    {
        try
        {
            var now = player;
            if (Math.Abs(what) >= 10)
            {
                var t = now.GetTimelineProperties(); bool old = Sought(now, t); var at = old ? jumpTo : t.Position; var since = old ? jumpAt : t.LastUpdatedTime;
                if (now.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && since.Year > 2000) at += DateTimeOffset.Now - since;
                at += TimeSpan.FromSeconds(what); if (at < t.StartTime) at = t.StartTime; if (at > t.EndTime) at = t.EndTime;
                if (Wait(now.TryChangePlaybackPositionAsync(at.Ticks))) { jumpTo = at; jumpAt = DateTimeOffset.Now; jumpOf = now.SourceAppUserModelId; }
            }
            else if (what < 0) Wait(now.TrySkipPreviousAsync()); else if (what > 0) Wait(now.TrySkipNextAsync()); else Wait(now.TryTogglePlayPauseAsync());
        }
        catch { }
    }

    // ---- messages ----

    static void Messages(Island island)
    {
        HashSet<string> seen = null;
        while (true)
        {
            try
            {
                var listener = UserNotificationListener.Current;
                if (listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed)
                {
                    var now = new HashSet<string>();
                    var fresh = new List<UserNotification>();
                    foreach (var n in Wait(listener.GetNotificationsAsync(NotificationKinds.Toast)))
                    {
                        var key = n.Id + "|" + n.CreationTime.UtcTicks;
                        now.Add(key);
                        if (seen != null && !seen.Contains(key)) fresh.Add(n);
                    }
                    if (seen != null) foreach (var k in seen) if (!now.Contains(k)) { uint id = uint.Parse(k.Split('|')[0]); Callers.Gone(id); island.Dispatcher.BeginInvoke(new Action(() => island.Gone(id))); }
                    seen = now; // what was there at the start is not repeated
                    if (Prefs.On("messages"))
                        foreach (var n in fresh.OrderBy(x => x.CreationTime))
                        {
                            var note = Read(n);
                            if (note != null && !Callers.Heard(note)) island.Dispatcher.BeginInvoke(new Action(() => island.Add(note)));
                        }
                }
            }
            catch { }
            Thread.Sleep(1000);
        }
    }

    // Takes one message out of the list of Windows.
    public static void Forget(uint id) { ThreadPool.QueueUserWorkItem(x => { try { UserNotificationListener.Current.RemoveNotification(id); } catch { } }); }

    static Note Read(UserNotification n)
    {
        var r = new Note { Id = n.Id };
        try { r.App = n.AppInfo.DisplayInfo.DisplayName ?? ""; } catch { }
        try { r.AppId = n.AppInfo.AppUserModelId ?? ""; } catch { }
        try
        {
            var texts = n.Notification.Visual.GetBinding("ToastGeneric").GetTextElements().Select(t => (t.Text ?? "").Trim()).Where(t => t.Length > 0).ToList();
            if (texts.Count > 0) r.Title = texts[0];
            r.Body = string.Join("\n", texts.Skip(1));
        }
        catch { }
        try { r.Icon = Bytes(n.AppInfo.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64))); } catch { }
        return r.Title.Length + r.App.Length == 0 ? null : r;
    }

    // A made-up message with WhatsApp's own icon.
    static Note Sample()
    {
        var r = new Note { App = "WhatsApp", Title = "Sample", Body = "This is how a message looks. Point at it to read more, or click to open the app." };
        try { r.Icon = Bytes(Windows.ApplicationModel.AppInfo.GetFromAppUserModelId("5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App").DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64))); } catch { }
        return r;
    }
}
