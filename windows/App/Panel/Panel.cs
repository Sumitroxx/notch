// Panel: what a page is, the list of pages, and the few things a page asks of the window around it.
using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Animation; using System.Windows.Threading;
namespace Blinkline;

public interface IPage {
    string Name { get; } string Glyph { get; } FrameworkElement View { get; }
    /// How tall it wants to be now. PanelPages.Resized tells when that changes while it is open.
    double Height { get; }
    void Shown(); void Hidden();
}
public static class PanelPages {
    static readonly Lazy<IReadOnlyList<IPage>> all = new(() => [new HomePage(), new ClaudePage(), new UsagePage(), new MusicPage(), new FocusPage(), new ControlsPage(), new ShelfPage(), new NotesPage(), new PcPage(), new SettingsPage()]);
    public static IReadOnlyList<IPage> All => all.Value;
    /// Pages of others that can be switched off in Settings too, such as Blinky.
    public static readonly List<string> Extra = [];
    /// Home and Settings always stay.
    public static IEnumerable<string> Optional => All.Select(p => p.Name).Where(n => n is not ("Home" or "Settings")).Concat(Extra);
    public static bool IsOn(string name) => name is "Home" or "Settings" || !Prefs.List("hiddenPages").Contains(name) && (name is not ("Claude" or "Usage") || Paths.Claude != null || ClaudeData.Seen);
    public static void Switch(string name, bool on) { var h = Prefs.List("hiddenPages"); if (on) h.Remove(name); else h.Add(name); Prefs.Set("hiddenPages", h.Order()); }
    public static IPage? Find(string name) => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    public static event Action<IPage>? Resized; internal static void Grew(IPage p) => Resized?.Invoke(p);
}
/// The window around the pages fills these in. A page works without them too.
public static class PanelHost {
    /// Opens another page by its name.
    public static Action<string>? Go; public static Action? Close;
    /// Something is about to be typed: give the window the keyboard.
    public static Action? NeedKeys;
    /// True while a drag is on, so the panel must not close when the pointer leaves it.
    public static Action<bool>? Hold;
    /// A short line at the bottom of the open page. Said also fires when no page is open.
    public static event Action<string>? Said; internal static Page? Open;
    public static void Say(string s) => Kit.Ui(() => { Open?.Toast(s); Said?.Invoke(s); });
}

/// What all pages share: the frame, scrolling when it is long, timers that only run while it is open, and calm failure.
public abstract class Page : IPage {
    public const double Width = 640, Inner = Width - 32, Tallest = 560;
    public abstract string Name { get; } public abstract string Glyph { get; }
    protected readonly StackPanel Body = new() { Width = Inner, Margin = new(16, 6, 16, 16) }; readonly Grid frame = new() { Width = Width }; readonly Border toast = new() { Height = 32, CornerRadius = new(16), Background = Kit.Of(Kit.Hex(0x2A2A30)), BorderBrush = Kit.White(0.14), BorderThickness = new(1), Padding = new(15, 0, 15, 1), Margin = new(0, 0, 0, 14), Opacity = 0, IsHitTestVisible = false };
    readonly List<DispatcherTimer> timers = []; bool built; DispatcherTimer? fade; protected bool Up { get; private set; }
    public FrameworkElement View { get { Make(); return frame; } }
    public double Height { get { Make(); if (!Up) Safe(Fresh); Body.Measure(new(Width, double.PositiveInfinity)); return Math.Min(Tallest, Math.Ceiling(Body.DesiredSize.Height)); } }
    void Make() {
        if (built) return; built = true; TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Ideal); frame.UseLayoutRounding = true;
        frame.Children.Add(new Scroll(Body, 5)); frame.Children.Add(toast.At(HorizontalAlignment.Center, VerticalAlignment.Bottom)); Safe(Build); Body.SizeChanged += (_, _) => { if (Up) PanelPages.Grew(this); };
    }
    /// Makes the pieces, once.
    protected abstract void Build();
    /// Fills in what is true now. Called when the page opens, and by whatever the page listens to.
    protected virtual void Fresh() { }
    protected virtual void Opened() { } protected virtual void Closed() { }
    public void Shown() { Make(); if (Up) return; Up = true; PanelHost.Open = this; Safe(Fresh); Safe(Opened); foreach (var t in timers) t.Start(); Safe(() => Kit.Arrive(Body)); }
    public void Hidden() { if (!Up) return; Up = false; if (PanelHost.Open == this) PanelHost.Open = null; foreach (var t in timers) t.Stop(); Safe(Closed); }
    /// Repeats only while the page is open.
    protected void Every(double seconds, Action f) { var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(seconds) }; t.Tick += (_, _) => Safe(f); timers.Add(t); if (Up) t.Start(); }
    /// For events of the services: brings them to this thread, and drops them while the page is closed.
    protected void Soon() => Kit.Ui(() => { if (Up) Safe(Fresh); });
    protected static void Safe(Action f) { try { f(); } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } }
    protected static async void Later(Func<Task> f) { try { await f(); } catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); } }
    protected void Add(params ReadOnlySpan<UIElement> l) { foreach (var e in l) { if (Body.Children.Count > 0 && e is FrameworkElement f) f.Margin = new(f.Margin.Left, f.Margin.Top + 10, f.Margin.Right, f.Margin.Bottom); Body.Children.Add(e); } }
    internal void Toast(string s) {
        toast.Child = Kit.Bold(s, 12.5); Kit.To(toast, UIElement.OpacityProperty, 1, 160); fade?.Stop(); fade = new() { Interval = TimeSpan.FromSeconds(Math.Clamp(1.4 + s.Length * 0.035, 2, 5)) }; var f = fade; f.Tick += (_, _) => { f.Stop(); Kit.To(toast, UIElement.OpacityProperty, 0, 300); }; f.Start();
    }
}
