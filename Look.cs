// The pieces the widgets are drawn with.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

static class Tone
{
    public static readonly Color Orange = Color.FromRgb(0xFF, 0x8A, 0x2B), Pink = Color.FromRgb(0xEC, 0x3F, 0x8C), Violet = Color.FromRgb(0x9B, 0x4D, 0xF0), Green = Color.FromRgb(0x3D, 0xD9, 0x6B);
    public static readonly Brush Warm = Mix(Orange, Pink, 45), Panel = Ui.White(0.095), Lifted = Ui.White(0.15);
    public static Brush Mix(Color a, Color b, double angle) { var g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }

    // Lights up under the mouse and sinks a little when pressed.
    public static void Feel(FrameworkElement x, Action<bool> lit)
    {
        x.RenderTransformOrigin = new Point(0.5, 0.5); var s = new ScaleTransform(1, 1); x.RenderTransform = s;
        Action<double> to = v => { var a = new DoubleAnimation(v, TimeSpan.FromMilliseconds(160)) { EasingFunction = new QuadraticEase() }; s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a); };
        x.MouseEnter += (o, e) => lit(true); x.MouseLeave += (o, e) => { lit(false); to(1); };
        x.MouseLeftButtonDown += (o, e) => to(0.94); x.MouseLeftButtonUp += (o, e) => to(1);
    }
}

// One of the rings, with its number in the list beside them.
class Arc
{
    public readonly Color A, B; public double Level; public Action Changed; public readonly TextBlock Value = Ui.Text(13, 1, true); string text;
    public Arc(Color a, Color b) { A = a; B = b; }
    public void Show(double v, string s) { if (s == text && Math.Abs(v - Level) < 0.004) return; Level = v; text = s; Value.Text = s.Length > 0 ? s + "%" : "\u2013"; if (Changed != null) Changed(); }
}

// Three rings inside each other, like the activity rings on a watch.
class Rings : FrameworkElement
{
    readonly Arc[] arcs;
    public Rings(params Arc[] all) { arcs = all; Width = Height = 92; foreach (var a in all) a.Changed = InvalidateVisual; }
    protected override void OnRender(DrawingContext dc)
    {
        double r = 41.5; var c = new Point(46, 46);
        foreach (var x in arcs)
        {
            double a = Math.Max(0.02, Math.Min(0.999, x.Level)) * Math.PI * 2;
            dc.DrawEllipse(null, new Pen(Ui.Paint(46, x.A.R, x.A.G, x.A.B), 8), c, r, r);
            var g = new StreamGeometry();
            using (var d = g.Open()) { d.BeginFigure(new Point(46, 46 - r), false, false); d.ArcTo(new Point(46 + r * Math.Sin(a), 46 - r * Math.Cos(a)), new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false); }
            var paint = new LinearGradientBrush(x.A, x.B, new Point(46, 0), new Point(46, 92)) { MappingMode = BrushMappingMode.Absolute };
            dc.DrawGeometry(null, new Pen(paint, 8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            r -= 10.5;
        }
    }
}

// A tall slider that fills from below. It can be dragged, or turned with the mouse wheel.
class Tall : FrameworkElement
{
    readonly Brush fill; public Action<double> Moved; public bool Held; double level; string shown = "";
    public Tall(Color low, Color high) { fill = Tone.Mix(high, low, 90); Cursor = Cursors.Hand; }
    public void Show(double v, string s) { if (Held) { shown = s; InvalidateVisual(); return; } if (Math.Abs(v - level) < 0.002 && s == shown) return; level = v; shown = s; InvalidateVisual(); }
    void Go(double v) { level = Math.Max(0, Math.Min(1, v)); InvalidateVisual(); if (Moved != null) Moved(level); }
    void Take(MouseEventArgs e) { Go(1 - e.GetPosition(this).Y / Math.Max(1, ActualHeight)); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Held = true; CaptureMouse(); Take(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Held) Take(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Held = false; ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { Held = false; }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { Go(level + (e.Delta > 0 ? 0.04 : -0.04)); e.Handled = true; }
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, top = h * (1 - level); var all = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(all, 22, 22));
        dc.DrawRectangle(Tone.Panel, null, all);
        dc.PushClip(new RectangleGeometry(new Rect(0, top, w, h - top))); dc.DrawRectangle(fill, null, all); dc.Pop();
        dc.Pop();
        Write(dc, Math.Round(level * 100) + "", Ui.Face, 12.5, 12, w); Write(dc, shown, Ui.Signs, 19, h - 35, w);
    }
    static void Write(DrawingContext dc, string s, FontFamily f, double size, double y, double w)
    {
        var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(f, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, Brushes.White);
        dc.DrawText(t, new Point((w - t.Width) / 2, y));
    }
}

// A button: a square one with its word below the sign, or a flat one with its word beside it.
class Btn : Border
{
    readonly TextBlock sign, word; bool on;
    public Btn(string s, string w, bool flat, Action act)
    {
        CornerRadius = new CornerRadius(flat ? 20 : 22); Background = Tone.Panel; Cursor = Cursors.Hand;
        sign = new TextBlock { Text = s, FontFamily = Ui.Signs, FontSize = flat ? 15 : 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        word = Ui.Text(flat ? 12 : 11, flat ? 0.92 : 0.75, flat); word.Text = w; word.HorizontalAlignment = HorizontalAlignment.Center; word.VerticalAlignment = VerticalAlignment.Center;
        word.Margin = flat ? new Thickness(7, 0, 0, 1) : new Thickness(0, 5, 0, 0);
        var p = new StackPanel { Orientation = flat ? Orientation.Horizontal : Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(sign); p.Children.Add(word); Child = p;
        Tone.Feel(this, lit => { if (!on) Background = lit ? Tone.Lifted : Tone.Panel; });
        MouseLeftButtonUp += (x, e) => { e.Handled = true; act(); };
    }
    public void Show(string s, string w, bool yes) { sign.Text = s; word.Text = w; if (yes != on) { on = yes; Background = yes ? Tone.Warm : Tone.Panel; } }
}
