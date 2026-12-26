// Notch: the thin line at the top edge of the screen, and the black panel that grows out of it. While Blinky works it shows a small strip with the eyes.
using System.Windows; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Threading; using System.Runtime.InteropServices;
namespace Blinkline;

public enum Phase { Tucked, Peek, Open }
/// The black shape. Flush with the top edge, with small flares there and round corners below.
sealed class Blob : FrameworkElement {
    public static readonly DependencyProperty WProperty = DependencyProperty.Register("W", typeof(double), typeof(Blob), new FrameworkPropertyMetadata(120.0, FrameworkPropertyMetadataOptions.AffectsRender)), HProperty = DependencyProperty.Register("H", typeof(double), typeof(Blob), new FrameworkPropertyMetadata(5.0, FrameworkPropertyMetadataOptions.AffectsRender)), GlowProperty = DependencyProperty.Register("Glow", typeof(double), typeof(Blob), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double W { get => (double)GetValue(WProperty); set => SetValue(WProperty, value); } public double H { get => (double)GetValue(HProperty); set => SetValue(HProperty, value); } public double Glow { get => (double)GetValue(GlowProperty); set => SetValue(GlowProperty, value); }
    static readonly Pen rim = Froze(new Pen(Kit.White(.10), 1)); static Pen Froze(Pen p) { p.Freeze(); return p; }
    public Geometry Shape() {
        double c = ActualWidth / 2, w = W / 2, h = H, r = Math.Min(h / 2, h > 60 ? 26 : 14), f = Math.Min(9, h / 3); var g = new StreamGeometry();
        using (var q = g.Open()) { q.BeginFigure(new(c - w - f, 0), true, true); q.QuadraticBezierTo(new(c - w, 0), new(c - w, f), true, true); q.LineTo(new(c - w, h - r), true, true); q.QuadraticBezierTo(new(c - w, h), new(c - w + r, h), true, true); q.LineTo(new(c + w - r, h), true, true); q.QuadraticBezierTo(new(c + w, h), new(c + w, h - r), true, true); q.LineTo(new(c + w, f), true, true); q.QuadraticBezierTo(new(c + w, 0), new(c + w + f, 0), true, true); } g.Freeze(); return g;
    }
    protected override void OnRender(DrawingContext d) {
        var g = Shape(); d.DrawGeometry(Brushes.Black, H > 20 ? rim : null, g);
        if (Glow > .01) { double c = ActualWidth / 2, w = Math.Min(W * .5, 200); var b = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) }; var a = Kit.AccentLight.Color; b.GradientStops = [new(Color.FromArgb(0, a.R, a.G, a.B), 0), new(Color.FromArgb((byte)(255 * Glow), a.R, a.G, a.B), .5), new(Color.FromArgb(0, a.R, a.G, a.B), 1)]; d.DrawRectangle(b, null, new Rect(c - w / 2, H - 2, w, 2)); }
    }
}
public sealed class Notch : Window {
    public static Notch? Shared { get; private set; }
    readonly Blob blob = new(); readonly Eyes eyes = new(), small = new(.8); readonly Grid root = new(), page = new(), strip = new(); readonly StackPanel left = new() { Orientation = Orientation.Horizontal }, right = new() { Orientation = Orientation.Horizontal }; readonly TextBlock say = Kit.Bold("", 13);
    readonly Border face = new(); Phase phase = Phase.Tucked; IPage? open; bool pinned, holding, keys; DateTime leftAt = DateTime.MaxValue; nint h; readonly DispatcherTimer tick; double scale = 1; bool gone; string status = "";
    const double Bar = 40, Tall = 640; public static readonly List<IPage> Pages = []; public Phase Phase => phase; public string Page => open?.Name ?? "";
    /// How loud the microphone hears you, from 0 to 1, for the glow under the strip.
    public Func<double>? Level;
    public Notch() {
        Shared = this; Title = "Blinkline"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Width = 760; Height = 60; Content = root; FontFamily = Kit.Words; Foreground = Brushes.White;
        blob.Height = Tall; blob.VerticalAlignment = VerticalAlignment.Top; root.Children.Add(blob); face.VerticalAlignment = VerticalAlignment.Top; face.HorizontalAlignment = HorizontalAlignment.Center; face.ClipToBounds = true; root.Children.Add(face);
        strip.Children.Add(Kit.Row(9, small, say)); say.TextTrimming = TextTrimming.CharacterEllipsis; say.MaxWidth = 380; ((FrameworkElement)strip.Children[0]).At(HorizontalAlignment.Center); strip.Height = 34;
        var top = new Grid { Height = Bar, Margin = new(14, 4, 14, 0) }; top.Children.Add(left.At(HorizontalAlignment.Left)); top.Children.Add(right.At(HorizontalAlignment.Right)); top.Children.Add(eyes.At(HorizontalAlignment.Center)); var all = new DockPanel { Width = 640 }; DockPanel.SetDock(top, Dock.Top); all.Children.Add(top); all.Children.Add(page); full = all;
        tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(90) }; tick.Tick += (_, _) => Watch(); MouseEnter += (_, _) => leftAt = DateTime.MaxValue; MouseLeftButtonDown += (_, _) => { if (phase != Phase.Open) Open(open?.Name ?? "Home", false); }; KeyDown += (_, e) => { if (e.Key == Key.Escape) Tuck(); };
        SourceInitialized += (_, _) => { h = new WindowInteropHelper(this).Handle; Native.SetLong(h, -20, Native.GetLong(h, -20) | 0x08000000 | 0x80); lock (Hands.Mine) Hands.Mine.Add(h); Place(); tick.Start(); }; Deactivated += (_, _) => { if (phase == Phase.Open && !holding) Tuck(); };
        PanelPages.Resized += p => { if (p == open && phase == Phase.Open) Fit(true); }; PanelHost.Go = n => Open(n, pinned); PanelHost.Close = Tuck; PanelHost.NeedKeys = Keys; PanelHost.Hold = b => holding = b; Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Kit.Ui(Place); Kit.SetAccent(Prefs.Str("accent", "Blue"));
    }
    readonly FrameworkElement full;
    /// At the middle of the top edge, on the main screen.
    void Place() { if (h == 0) return; var m = new Native.MONITORINFO { size = Marshal.SizeOf<Native.MONITORINFO>() }; var on = Native.MonitorFromPoint(default, 1); Native.GetMonitorInfoW(on, ref m); if (Native.GetDpiForMonitor(on, 0, out var x, out _) != 0) x = 96; scale = x / 96.0; var b = m.all.Box; Size(b); }
    void Size(Box? on = null) { var m = new Native.MONITORINFO { size = Marshal.SizeOf<Native.MONITORINFO>() }; if (on is not { } b) { Native.GetMonitorInfoW(Native.MonitorFromPoint(default, 1), ref m); b = m.all.Box; } double w = 760 * scale, t = (phase == Phase.Open ? Tall : phase == Phase.Peek ? 60 : 12) * scale; Native.SetWindowPos(h, -1, (int)(b.MidX - w / 2), (int)b.Y, (int)w, (int)t, 0x10); }
    void Fit(bool soft) {
        double w = phase switch { Phase.Open => 640, Phase.Peek => Math.Max(150, StripWidth()), _ => Prefs.Bool("eyes", true) ? 132 : 96 }, t = phase switch { Phase.Open => Math.Min(Tall - 12, Bar + 8 + (open?.Height ?? 200)), Phase.Peek => 34, _ => 5 };
        bool grow = w * t > blob.W * blob.H; if (grow) Size(); Kit.To(blob, Blob.WProperty, w, grow ? 260 : 200, Kit.Out); Kit.To(blob, Blob.HProperty, t, grow ? 280 : 200, Kit.Out); face.Width = w; face.Height = t; if (!grow) After(230, () => { if (phase != Phase.Open || true) Size(); });
    }
    double StripWidth() { strip.Measure(new(600, 40)); return strip.DesiredSize.Width + 40; }
    static void After(int ms, Action f) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f(); }; t.Start(); }
    void Show(FrameworkElement? e) { if (face.Child == e) return; face.Child = e; if (e == null) return; e.Opacity = 0; Kit.To(e, OpacityProperty, 1, 200); }
    /// Opens a page. pinned: it stays when the pointer leaves, until a click outside.
    public void Open(string name, bool pin) {
        var p = Pages.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && PanelPages.IsOn(x.Name)) ?? Pages.FirstOrDefault(); if (p == null) return; pinned = pin; if (open != p || phase != Phase.Open) { if (phase == Phase.Open) open?.Hidden(); open = p; page.Children.Clear(); if (p.View.Parent is System.Windows.Controls.Panel old) old.Children.Remove(p.View); page.Children.Add(p.View); p.Shown(); }
        phase = Phase.Open; Tabs(); Show(full); Fit(true); leftAt = DateTime.MaxValue; Mood(); if (pin) Keys();
    }
    public void Tuck() { if (phase == Phase.Open) { open?.Hidden(); phase = Phase.Tucked; } pinned = false; NoKeys(); Rest(); }
    void Rest() { phase = status.Length > 0 ? Phase.Peek : Phase.Tucked; Show(phase == Phase.Peek ? strip : null); Fit(true); }
    /// What Blinky is doing, in a few words. Empty: nothing to show.
    public void Status(string s, Mood m) { status = s; small.Mood = m; eyes.Mood = m; say.Text = s; if (phase == Phase.Open) return; if (s.Length > 0 && phase == Phase.Peek) Fit(true); else Rest(); }
    void Mood() => eyes.Mood = small.Mood;
    void Keys() { if (keys || h == 0) return; keys = true; Native.SetLong(h, -20, Native.GetLong(h, -20) & ~(nint)0x08000000); Activate(); Focus(); }
    void NoKeys() { if (!keys) return; keys = false; Native.SetLong(h, -20, Native.GetLong(h, -20) | 0x08000000); }
    void Tabs() {
        var l = Pages.Where(p => PanelPages.IsOn(p.Name)).ToList(); left.Children.Clear(); right.Children.Clear(); int half = (l.Count + 1) / 2;
        for (int i = 0; i < l.Count; i++) {
            var p = l[i]; bool on = p == open; var g = Kit.Icon(p.Glyph, 15, on ? 1 : .62); var b = new Border { Height = 32, MinWidth = 34, CornerRadius = new(16), Background = on ? Kit.White(.13) : Brushes.Transparent, Padding = new(on ? 12 : 0, 0, on ? 13 : 0, 0), Cursor = Cursors.Hand, ToolTip = p.Name, Child = on ? Kit.Row(7, g, Kit.Bold(p.Name, 13)).At(HorizontalAlignment.Center) : g.At(HorizontalAlignment.Center) };
            System.Windows.Automation.AutomationProperties.SetName(b, p.Name); if (!on) { b.MouseEnter += (_, _) => b.Background = Kit.White(.08); b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; } b.MouseLeftButtonDown += (_, e) => { e.Handled = true; Open(p.Name, pinned); }; (i < half ? left : right).Children.Add(b);
        }
    }
    /// Looks where the pointer is: at the line it opens, away from the panel it closes after a moment.
    DateTime at = DateTime.MaxValue; int slow;
    void Watch() {
        if (!Native.GetCursorPos(out var p)) return; double x = (p.X / scale) - (Left + Width / 2), y = p.Y / scale - Top; if (phase != Phase.Tucked) (phase == Phase.Open ? eyes : small).Aim(x, y - 18);
        if (++slow % 11 == 0) Full(); if (gone) return; bool on = Math.Abs(x) < blob.W / 2 + (phase == Phase.Open ? 14 : 4) && y >= -1 && y < blob.H + (phase == Phase.Open ? 16 : phase == Phase.Peek ? 2 : 0);
        if (Level is { } f && phase == Phase.Peek) blob.Glow = blob.Glow * .5 + Math.Clamp(f(), 0, 1) * .5; else if (blob.Glow > 0) blob.Glow = 0;
        if (phase != Phase.Open) { if (!on || (Native.GetAsyncKeyState(1) & 0x8000) != 0 && !Prefs.Bool("dragOpens", true)) { at = DateTime.MaxValue; return; } if (at == DateTime.MaxValue) at = DateTime.Now; else if (DateTime.Now - at > TimeSpan.FromMilliseconds(phase == Phase.Peek ? 450 : 180)) { at = DateTime.MaxValue; Open(open?.Name ?? "Home", false); } return; }          // resting on it opens it, passing by does not
        if (on || pinned || holding) leftAt = DateTime.MaxValue; else if (leftAt == DateTime.MaxValue) leftAt = DateTime.Now; else if (DateTime.Now - leftAt > TimeSpan.FromMilliseconds(keys ? 2500 : 420)) Tuck();
    }
    /// A film or a game fills the whole screen: then the line is gone too, unless Blinky is at work.
    void Full() { var f = Native.GetForegroundWindow(); bool full = false; if (f != 0 && Native.Pid(f) != Environment.ProcessId && !Rx.Hit("^(Progman|WorkerW|Shell_TrayWnd)$", Native.Class(f))) { var a = Native.Frame(f); var s = Native.Screen(f); full = a.X <= s.X && a.Y <= s.Y && a.Right >= s.Right && a.Bottom >= s.Bottom && (Native.GetLong(f, -16) & 0xC00000) != 0xC00000; } var hide = full && phase == Phase.Tucked; if (hide != gone) { gone = hide; Visibility = hide ? Visibility.Hidden : Visibility.Visible; if (!hide) Size(); } else if (!hide && slow % 55 == 0) Native.SetWindowPos(h, -1, 0, 0, 0, 0, 0x13); }
}
