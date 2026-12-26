// Kit: the building blocks every page uses. White on black, soft grey tiles, one accent.
using System.Globalization; using System.Windows; using System.Windows.Documents; using System.Windows.Automation; using System.Windows.Automation.Peers; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Input; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Media.Effects; using System.Windows.Shapes;
namespace Blinkline;

/// Symbols by what they mean. All of them are in Segoe Fluent Icons (Windows 11) and in Segoe MDL2 Assets (Windows 10).
public static class Glyphs {
    public const string Home = "\uE80F", Chat = "\uE8F2", Chart = "\uE9D2", Note = "\uEC4F", Timer = "\uE916", Settings = "\uE713", Sliders = "\uE9E9", Shelf = "\uE7B8", Pen = "\uE70B", Pc = "\uE977", Pulse = "\uE9D9",
        Play = "\uE768", Pause = "\uE769", Stop = "\uE71A", Prev = "\uE892", Next = "\uE893", Sound = "\uE767", Quiet = "\uE993", Mute = "\uE74F", Mic = "\uE720", MicOff = "\uEC54", Sun = "\uE706", Wifi = "\uE701", Lock = "\uE72E", Shot = "\uF407", Picker = "\uEF3C",
        Moon = "\uE708", Half = "\uE793", Cup = "\uEC32", Power = "\uE7E8", Person = "\uE77B", Close = "\uE711", Check = "\uE73E", Plus = "\uE710", Copy = "\uE8C8", Paste = "\uE77F", Trash = "\uE74D", Refresh = "\uE72C", Open = "\uE8A7", Folder = "\uE8B7", Page = "\uE7C3", Text = "\uE8A5", Photo = "\uE91B",
        Info = "\uE946", Warning = "\uE7BA", Up = "\uE74A", Into = "\uE896", TextSize = "\uE8E9", Speed = "\uEC4A", Screen = "\uE7F4", Bell = "\uEA8F", Read = "\uE7F6", Bolt = "\uE945";
}

public static class Kit {
    // MARK: colours and type
    public static FontFamily Display { get; set; } = new("Segoe UI Variable Display, Segoe UI"); public static FontFamily Words { get; set; } = new("Segoe UI Variable Text, Segoe UI"); public static FontFamily Icons { get; set; } = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static Color Hex(uint h, double a = 1) => Color.FromArgb((byte)Math.Round(a * 255), (byte)(h >> 16), (byte)(h >> 8), (byte)h);
    public static readonly Color Amber = Hex(0xFFB340), Good = Hex(0x4ADE94), Hot = Hex(0xFF5A52), Ember = Hex(0xFF8552);
    static readonly Dictionary<Color, SolidColorBrush> brushes = [];
    public static SolidColorBrush Of(Color c) { lock (brushes) { if (!brushes.TryGetValue(c, out var b)) { b = new(c); b.Freeze(); brushes[c] = b; } return b; } }
    public static SolidColorBrush White(double a = 1) => Of(Color.FromArgb((byte)Math.Round(a * 255), 255, 255, 255));
    public static Color Mix(Color a, Color b, double f) => Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
    /// The one accent. Everything that uses these brushes follows at once when you pick another colour.
    public static readonly (string name, uint hex)[] Accents = [("Blue", 0x3D7BFF), ("Violet", 0x7C68F2), ("Pink", 0xDB4C86), ("Ember", 0xE0652F), ("Green", 0x248F5C), ("Graphite", 0x70727C)];
    public static readonly SolidColorBrush Accent = new(), AccentLight = new(), AccentSoft = new();
    public static void SetAccent(string name) { var a = Accents.FirstOrDefault(x => x.name == name); var c = Hex(a.name == null ? Accents[0].hex : a.hex); Accent.Color = c; AccentLight.Color = Mix(c, Colors.White, 0.38); AccentSoft.Color = Color.FromArgb(46, c.R, c.G, c.B); }
    static Kit() { SetAccent(Prefs.Str("accent", "Blue")); }

