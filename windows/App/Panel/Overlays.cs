// Overlays: the few things that leave the panel and cover the screen: the dark break, and the color picker.
using System.Globalization; using System.Runtime.InteropServices; using System.Windows; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Media.Imaging; using System.Windows.Shapes; using System.Windows.Threading;
namespace Blinkline;

static class Cover {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; } delegate bool Each(nint m, nint dc, ref RECT r, nint l);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint dc, nint clip, Each f, nint l); [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int t, uint f); [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern nint GetDC(nint h); [DllImport("user32")] public static extern int ReleaseDC(nint h, nint dc); [DllImport("gdi32")] public static extern nint CreateCompatibleDC(nint dc); [DllImport("gdi32")] public static extern nint CreateCompatibleBitmap(nint dc, int w, int h); [DllImport("gdi32")] public static extern nint SelectObject(nint dc, nint o); [DllImport("gdi32")] public static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how); [DllImport("gdi32")] public static extern bool DeleteDC(nint dc); [DllImport("gdi32")] public static extern bool DeleteObject(nint o);
    public static List<RECT> Screens() { var l = new List<RECT>(); EnumDisplayMonitors(0, 0, (nint _, nint _, ref RECT r, nint _) => { l.Add(r); return true; }, 0); return l; }
    /// A window without any frame over exactly these points of the desktop, whatever the scale of each screen is.
    public static Window Make(RECT r, bool clear) {
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, AllowsTransparency = clear, Background = clear ? Kit.Of(Kit.Hex(0, 0.004)) : Brushes.Black, WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0, Width = 200, Height = 200, UseLayoutRounding = true, Title = "Blinkline" };
        void place() { var h = new WindowInteropHelper(w).Handle; if (h != 0) SetWindowPos(h, -1, r.l, r.t, r.r - r.l, r.b - r.t, 0x10); }
        w.SourceInitialized += (_, _) => place(); w.ContentRendered += (_, _) => place(); w.DpiChanged += (_, _) => w.Dispatcher.BeginInvoke(place); return w;
    }
}

/// While you rest, every screen goes black. It is a nudge, not a lock: Skip and Esc always end it, it lifts by itself, and it stays away while your microphone is in use.
public static class BreakScreen {
    static readonly List<Window> windows = []; static DispatcherTimer? tick; public static bool Showing => windows.Count > 0; static readonly string[] tips = ["Look at something far away", "Roll your shoulders", "Stand up and stretch", "Drink some water", "Unclench your jaw", "Close your eyes for a moment"];
    public static bool On { get => Prefs.Bool("breakCover", true); set { Prefs.Set("breakCover", value); Update(); } }
    /// Follows the timer: up when a break runs, down when it ends, pauses or is skipped. On the window's thread.
    public static void Update() { if (FocusTimer.Resting && FocusTimer.Running && On && !FocusTimer.Uncovered) Show(); else Hide(); }
    static void Show() {
        if (Showing || Application.Current == null) return; PanelHost.Close?.Invoke(); var l = Cover.Screens(); if (l.Count == 0) return; Ring? ring = null; TextBlock? time = null, breath = null;
        for (int i = 0; i < l.Count; i++) {
            var w = Cover.Make(l[i], true); var black = new Grid { Background = Brushes.Black, Opacity = 0 }; w.Content = black; windows.Add(w); w.KeyDown += (_, e) => { if (e.Key == Key.Escape) FocusTimer.Skip(); };
            if (i == 0) black.Children.Add(Face(out ring, out time, out breath)); w.Show(); if (i == 0) { w.Activate(); w.Focus(); } Kit.To(black, UIElement.OpacityProperty, 1, 900);
        }
        var began = Environment.TickCount64; void go() { ring!.Go(FocusTimer.Share, 900); time!.Text = Kit.Clock(Math.Ceiling(FocusTimer.Remaining.TotalSeconds)); breath!.Text = (Environment.TickCount64 - began) / 5000 % 2 == 0 ? "Breathe in" : "Breathe out"; FocusTimer.Check(); }
        go(); tick = new() { Interval = TimeSpan.FromSeconds(1) }; tick.Tick += (_, _) => go(); tick.Start();
    }
    /// What is on the black: a ring that empties, the time, a breath to follow, and the way out.
    internal static FrameworkElement Face(out Ring ring, out TextBlock time, out TextBlock breath) {
        ring = new(300, 5, Kit.Of(Kit.Good)) { Value = FocusTimer.Share }; time = Kit.Digits(Kit.Clock(FocusTimer.Remaining.TotalSeconds), 60).At(HorizontalAlignment.Center); breath = Kit.Label("Breathe in", 17, FontWeights.SemiBold, 0.75).At(HorizontalAlignment.Center);
        var skip = new Chip("Skip the break", FocusTimer.Skip).At(HorizontalAlignment.Center); var tip = Kit.Label(tips[DateTime.Now.Minute % tips.Length], 15, null, 0.6).At(HorizontalAlignment.Center);
        return Kit.Column(26, new Grid { Children = { ring, Kit.Column(4, time, breath).At(HorizontalAlignment.Center) } }, tip, skip).At(HorizontalAlignment.Center);
    }
    static void Hide() {
        if (!Showing) return; tick?.Stop(); tick = null; var old = windows.ToArray(); windows.Clear();
        foreach (var w in old) { w.IsHitTestVisible = false; var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(Kit.Calm ? 1 : 500)); a.Completed += (_, _) => { try { w.Close(); } catch { } }; ((UIElement)w.Content).BeginAnimation(UIElement.OpacityProperty, a); }
    }
}