    // MARK: motion
    static bool? calm;
    /// True when Windows is set to show no animations.
    public static bool Calm { get => calm ?? !SystemParameters.ClientAreaAnimation; set => calm = value; }
    public static readonly IEasingFunction Out = Froze(new CubicEase { EasingMode = EasingMode.EaseOut }), Pop = Froze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });
    static IEasingFunction Froze(EasingFunctionBase e) { e.Freeze(); return e; }
    public static void To(IAnimatable o, DependencyProperty p, double v, int ms = 220, IEasingFunction? ease = null) {
        var d = (DependencyObject)o; if (Calm || ms <= 0) { o.BeginAnimation(p, null); d.SetValue(p, v); return; }
        o.BeginAnimation(p, new DoubleAnimation(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease ?? Out });
    }
    /// Pieces of a page slide and fade in one after the other.
    public static void Arrive(Panel p) {
        if (Calm) return; int i = 0;
        foreach (UIElement e in p.Children) {
            if (e.Visibility != Visibility.Visible) continue; int wait = 20 + 35 * Math.Min(i++, 8); e.BeginAnimation(UIElement.OpacityProperty, Late(0, 1, wait, 240));
            if (e.RenderTransform is TranslateTransform or null || e.RenderTransform.Value.IsIdentity && e.RenderTransform is MatrixTransform) { var t = new TranslateTransform(); e.RenderTransform = t; t.BeginAnimation(TranslateTransform.YProperty, Late(10, 0, wait, 320)); }
        }
    }
    static DoubleAnimationUsingKeyFrames Late(double from, double to, int wait, int ms) => new() { FillBehavior = FillBehavior.Stop, KeyFrames = { new DiscreteDoubleKeyFrame(from, TimeSpan.Zero), new DiscreteDoubleKeyFrame(from, TimeSpan.FromMilliseconds(wait)), new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(wait + ms), Out) } };
    /// Runs on the thread that draws, whoever calls.
    public static void Ui(Action f) { var d = Application.Current?.Dispatcher; if (d == null || d.CheckAccess()) f(); else if (!d.HasShutdownStarted) d.BeginInvoke(f); }

    // MARK: text
    public static TextBlock Label(string s, double size = 13, FontWeight? w = null, double a = 1) => new() { Text = s, FontFamily = size >= 17 ? Display : Words, FontSize = size, FontWeight = w ?? FontWeights.Normal, Foreground = White(a), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    public static TextBlock Bold(string s, double size = 13, double a = 0.96) => Label(s, size, FontWeights.SemiBold, a);
    public static TextBlock Soft(string s, double size = 12) => Label(s, size, null, 0.62);
    public static TextBlock Digits(string s, double size, double a = 1) { var t = Label(s, size, FontWeights.SemiBold, a); t.FontFamily = Display; Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); return t; }
    public static TextBlock Icon(string g, double size = 14, double a = 0.88) => new() { Text = g, FontFamily = Icons, FontSize = size, Foreground = White(a), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
    public static FormattedText Ink(Visual v, string s, double size, Brush b, FontWeight? w = null, FontFamily? f = null) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(f ?? Words, FontStyles.Normal, w ?? FontWeights.Normal, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip);

    // MARK: layout
    public static StackPanel Row(double gap, params UIElement[] l) => Stack(Orientation.Horizontal, gap, l);
    public static StackPanel Column(double gap, params UIElement[] l) => Stack(Orientation.Vertical, gap, l);
    static StackPanel Stack(Orientation o, double gap, UIElement[] l) {
        var p = new StackPanel { Orientation = o }; for (int i = 0; i < l.Length; i++) { if (i > 0 && l[i] is FrameworkElement f) f.Margin = o == Orientation.Horizontal ? new(f.Margin.Left + gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom) : new(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom); p.Children.Add(l[i]); }
        return p;
    }
    /// Side by side. A width above 0 is fixed, 0 is as wide as needed, below 0 is a share of what is left.
    public static Grid Side(double gap, params (double w, UIElement e)[] l) {
        var g = new Grid(); foreach (var (w, e) in l) { if (g.ColumnDefinitions.Count > 0) g.ColumnDefinitions.Add(new() { Width = new(gap) }); Grid.SetColumn(e, g.ColumnDefinitions.Count); g.ColumnDefinitions.Add(new() { Width = w > 0 ? new(w) : w == 0 ? GridLength.Auto : new(-w, GridUnitType.Star) }); g.Children.Add(e); }
        return g;
    }
    public static T At<T>(this T e, HorizontalAlignment h, VerticalAlignment v = VerticalAlignment.Center) where T : FrameworkElement { e.HorizontalAlignment = h; e.VerticalAlignment = v; return e; }
    public static T Pad<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new(l, t, r, b); return e; }
    public static T Show<T>(this T e, bool on) where T : UIElement { e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; return e; }
    public static T Say<T>(this T e, string name) where T : DependencyObject { AutomationProperties.SetName(e, name); return e; }

    // MARK: pieces
    public static Tile Tile(UIElement child, double radius = 18, Thickness? pad = null) => new(radius) { Child = child, Padding = pad ?? new(14, 11, 14, 11) };
    /// A tile you can click. It gets a little lighter under the pointer.
    public static Press Tap(UIElement child, Action act, string name, double radius = 18, Thickness? pad = null) { var t = Tile(child, radius, pad); var p = new Press(t, act, name) { Down = 0.985 }; p.MouseEnter += (_, _) => t.Hover = true; p.MouseLeave += (_, _) => t.Hover = false; return p; }
    public static StackPanel Lines(TextBlock a, TextBlock b, double gap = 1) { var s = Column(gap, a, b); s.VerticalAlignment = VerticalAlignment.Center; return s; }
    /// What a page shows when a part of Windows isn't there.
    public static FrameworkElement Missing(string glyph, string title, string note = "Not available here", double height = 116) => new Grid { Height = height, Children = { Column(5, Icon(glyph, 24, 0.36), Bold(title, 14).At(HorizontalAlignment.Center).Pad(0, 4), Soft(note).At(HorizontalAlignment.Center)).At(HorizontalAlignment.Center) } };
    public static Path Star(double size, Brush b) => new() { Data = Geometry.Parse("M12 0 C12.9 7.6 16.4 11.1 24 12 C16.4 12.9 12.9 16.4 12 24 C11.1 16.4 7.6 12.9 0 12 C7.6 11.1 11.1 7.6 12 0 Z"), Fill = b, Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
    public static string Span(TimeSpan t) { var m = Math.Max(1, (int)t.TotalMinutes); return m >= 2880 ? $"{m / 1440}d {m % 1440 / 60}h" : m >= 60 ? m % 60 == 0 ? $"{m / 60}h" : $"{m / 60}h {m % 60}m" : $"{m}m"; }
    public static string Clock(double s) { var n = (int)Math.Max(0, s); return n >= 3600 ? $"{n / 3600}:{n / 60 % 60:00}:{n % 60:00}" : $"{n / 60}:{n % 60:00}"; }
    public static string Ago(DateTime d) { var s = (DateTime.Now - d).TotalSeconds; return s < 60 ? "now" : s < 3600 ? $"{(int)(s / 60)}m" : s < 86400 ? $"{(int)(s / 3600)}h" : $"{(int)(s / 86400)}d"; }
    public static string Bytes(double b) => b >= 1e12 ? (b / 1099511627776).ToString("0.0", CultureInfo.InvariantCulture) + " TB" : b >= 1e9 ? (b / 1073741824).ToString(b < 1e10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " GB" : $"{b / 1048576:0} MB";
    public static string Count(double n) => n >= 1e9 ? (n / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + "B" : n >= 1e6 ? (n / 1e6).ToString(n < 1e7 ? "0.0" : "0", CultureInfo.InvariantCulture) + "M" : n >= 1e3 ? (n / 1e3).ToString("0", CultureInfo.InvariantCulture) + "K" : n.ToString("0", CultureInfo.InvariantCulture);
    static readonly CultureInfo en = CultureInfo.GetCultureInfo("en-US");
    public static string Time(DateTime d) => d.ToString("t", CultureInfo.CurrentCulture); public static string Day(DateTime d) => d.ToString("ddd", en);
}

/// A soft grey card with a hairline that is brighter at the top.
public class Tile : Border {
    readonly SolidColorBrush fill = new(Rest); static readonly Color Rest = Kit.Hex(0xFFFFFF, 0.075), Over = Kit.Hex(0xFFFFFF, 0.12); static readonly Brush edge = Edge(); Brush? tint;
    static LinearGradientBrush Edge() { var b = new LinearGradientBrush(Kit.Hex(0xFFFFFF, 0.13), Kit.Hex(0xFFFFFF, 0.04), 90); b.Freeze(); return b; }
    public Tile(double radius = 18) { CornerRadius = new(radius); Background = fill; BorderBrush = edge; BorderThickness = new(0.8); SnapsToDevicePixels = false; }
    bool hover; public bool Hover { get => hover; set { hover = value; var c = value ? Over : Rest; if (Kit.Calm) { fill.BeginAnimation(SolidColorBrush.ColorProperty, null); fill.Color = c; } else fill.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, TimeSpan.FromMilliseconds(140))); } }
    /// A little colour over the grey: amber for "needs you", the accent for "on".
    public Brush? Tint { get => tint; set { tint = value; InvalidateVisual(); } }
    protected override void OnRender(DrawingContext d) { base.OnRender(d); if (tint != null) d.DrawRoundedRectangle(tint, null, new(RenderSize), CornerRadius.TopLeft, CornerRadius.TopLeft); }
}

/// Every button: it gives a little when pressed, takes the keyboard, and says its name to screen readers.
public class Press : Button {
    static readonly ControlTemplate bare = Bare(typeof(ButtonBase)); static readonly Style ring = Ring(); readonly ScaleTransform scale = new(1, 1);
    public double Down { get; init; } = 0.94;
    internal static ControlTemplate Bare(Type t) { var c = new ControlTemplate(t) { VisualTree = new(typeof(ContentPresenter)) }; c.Seal(); return c; }
    internal static Style Ring() {
        var r = new FrameworkElementFactory(typeof(Rectangle)); r.SetValue(Shape.StrokeProperty, Kit.White(0.85)); r.SetValue(Shape.StrokeThicknessProperty, 1.5); r.SetValue(Rectangle.RadiusXProperty, 12.0); r.SetValue(Rectangle.RadiusYProperty, 12.0); r.SetValue(FrameworkElement.MarginProperty, new Thickness(-2));
        var s = new Style(typeof(Control)); s.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = r })); s.Seal(); return s;
    }
    public Press(object content, Action act, string name) {
        Template = bare; FocusVisualStyle = ring; Content = content; Cursor = Cursors.Arrow; Background = Brushes.Transparent; HorizontalContentAlignment = HorizontalAlignment.Stretch; RenderTransformOrigin = new(0.5, 0.5); RenderTransform = scale; this.Say(name);
        Click += (_, _) => { try { act(); } catch { PanelHost.Say("That didn't work"); } };
    }
    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e) { base.OnIsPressedChanged(e); foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Kit.To(scale, p, IsPressed ? Down : 1, IsPressed ? 70 : 260, IsPressed ? Kit.Out : Kit.Pop); }
}
/// A small pill with a word, a symbol, or both.
public class Chip : Press {
    readonly Border back; readonly TextBlock icon, word; bool on, over; string name;
    public Chip(string title, Action act, string? glyph = null, bool on = false, string? says = null) : base(new Border(), act, says ?? title) {
        name = says ?? ""; back = (Border)Content; icon = Kit.Icon(glyph ?? "", 11.5).Show(glyph != null); word = Kit.Bold(title, 12, 0.9).Show(title.Length > 0); word.Margin = new(glyph != null && title.Length > 0 ? 6 : 0, -1, 0, 0);
        back.CornerRadius = new(14); back.Height = 28; back.Padding = new(title.Length == 0 ? 8.5 : 11, 0, title.Length == 0 ? 8.5 : 11, 0); back.Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, word } };
        MouseEnter += (_, _) => { over = true; Paint(); }; MouseLeave += (_, _) => { over = false; Paint(); }; this.on = on; VerticalAlignment = VerticalAlignment.Center; Paint();
    }
    public bool On { get => on; set { if (on != value) { on = value; Paint(); } } }
    public string Title { get => word.Text; set { word.Text = value; if (name.Length == 0) this.Say(value); } }
    public string Glyph { set => icon.Text = value; }
    /// Another colour than the accent while it is on, for example red for "Sure?".
    public Brush? Tint { get; set { field = value; Paint(); } }
    void Paint() { back.Background = on ? Tint ?? Kit.Accent : Kit.White(over ? 0.17 : 0.1); icon.Foreground = word.Foreground = Kit.White(on ? 1 : 0.9); }
}
/// A round button with a symbol, and a word under it if you like.
public class Round : StackPanel {
    readonly Ellipse disc = new(); readonly TextBlock icon; readonly TextBlock? word; bool on, over;
    public Press Button { get; }
    public Round(string glyph, double size, Action act, string says, string? label = null) {
        disc.Width = disc.Height = size; icon = Kit.Icon(glyph, Math.Round(size * 0.37)); HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        Button = new(new Grid { Width = size, Height = size, Children = { disc, icon } }, act, says) { Down = 0.88, HorizontalAlignment = HorizontalAlignment.Center }; Children.Add(Button); ToolTipService.SetInitialShowDelay(Button, 600);
        if (label != null) { word = Kit.Soft(label, 11.5).At(HorizontalAlignment.Center).Pad(0, 6); Children.Add(word); }
        MouseEnter += (_, _) => { over = true; Paint(); }; MouseLeave += (_, _) => { over = false; Paint(); }; Paint();
    }
    public bool On { get => on; set { if (on != value) { on = value; Paint(); } } }
    public string Glyph { set => icon.Text = value; }
    public string Label { set { if (word != null) word.Text = value; } }
    public Brush? Tint { get; set { field = value; Paint(); } }
    /// Greyed out, for something this PC doesn't have.
    public bool Able { get => Button.IsEnabled; set { Button.IsEnabled = value; Opacity = value ? 1 : 0.4; } }
    void Paint() { disc.Fill = on ? Tint ?? Kit.Accent : Kit.White(over ? 0.18 : 0.1); icon.Foreground = Kit.White(on ? 1 : 0.9); if (word != null) word.Foreground = Kit.White(over ? 0.92 : 0.64); }
}
/// A wide button with a round symbol, a name, and what state it is in.
public class Pill : Press {
    readonly Tile tile; readonly Ellipse disc = new(); readonly TextBlock icon, note; bool on;
    public Pill(string glyph, string title, Action act, double height = 48) : base(new Tile(height / 2), act, title) {
        tile = (Tile)Content; double d = height - 12; disc.Width = disc.Height = d; icon = Kit.Icon(glyph, 14); note = Kit.Soft("Off", 11.5); tile.Height = height; tile.Padding = new(6, 0, 12, 0);
        tile.Child = Kit.Side(10, (d, new Grid { Height = d, Children = { disc, icon } }), (-1, Kit.Lines(Kit.Bold(title), note, 0))); MouseEnter += (_, _) => tile.Hover = true; MouseLeave += (_, _) => tile.Hover = false; Paint();
    }
    public bool On { get => on; set { on = value; Paint(); } }
    public string? Note { get; set { field = value; Paint(); } }
    public bool Able { set { IsEnabled = value; Opacity = value ? 1 : 0.45; if (!value) Note = "Not available here"; else if (Note == "Not available here") Note = null; } }
    void Paint() { disc.Fill = on ? Kit.Accent : Kit.White(0.12); icon.Foreground = Kit.White(on ? 1 : 0.9); note.Text = Note ?? (on ? "On" : "Off"); tile.Tint = on ? Kit.AccentSoft : null; AutomationProperties.SetItemStatus(this, note.Text); }
}
/// A line with a name and a switch. Clicking anywhere on it switches.
public class Toggle : ToggleButton {
    static readonly ControlTemplate bare = Press.Bare(typeof(ToggleButton)); readonly Border track = new() { Width = 36, Height = 20, CornerRadius = new(10), VerticalAlignment = VerticalAlignment.Center }; readonly TranslateTransform knob = new(); readonly TextBlock? note;
    public Toggle(string title, string? note, bool on, Action<bool> set, string? says = null) {
        Template = bare; FocusVisualStyle = Press.Ring(); Background = Brushes.Transparent; HorizontalContentAlignment = HorizontalAlignment.Stretch; IsChecked = on; this.Say(says ?? title); MinHeight = 30;
        track.Child = new Ellipse { Width = 16, Height = 16, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(2, 0, 0, 0), RenderTransform = knob };
        if (title.Length > 0) { this.note = note == null ? null : Kit.Soft(note, 11.5); Content = new Border { Background = Brushes.Transparent, Padding = new(0, 4, 0, 4), Child = Kit.Side(12, (-1, this.note == null ? Kit.Label(title, 13, FontWeights.Medium, 0.94) : Kit.Lines(Kit.Label(title, 13, FontWeights.Medium, 0.94), this.note)), (0, track)) }; } else Content = track;
        Click += (_, _) => { try { set(IsChecked == true); } catch { PanelHost.Say("That didn't work"); } }; Paint(0);
    }
    protected override void OnChecked(RoutedEventArgs e) { base.OnChecked(e); Paint(200); }
    protected override void OnUnchecked(RoutedEventArgs e) { base.OnUnchecked(e); Paint(200); }
    public string Note { set { if (note != null) note.Text = value; } }
    void Paint(int ms) { bool on = IsChecked == true; track.Background = on ? Kit.Accent : Kit.White(0.2); Kit.To(knob, TranslateTransform.XProperty, on ? 16 : 0, ms); }
}
/// A few choices with a highlight on the chosen one.
public class Segments : Border {
    readonly List<(string name, Border back, TextBlock word)> all = []; string pick;
    public Segments(string[] items, string pick, Action<string> set) {
        this.pick = pick; CornerRadius = new(16); Background = Kit.White(0.08); Padding = new(3); HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Center; var row = new StackPanel { Orientation = Orientation.Horizontal }; Child = row;
        foreach (var n in items) { var w = Kit.Bold(n, 12); w.Margin = new(12, -1, 12, 0); var b = new Border { Height = 26, CornerRadius = new(13), Child = w, Background = Brushes.Transparent }; all.Add((n, b, w)); row.Children.Add(new Press(b, () => { Pick = n; set(n); }, n)); }
        Paint();
    }
    public string Pick { get => pick; set { pick = value; Paint(); } }
    void Paint() { foreach (var (n, b, w) in all) { b.Background = n == pick ? Kit.Accent : Brushes.Transparent; w.Foreground = Kit.White(n == pick ? 1 : 0.7); } }
}