/// Point at anything on any screen, click, and its color is copied. It looks at a picture taken a moment before, so nothing can change under the pointer.
public static class ColorPicker {
    static bool open; public static IReadOnlyList<string> Lately => [.. Prefs.Str("pickedColors").Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    public static void Pick(Action<string>? done = null) {
        if (open || Application.Current == null) return; open = true; PanelHost.Close?.Invoke(); var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };          // until the panel has gone from the screen
        wait.Tick += (_, _) => { wait.Stop(); try { Show(done); } catch { open = false; PanelHost.Say("The screen can't be read here"); } }; wait.Start();
    }
    static BitmapSource Shot(Cover.RECT r) {
        int w = r.r - r.l, h = r.b - r.t; nint s = Cover.GetDC(0), m = Cover.CreateCompatibleDC(s), b = Cover.CreateCompatibleBitmap(s, w, h), old = Cover.SelectObject(m, b);
        try { if (!Cover.BitBlt(m, 0, 0, w, h, s, r.l, r.t, 0x40CC0020)) throw new InvalidOperationException(); Cover.SelectObject(m, old); var p = new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(b, 0, Int32Rect.Empty, null), PixelFormats.Bgr32, null, 0); p.Freeze(); return p; } finally { Cover.DeleteDC(m); Cover.DeleteObject(b); Cover.ReleaseDC(0, s); }
    }
    static void Show(Action<string>? done) {
        var all = new List<Window>(); void end() { open = false; foreach (var w in all.ToArray()) try { w.Close(); } catch { } }
        foreach (var r in Cover.Screens()) {
            var pic = Shot(r); var w = Cover.Make(r, false); var glass = new Loupe(pic); var layer = new Canvas { Children = { glass } }; w.Content = new Grid { Children = { new Image { Source = pic, Stretch = Stretch.Fill }, layer } }; w.Cursor = Cursors.Cross; string hex = "#000000"; all.Add(w); glass.Show(false);
            Point at(MouseEventArgs e) { var p = e.GetPosition(w); return new(Math.Clamp(p.X / w.ActualWidth * pic.PixelWidth, 0, pic.PixelWidth - 1), Math.Clamp(p.Y / w.ActualHeight * pic.PixelHeight, 0, pic.PixelHeight - 1)); }
            void move(MouseEventArgs e) { var p = e.GetPosition(w); hex = glass.Look(at(e)); glass.Show(true); Canvas.SetLeft(glass, p.X + 24 + Loupe.Size > w.ActualWidth ? p.X - 24 - Loupe.Size : p.X + 24); Canvas.SetTop(glass, p.Y + 24 + Loupe.Size + 34 > w.ActualHeight ? p.Y - 58 - Loupe.Size : p.Y + 24); }
            w.MouseMove += (_, e) => move(e); w.MouseLeave += (_, _) => glass.Show(false); w.KeyDown += (_, e) => { if (e.Key == Key.Escape) end(); }; w.MouseRightButtonDown += (_, _) => end();
            w.MouseLeftButtonDown += (_, e) => { move(e); var c = hex; end(); ClipHistory.Copy(c); Prefs.Set("pickedColors", string.Join(' ', Lately.Where(x => x != c).Prepend(c).Take(8))); PanelHost.Say(c + " copied"); try { done?.Invoke(c); } catch { } }; w.Closed += (_, _) => { if (open) end(); }; w.Show();
        }
        if (all.Count > 0) all[0].Activate(); else open = false;
    }
    sealed class Loupe(BitmapSource pic) : FrameworkElement {
        public const double Size = 121; const int n = 11; readonly byte[] dots = new byte[n * n * 4]; string hex = ""; protected override Size MeasureOverride(Size s) => new(Size, Size + 34);
        public string Look(Point p) {
            Array.Clear(dots); int x = (int)p.X - n / 2, y = (int)p.Y - n / 2, l = Math.Max(0, x), t = Math.Max(0, y), r = Math.Min(pic.PixelWidth, x + n), b = Math.Min(pic.PixelHeight, y + n); if (r > l && b > t) pic.CopyPixels(new Int32Rect(l, t, r - l, b - t), dots, n * 4, ((t - y) * n + (l - x)) * 4);
            int i = (n / 2 * n + n / 2) * 4; hex = $"#{dots[i + 2]:X2}{dots[i + 1]:X2}{dots[i]:X2}"; InvalidateVisual(); return hex;
        }
        protected override void OnRender(DrawingContext d) {
            var c = new Point(Size / 2, Size / 2); d.PushClip(new EllipseGeometry(c, Size / 2, Size / 2)); double s = Size / n; for (int i = 0; i < n * n; i++) d.DrawRectangle(new SolidColorBrush(Color.FromRgb(dots[i * 4 + 2], dots[i * 4 + 1], dots[i * 4])), null, new(i % n * s, i / n * s, s + 0.4, s + 0.4)); d.Pop();
            d.DrawEllipse(null, new Pen(Brushes.Black, 1), c, Size / 2 - 3, Size / 2 - 3); d.DrawEllipse(null, new Pen(Brushes.White, 3), c, Size / 2 - 1.5, Size / 2 - 1.5); d.DrawRectangle(null, new Pen(Brushes.Black, 1), new(c.X - s / 2 - 1, c.Y - s / 2 - 1, s + 2, s + 2)); d.DrawRectangle(null, new Pen(Brushes.White, 1), new(c.X - s / 2, c.Y - s / 2, s, s));
            var t = Kit.Ink(this, hex, 13, Brushes.White, FontWeights.SemiBold); d.DrawRoundedRectangle(Kit.Of(Kit.Hex(0x1C1C20)), new Pen(Kit.White(0.2), 1), new(c.X - t.Width / 2 - 11, Size + 7, t.Width + 22, 26), 13, 13); d.DrawText(t, new(c.X - t.Width / 2, Size + 20 - t.Height / 2));
        }
    }
}