/// Thick slider with its symbol inside. Drag anywhere on it, scroll over it, or use the arrow keys.
public class FatSlider : RangeBase {
    public string Glyph { get; set { field = value; InvalidateVisual(); } } public string Label { get; set { field = value; InvalidateVisual(); this.Say(value); } }
    readonly Action<double> set; readonly Action? tap; bool drag, over; double from; readonly Color tint; bool able = true;
    public FatSlider(string glyph, string label, Color tint, Action<double> set, Action? tap = null) { Glyph = glyph; Label = label; this.tint = tint; this.set = set; this.tap = tap; Maximum = 1; Height = 38; Focusable = true; SmallChange = 0.04; LargeChange = 0.1; FocusVisualStyle = Press.Ring(); IsEnabledChanged += (_, _) => InvalidateVisual(); }
    /// False when this PC can't change it. Then it stays, greyed out, and says so.
    public bool Able { get => able; set { able = value; IsHitTestVisible = value; Focusable = value; InvalidateVisual(); } }
    /// Moves without telling anyone, and not while you hold it.
    public void Follow(double v) { if (!drag) Value = Math.Clamp(v, 0, 1); }
    protected override void OnValueChanged(double a, double b) { base.OnValueChanged(a, b); InvalidateVisual(); }
    void Put(double v) { v = Math.Clamp(v, 0, 1); Value = v; try { set(v); } catch { } }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { drag = true; from = e.GetPosition(this).X; CaptureMouse(); PanelHost.Hold?.Invoke(true); if (from > 38 || tap == null) Put(from / ActualWidth); InvalidateVisual(); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (drag && Math.Abs(e.GetPosition(this).X - from) > 2) { from = -99; Put(e.GetPosition(this).X / ActualWidth); } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!drag) return; if (from is >= 0 and <= 38) try { tap?.Invoke(); } catch { } ReleaseMouseCapture(); }
    protected override void OnLostMouseCapture(MouseEventArgs e) { if (drag) { drag = false; PanelHost.Hold?.Invoke(false); InvalidateVisual(); } }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { Put(Value + e.Delta / 120.0 * 0.04); e.Handled = true; }
    protected override void OnMouseEnter(MouseEventArgs e) { over = true; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { over = false; InvalidateVisual(); }
    protected override void OnKeyDown(KeyEventArgs e) { var d = e.Key switch { Key.Left or Key.Down => -SmallChange, Key.Right or Key.Up => SmallChange, Key.PageUp => LargeChange, Key.PageDown => -LargeChange, _ => 0 }; if (d != 0) { Put(Value + d); e.Handled = true; } else base.OnKeyDown(e); }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer(FatSlider s) : RangeBaseAutomationPeer(s) { protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider; protected override string GetClassNameCore() => "FatSlider"; }
    protected override void OnRender(DrawingContext d) {
        double w = ActualWidth, h = ActualHeight; if (w < h) return; var all = new RectangleGeometry(new(0, 0, w, h), h / 2, h / 2); d.PushClip(all); d.DrawRectangle(Kit.White(over && able ? 0.15 : 0.1), null, new(0, 0, w, h));
        var fill = able ? Math.Max(h, w * Value) : 0; if (fill > 0) d.DrawRectangle(new LinearGradientBrush(Kit.Mix(tint, Colors.White, 0.12), Kit.Mix(tint, Colors.Black, 0.1), 90), null, new(0, 0, fill, h));
        var says = drag ? $"{Math.Round(Value * 100)}%" : able ? Label : "Not available here";          // the words are drawn twice, light and dark, so they stay readable where the fill passes under them
        void words(Brush b, Rect clip) { var t = Kit.Ink(this, says, 12, b, FontWeights.SemiBold); t.MaxTextWidth = Math.Max(20, w - 62); t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; d.PushClip(new RectangleGeometry(clip)); d.DrawText(t, new(w - 14 - t.Width, (h - t.Height) / 2 - 0.5)); d.Pop(); }
        words(Kit.White(able ? 0.64 : 0.45), new(fill, 0, Math.Max(0, w - fill), h)); if (fill > 0) words(Kit.Of(Kit.Hex(0, 0.66)), new(0, 0, fill, h));
        var i = Kit.Ink(this, Glyph, 15, able ? Kit.Of(Kit.Hex(0, 0.78)) : Kit.White(0.45), null, Kit.Icons); d.DrawText(i, new(19 - i.Width / 2 + 1, (h - i.Height) / 2)); d.Pop();
    }
}

// MARK: drawn pieces

/// Something drawn that moves softly to a new value.
public abstract class Drawn : FrameworkElement {
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Drawn), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public void Go(double v, int ms = 600) { if (!double.IsFinite(v)) v = 0; Kit.To(this, ValueProperty, v, ms); }
    protected static StreamGeometry Arc(Point c, double r, double from, double to) {
        var g = new StreamGeometry(); double sweep = Math.Clamp(to - from, 0, 359.99); Point p(double a) => new(c.X + r * Math.Sin(a * Math.PI / 180), c.Y - r * Math.Cos(a * Math.PI / 180));
        using (var x = g.Open()) { x.BeginFigure(p(from), false, false); x.ArcTo(p(from + sweep), new(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false); } g.Freeze(); return g;
    }
    protected static Pen Line(Brush b, double w, DashStyle? dash = null) { var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round, DashCap = PenLineCap.Round }; if (dash != null) p.DashStyle = dash; return p; }
}
/// A ring that fills, 0 to 1.
public class Ring(double size, double width, Brush color) : Drawn {
    public Brush Color { get; set { field = value; InvalidateVisual(); } } = color;
    protected override Size MeasureOverride(Size s) => new(size, size);
    protected override void OnRender(DrawingContext d) { var c = new Point(ActualWidth / 2, ActualHeight / 2); var r = (size - width) / 2; d.DrawEllipse(null, new Pen(Kit.White(0.13), width), c, r, r); if (Value > 0.004) d.DrawGeometry(null, Line(Color, width), Arc(c, r, 0, 360 * Math.Min(1, Value))); }
}
/// A bar that fills, 0 to 1. A small mark can show where even use would be by now.
public class Meter(double height, Brush color) : Drawn {
    public double? Pace { get; set { field = value; InvalidateVisual(); } } public Brush Color { get; set { field = value; InvalidateVisual(); } } = color;
    protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 60 : s.Width, height + 4);
    protected override void OnRender(DrawingContext d) {
        double w = ActualWidth, r = height / 2; d.DrawRoundedRectangle(Kit.White(0.12), null, new(0, 2, w, height), r, r); if (Value > 0) d.DrawRoundedRectangle(Color, null, new(0, 2, Math.Max(height, w * Math.Min(1, Value)), height), r, r);
        if (Pace is { } p) d.DrawRoundedRectangle(Kit.White(0.7), null, new(Math.Clamp(w * p - 1, 0, w - 2), 0, 2, height + 4), 1, 1);
    }
}
/// A small line of the last minutes.
public class Spark(Color color, double? top) : FrameworkElement {
    double[] line = []; public void Set(IEnumerable<double> l) { line = [.. l]; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) {
        if (line.Length < 2) return; double m = Math.Max(top ?? 0, Math.Max(line.Max() * 1.15, 0.0001)), w = ActualWidth, h = ActualHeight; int n = Math.Max(19, line.Length - 1);
        Point at(int i) => new(w - (double)(line.Length - 1 - i) / n * w, h - 1 - line[i] / m * (h - 3)); var g = new StreamGeometry(); var f = new StreamGeometry(); var pts = Enumerable.Range(0, line.Length).Select(at).ToArray();
        using (var x = g.Open()) { x.BeginFigure(pts[0], false, false); x.PolyLineTo(pts[1..], true, true); } using (var x = f.Open()) { x.BeginFigure(new(pts[0].X, h), true, true); x.PolyLineTo(pts, false, false); x.LineTo(new(pts[^1].X, h), false, false); }
        d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(90, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90), null, f); d.DrawGeometry(null, new Pen(Kit.Of(color), 1.6) { LineJoin = PenLineJoin.Round }, g);
    }
}
/// Turns while something is going on, and stops by itself when nobody can see it.
public class Spinner : Drawn {
    readonly double size; readonly Brush color; readonly RotateTransform turn = new();
    public Spinner(double size, Brush color) { this.size = size; this.color = color; RenderTransform = turn; RenderTransformOrigin = new(0.5, 0.5); IsVisibleChanged += (_, _) => turn.BeginAnimation(RotateTransform.AngleProperty, IsVisible && !Kit.Calm ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever } : null); }
    protected override Size MeasureOverride(Size s) => new(size, size);
    protected override void OnRender(DrawingContext d) { var c = new Point(ActualWidth / 2, ActualHeight / 2); var r = size / 2 - 1.4; d.DrawEllipse(null, new Pen(Kit.White(0.16), 2.2), c, r, r); d.DrawGeometry(null, Line(color, 2.2), Arc(c, r, 0, 110)); }
}
/// Little bars that move while music plays.
public class Wave : StackPanel {
    readonly ScaleTransform[] bars; bool playing;
    public Wave(int n, double height, Brush color) { Orientation = Orientation.Horizontal; Height = height; bars = new ScaleTransform[n]; for (int i = 0; i < n; i++) { bars[i] = new(1, Rest(i)); Children.Add(new Rectangle { Width = 2.6, Height = height, RadiusX = 1.3, RadiusY = 1.3, Fill = color, Margin = new(i == 0 ? 0 : 2.6, 0, 0, 0), RenderTransform = bars[i], RenderTransformOrigin = new(0.5, 0.5) }); } IsVisibleChanged += (_, _) => Move(); VerticalAlignment = VerticalAlignment.Center; }
    static double Rest(int i) => 0.3 + 0.5 * Math.Abs(Math.Sin(i * 1.7 + 0.6));
    public bool Playing { set { if (playing != value) { playing = value; Move(); } } }
    void Move() { for (int i = 0; i < bars.Length; i++) bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, playing && IsVisible && !Kit.Calm ? new DoubleAnimation(0.22, 0.65 + 0.35 * Math.Abs(Math.Sin(i * 2.3 + 1)), TimeSpan.FromMilliseconds(330 + i * 67 % 210)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } } : null); }
}
/// Scrolls without the usual grey bar: a thin line shows where you are.
public class Scroll : Grid {
    readonly ScrollViewer view = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, PanningMode = PanningMode.VerticalOnly }; readonly Border mark = new() { Width = 3, CornerRadius = new(1.5), Background = Kit.White(0.32), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    public ScrollViewer View => view;
    public Scroll(UIElement child, double inset = 0) {
        view.Content = child; Children.Add(view); Children.Add(mark); mark.Margin = new(0, 0, inset, 0);
        view.ScrollChanged += (_, _) => { double all = view.ExtentHeight, seen = view.ViewportHeight; mark.Show(all > seen + 1); if (all <= seen + 1) return; mark.Height = Math.Max(24, seen * seen / all); mark.Margin = new(0, (seen - mark.Height) * view.VerticalOffset / (all - seen), inset, 0); };
        view.PreviewMouseWheel += (_, e) => { if (view.ExtentHeight <= view.ViewportHeight + 1 || e.OriginalSource is DependencyObject o && Over<FatSlider>(o)) return; view.ScrollToVerticalOffset(view.VerticalOffset - e.Delta * 0.45); e.Handled = true; };
    }
    static bool Over<T>(DependencyObject? o) { for (; o != null; o = o is Visual ? VisualTreeHelper.GetParent(o) : null) if (o is T) return true; return false; }
}
/// A box to write in, without any frame of its own.
public class Field : Grid {
    public TextBox Box { get; } readonly TextBlock hint;
    public Field(string placeholder, double size = 13.5, bool lines = false) {
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"); host.SetValue(UIElement.FocusableProperty, false); var t = new ControlTemplate(typeof(TextBox)) { VisualTree = host };
        Box = new() { Template = t, FontFamily = Kit.Words, FontSize = size, Foreground = Kit.White(0.95), CaretBrush = Brushes.White, SelectionBrush = Kit.Accent, SelectionOpacity = 0.5, Background = Brushes.Transparent, BorderThickness = new(0), Padding = new(0), VerticalContentAlignment = lines ? VerticalAlignment.Top : VerticalAlignment.Center, VerticalAlignment = lines ? VerticalAlignment.Stretch : VerticalAlignment.Center, FocusVisualStyle = null };
        if (lines) { Box.AcceptsReturn = true; Box.TextWrapping = TextWrapping.Wrap; Box.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; TextBlock.SetLineHeight(Box, size * 1.5); }
        hint = Kit.Label(placeholder, size, null, 0.45); hint.IsHitTestVisible = false; hint.Margin = new(2, 0, 0, 0); if (lines) hint.VerticalAlignment = VerticalAlignment.Top; Children.Add(hint); Children.Add(Box); Background = Brushes.Transparent; Box.Say(placeholder);
        Box.TextChanged += (_, _) => hint.Show(Box.Text.Length == 0); PreviewMouseLeftButtonDown += (_, _) => { PanelHost.NeedKeys?.Invoke(); if (!Box.IsKeyboardFocusWithin) Box.Focus(); };
    }
    public string Hint { set => hint.Text = value; }
}
