// Pages, part two: Focus, Controls, Shelf, Notes with the teleprompter, PC and Settings.
using System.Windows; using System.Windows.Automation; using System.Windows.Automation.Peers; using System.Windows.Automation.Provider; using System.Windows.Controls; using System.Windows.Input; using System.Windows.Media; using System.Windows.Shapes;
namespace Blinkline;

// MARK: Focus

public sealed class FocusPage : Page {
    public override string Name => "Focus"; public override string Glyph => Glyphs.Timer; static readonly int[] picks = [5, 15, 25, 45, 60];
    readonly Dial dial = new(); readonly TextBlock head = Kit.Label("How long?", 19, FontWeights.SemiBold), sub = Kit.Soft("Turn the dial, or pick one", 12.5), startWord = Kit.Bold("", 13.5, 1), rest = Kit.Bold("Take a break", 13); readonly List<Chip> minutes = []; StackPanel choose = null!, run = null!, breaks = null!; Press start = null!; Chip pause = null!, skip = null!; Toggle cycle = null!, dim = null!; readonly WeekBars week = new();
    protected override void Build() {
        foreach (var m in picks) minutes.Add(new(m.ToString(), () => { FocusTimer.Minutes = m; Fresh(); }, null, false, m + " minutes")); choose = Kit.Row(6, [.. minutes]); pause = new("Pause", () => { if (FocusTimer.Paused) FocusTimer.Resume(); else FocusTimer.Pause(); }, Glyphs.Pause, true); run = Kit.Row(6, pause, new Chip("5 min", () => FocusTimer.Add(5), Glyphs.Plus, false, "Add 5 minutes"), new Chip("Stop", FocusTimer.Stop, Glyphs.Stop));
        start = new(new Border { Height = 38, CornerRadius = new(19), Background = Kit.Accent, Padding = new(18, 0, 20, 1), Child = Kit.Row(9, Kit.Icon(Glyphs.Play, 12, 1), startWord) }, () => FocusTimer.Start(FocusTimer.Minutes), "Start") { HorizontalAlignment = HorizontalAlignment.Left }; cycle = new("Repeat with breaks", "Focus, short break, focus again", FocusTimer.Cycle, v => FocusTimer.Cycle = v);
        var mid = new Grid { Height = 186 }; var top = Kit.Column(14, Kit.Column(2, head.At(HorizontalAlignment.Left), sub.At(HorizontalAlignment.Left)), new Grid { Children = { choose, run } }, start); top.VerticalAlignment = VerticalAlignment.Top; cycle.VerticalAlignment = VerticalAlignment.Bottom; mid.Children.Add(top); mid.Children.Add(cycle);
        var row = Kit.Side(26, (186, dial), (-1, mid), (106, week)); row.Margin = new(6, 2, 8, 4); breaks = Kit.Row(6, new Chip("1 min", () => FocusTimer.StartBreak(1)), new Chip("5 min", () => FocusTimer.StartBreak(5)), new Chip("15 min", () => FocusTimer.StartBreak(15))); skip = new("Skip it", FocusTimer.Skip, null, true) { Tint = Kit.Of(Kit.Hex(0x2F9A63)) }; dim = new("", null, BreakScreen.On, v => BreakScreen.On = v, "Dim the screen during breaks") { MinHeight = 0 };
        var bar = Kit.Tile(Kit.Side(12, (0, Kit.Icon(Glyphs.Cup, 15, 1)), (0, rest), (0, new Grid { Children = { breaks, skip } }), (-1, Kit.Soft("Dim the screen", 12.5).At(HorizontalAlignment.Right)), (0, dim)), 18, new(16, 0, 15, 0)); ((TextBlock)((Grid)bar.Child).Children[0]).Foreground = Kit.Of(Kit.Good); bar.Height = 48; Add(row, bar);
        dial.Turned += m => { FocusTimer.Minutes = m; Fresh(); }; FocusTimer.Changed += Soon; Every(1, Tick);
    }
    protected override void Fresh() {
        bool on = FocusTimer.Active; choose.Show(!on); run.Show(on); start.Visibility = on ? Visibility.Hidden : Visibility.Visible; foreach (var (c, m) in minutes.Zip(picks)) c.On = m == FocusTimer.Minutes; startWord.Text = FocusTimer.Minutes == 1 ? "Start 1 minute" : $"Start {FocusTimer.Minutes} minutes"; pause.Title = FocusTimer.Paused ? "Resume" : "Pause"; pause.Glyph = FocusTimer.Paused ? Glyphs.Play : Glyphs.Pause;
        head.Text = !on ? "How long?" : FocusTimer.Resting ? "Take a break" : FocusTimer.Paused ? "Paused" : "Stay with it"; sub.Text = !on ? "Turn the dial, or pick one" : FocusTimer.EndsAt is { } e ? "Ends at " + Kit.Time(e.ToLocalTime()) : "Press resume to go on"; breaks.Show(!FocusTimer.Resting); skip.Show(FocusTimer.Resting); rest.Text = FocusTimer.Resting ? "On a break" : "Take a break"; cycle.IsChecked = FocusTimer.Cycle; dim.IsChecked = BreakScreen.On; week.Read(); Tick();
    }
    void Tick() { FocusTimer.Check(); dial.Read(); }
}
/// Turn it like a kitchen timer. While it runs, it winds back to zero.
public class Dial : Drawn {
    bool turning; int minutes = 25; public event Action<int>? Turned;
    public Dial() { Width = Height = 186; Focusable = true; FocusVisualStyle = Press.Ring(); this.Say("Minutes"); Value = 25 / 60.0; }
    public void Read() { bool on = FocusTimer.Active; if (!turning) minutes = FocusTimer.Minutes; Go(on ? FocusTimer.Share : Math.Min(1, minutes / 60.0), on ? 950 : turning ? 90 : 420); InvalidateVisual(); }
    void Set(int m) { m = Math.Clamp(m, 1, 60); if (m == minutes) return; minutes = m; Turned?.Invoke(m); }
    void Turn(MouseEventArgs e) { var p = e.GetPosition(this); var a = Math.Atan2(p.X - ActualWidth / 2, ActualHeight / 2 - p.Y) * 180 / Math.PI; if (a < 0) a += 360; var m = Math.Max(1, (int)Math.Round(a / 6)); if (minutes > 50 && m < 12) m = 60; else if (minutes < 10 && m > 48) m = 1; Set(m); }          // it stops at both ends instead of jumping over zero
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (FocusTimer.Active) return; turning = true; CaptureMouse(); PanelHost.Hold?.Invoke(true); Turn(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (turning) Turn(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnLostMouseCapture(MouseEventArgs e) { if (turning) { turning = false; PanelHost.Hold?.Invoke(false); } }
    protected override void OnMouseWheel(MouseWheelEventArgs e) { if (FocusTimer.Active) return; Set(minutes + Math.Sign(e.Delta)); e.Handled = true; }
    protected override void OnKeyDown(KeyEventArgs e) { var d = e.Key switch { Key.Up or Key.Right => 1, Key.Down or Key.Left => -1, Key.PageUp => 5, Key.PageDown => -5, _ => 0 }; if (d == 0 || FocusTimer.Active) return; Set(minutes + d); e.Handled = true; }
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer(Dial d) : FrameworkElementAutomationPeer(d), IRangeValueProvider {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider; public override object? GetPattern(PatternInterface p) => p == PatternInterface.RangeValue ? this : base.GetPattern(p);
        public bool IsReadOnly => FocusTimer.Active; public double LargeChange => 5; public double SmallChange => 1; public double Minimum => 1; public double Maximum => 60; public double Value => d.minutes; public void SetValue(double v) { if (!FocusTimer.Active) d.Set((int)Math.Round(v)); }
    }
    protected override void OnRender(DrawingContext d) {
        double r = ActualWidth / 2; var c = new Point(r, r); bool on = FocusTimer.Active; Brush tint = FocusTimer.Resting ? Kit.Of(Kit.Good) : Kit.AccentLight; d.DrawEllipse(Kit.White(0.065), null, c, r - 18, r - 18);
        if (on) { var y = c.Y + (r - 18) * (1 - 2 * Value); d.PushClip(new EllipseGeometry(c, r - 18, r - 18)); var a = ((SolidColorBrush)tint).Color; d.DrawRectangle(new LinearGradientBrush(Color.FromArgb(74, a.R, a.G, a.B), Color.FromArgb(22, a.R, a.G, a.B), 90), null, new(0, y, 2 * r, 2 * r)); d.Pop(); }
        for (int i = 0; i < 60; i++) { bool big = i % 5 == 0, lit = i < Value * 60 - 0.01; double a = i * Math.PI / 30, x = Math.Sin(a), y = -Math.Cos(a), l = big ? 11 : 7; d.DrawLine(new Pen(lit ? tint : Kit.White(big ? 0.4 : 0.17), big ? 3 : 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new(c.X + x * (r - 2), c.Y + y * (r - 2)), new(c.X + x * (r - 2 - l), c.Y + y * (r - 2 - l))); }
        if (!on) { double a = Value * 2 * Math.PI; d.DrawEllipse(Brushes.White, null, new(c.X + Math.Sin(a) * (r - 31), c.Y - Math.Cos(a) * (r - 31)), 7, 7); }
        var n = Kit.Ink(this, on ? Kit.Clock(Math.Ceiling(FocusTimer.Remaining.TotalSeconds)) : minutes.ToString(), on ? 35 : 48, Brushes.White, FontWeights.SemiBold, Kit.Display); var s = Kit.Ink(this, on ? FocusTimer.Paused ? "paused" : FocusTimer.Resting ? "break" : "left" : minutes == 1 ? "minute" : "minutes", 12.5, Kit.White(0.62)); double top = c.Y - (n.Height + s.Height - 6) / 2; d.DrawText(n, new(c.X - n.Width / 2, top - 2)); d.DrawText(s, new(c.X - s.Width / 2, top + n.Height - 7));
    }
}
/// Minutes of focus on each of the last seven days.
public class WeekBars : FrameworkElement {
    int[] v = new int[7]; public WeekBars() { Height = 176; VerticalAlignment = VerticalAlignment.Center; } public void Read() { v = [.. Enumerable.Range(0, 7).Select(i => FocusTimer.On(DateTime.Now.AddDays(i - 6)))]; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) {
        double w = ActualWidth, b = (w - 6 * 5) / 7, top = Math.Max(30, v.Max()), y0 = 26, h = 104; d.DrawText(Kit.Ink(this, "This week", 12, Kit.White(0.96), FontWeights.SemiBold), new(0, 0));
        for (int i = 0; i < 7; i++) { var x = i * (b + 5); d.DrawRoundedRectangle(Kit.White(0.09), null, new(x, y0, b, h), 3.5, 3.5); if (v[i] > 0) { var k = Math.Max(7, h * v[i] / top); d.DrawRoundedRectangle(i == 6 ? Kit.AccentLight : Kit.Accent, null, new(x, y0 + h - k, b, k), 3.5, 3.5); } var t = Kit.Ink(this, Kit.Day(DateTime.Now.AddDays(i - 6))[..1], 10, Kit.White(i == 6 ? 0.92 : 0.5), FontWeights.SemiBold); d.DrawText(t, new(x + (b - t.Width) / 2, y0 + h + 5)); }
        d.DrawText(Kit.Ink(this, v[6] > 0 ? Kit.Span(TimeSpan.FromMinutes(v[6])) + " today" : "Nothing yet today", 11.5, Kit.White(0.62)), new(0, y0 + h + 28));
    }
}

// MARK: Controls

public sealed class ControlsPage : Page {
    public override string Name => "Controls"; public override string Glyph => Glyphs.Sliders; internal Switches S = null!; readonly StackPanel all = new(), colors = new() { Orientation = Orientation.Horizontal }; readonly Border mirror = new(); Tile picked = null!; Mirror? camera;
    protected override void Build() {
        S = new(50, true, () => Look(true)); UIElement[] l = [S.Wifi, S.Mic, S.Lock, S.Off, S.Shot, S.Pick, S.Read, S.Mirror]; var grid = Kit.Tile(Kit.Side(0, [.. l.Select(e => (-1.0, e))]), 20, new(6, 15, 6, 13)); picked = Kit.Tile(Kit.Side(12, (0, Kit.Soft("Picked colors")), (-1, colors)), 18, new(15, 0, 15, 0)); picked.Height = 44;
        foreach (var e in new FrameworkElement[] { Kit.Side(10, (-1, S.Awake), (-1, S.Dark)), Kit.Side(10, (-1, S.Volume), (-1, S.Light)), grid, picked }) { if (all.Children.Count > 0) e.Margin = new(0, 10, 0, 0); all.Children.Add(e); } Add(all); Body.Children.Add(mirror.Show(false)); Pc.ReadingChanged += Soon; Pc.AwakeChanged += Soon; Every(1.5, () => Later(() => S.Refresh(false)));
    }
    protected override void Opened() => Later(() => S.Refresh(true)); protected override void Closed() => Look(false);
    protected override void Fresh() { S.Read.On = Pc.Reading; Later(() => S.Refresh(false)); colors.Children.Clear(); foreach (var h in ColorPicker.Lately) { Brush b; try { b = (Brush)new BrushConverter().ConvertFromString(h)!; } catch { continue; } colors.Children.Add(new Press(new Ellipse { Width = 22, Height = 22, Fill = b, Stroke = Kit.White(0.25), StrokeThickness = 1, ToolTip = h }, () => { if (ClipHistory.Copy(h)) PanelHost.Say(h + " copied"); }, "Copy " + h) { Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }); } picked.Show(colors.Children.Count > 0); }
    void Look(bool on) { if (on == (camera != null)) return; if (on) { camera = new(() => Look(false)); mirror.Child = camera; camera.Start(); } else { camera!.Stop(); camera = null; mirror.Child = null; } mirror.Show(on); all.Show(!on); }
}

// MARK: Shelf

public sealed class ShelfPage : Page {
    public override string Name => "Shelf"; public override string Glyph => Glyphs.Shelf; readonly StackPanel all = new(); ShelfItem? picked; bool over;
    protected override void Build() { Add(all); View.AllowDrop = true; View.DragEnter += Hover; View.DragOver += Hover; View.DragLeave += (_, _) => { over = false; Edge(); }; View.Drop += (_, e) => { over = false; if (!ShelfStore.Take(e.Data)) { Edge(); if (!e.Data.GetDataPresent(ShelfStore.Mark)) PanelHost.Say("I can't keep that"); } e.Handled = true; }; ShelfStore.Changed += Soon; ClipHistory.Changed += Soon; }
    void Hover(object s, DragEventArgs e) { bool ok = ShelfStore.CanTake(e.Data); e.Effects = ok ? DragDropEffects.Copy | DragDropEffects.Link & e.AllowedEffects : DragDropEffects.None; e.Handled = true; if (ok != over) { over = ok; Edge(); } }
    Rectangle? edge; void Edge() { if (edge != null) { edge.Stroke = over ? Kit.AccentLight : Kit.White(0.2); edge.Fill = over ? Kit.AccentSoft : Brushes.Transparent; } }
    protected override void Fresh() {
        all.Children.Clear(); edge = null; void add(FrameworkElement e) { if (all.Children.Count > 0) e.Margin = new(0, 10, 0, 0); all.Children.Add(e); } var l = ShelfStore.Items; if (picked != null && !l.Contains(picked)) picked = null;
        if (l.Count == 0) { edge = new() { RadiusX = 20, RadiusY = 20, StrokeThickness = 1.4, StrokeDashArray = [5, 6], StrokeDashCap = PenLineCap.Round, Stroke = Kit.White(0.2) }; add(new Grid { Height = 150, Children = { edge, Kit.Missing(Glyphs.Into, "Drag anything here", "Files, images and text wait here until you need them in another app.") } }); }
        else {
            add(Kit.Side(8, (-1, Kit.Soft(l.Count == 1 ? "1 item" : $"{l.Count} items").Pad(4)), (0, new Chip("Clear", () => { picked = null; ShelfStore.Clear(); }, Glyphs.Close)))); var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6, Margin = new(-4) }; foreach (var i in l) g.Children.Add(Cell(i)); add(new Grid { Children = { l.Count > 12 ? new Scroll(g) { Height = 216 } : g } });
            if (picked is { } p) { var acts = new List<UIElement> { new Chip("Copy", () => PanelHost.Say(ShelfStore.Copy(p) ? "Copied" : "The clipboard is busy"), Glyphs.Copy, true) }; if (p.File is { } f) { acts.Add(new Chip("Open", () => { Pc.Start(f); PanelHost.Close?.Invoke(); }, Glyphs.Open)); acts.Add(new Chip("Show in folder", () => { Pc.Start("explorer.exe", $"/select,\"{f}\""); PanelHost.Close?.Invoke(); }, Glyphs.Folder)); } acts.Add(new Chip("Remove", () => ShelfStore.Remove(p), Glyphs.Trash)); add(Kit.Tile(Kit.Side(14, (-1, Kit.Bold(p.Name, 12.5)), (0, Kit.Row(6, [.. acts]))), 18, new(15, 9, 10, 9))); }
        }
        if (!ClipHistory.On || ClipHistory.Items.Count == 0) return; var c = new StackPanel(); c.Children.Add(Kit.Side(8, (-1, Kit.Bold("Copied lately", 12)), (0, new Chip("Clear", ClipHistory.Clear))));
        foreach (var t in ClipHistory.Items.Take(4)) { var w = Kit.Label(t.Trim().Pre(300).ReplaceLineEndings(" "), 12.5, null, 0.9); var p = new Press(new Border { Height = 30, CornerRadius = new(10), Background = Kit.White(0.07), Padding = new(12, 0, 12, 1), Child = w }, () => { if (ClipHistory.Copy(t)) PanelHost.Say("Copied"); }, "Copy " + w.Text) { Down = 0.985, Margin = new(0, 6, 0, 0) }; c.Children.Add(p); } add(Kit.Tile(c, 18, new(13, 10, 13, 13)));
    }
    FrameworkElement Cell(ShelfItem i) {
        bool on = i == picked; var face = new Grid { Height = 54 }; if (i.File is { } f) { var img = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 54 }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); var icon = Kit.Icon(System.IO.Directory.Exists(f) ? Glyphs.Folder : i.IsImage ? Glyphs.Photo : Glyphs.Page, 26, 0.6); face.Children.Add(icon); face.Children.Add(img); Later(async () => { if (await ShelfStore.Thumb(f) is { } s) { img.Source = s; icon.Show(false); } }); }
        else { var t = Kit.Label(i.Text!.Trim().Pre(160), 9.5, null, 0.75); t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Top; t.LineHeight = 12; face.Children.Add(t); }
        var name = Kit.Label(i.Name, 11, FontWeights.Medium, 0.86).At(HorizontalAlignment.Center).Pad(0, 6); var tile = Kit.Tile(new StackPanel { Children = { face, name } }, 15, new(9, 9, 9, 7)); tile.Tint = on ? Kit.AccentSoft : null; if (on) tile.BorderBrush = Kit.AccentLight; var x = new Press(new Border { Width = 20, Height = 20, CornerRadius = new(10), Background = Kit.Of(Kit.Hex(0x3A3A42)), Child = Kit.Icon(Glyphs.Close, 8, 1) }, () => ShelfStore.Remove(i), "Remove " + i.Name) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 5, 5, 0), Visibility = Visibility.Collapsed };
        var p = new Press(tile, () => { picked = on ? null : i; Fresh(); }, i.Name) { Down = 0.96 }; var cell = new Grid { Margin = new(4), Children = { p, x } }; cell.MouseEnter += (_, _) => { tile.Hover = true; x.Show(true); }; cell.MouseLeave += (_, _) => { tile.Hover = false; x.Show(false); };
        Point? from = null; p.PreviewMouseLeftButtonDown += (_, e) => from = e.GetPosition(null); p.PreviewMouseLeftButtonUp += (_, _) => from = null;
        p.PreviewMouseMove += (_, e) => { if (from is not { } a || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(null) - a).Length < 6) return; from = null; p.ReleaseMouseCapture(); PanelHost.Hold?.Invoke(true); try { var d = ShelfStore.Pack(i); d.SetData(ShelfStore.Mark, "1"); DragDrop.DoDragDrop(p, d, DragDropEffects.Copy | DragDropEffects.Link); } catch { } finally { PanelHost.Hold?.Invoke(false); } }; return cell;
    }
}

// MARK: Notes and teleprompter

public sealed class NotesPage : Page {
    public override string Name => "Notes"; public override string Glyph => Glyphs.Pen; readonly Field field = new("Write a note, or paste a script and read it like a teleprompter.", 14, true); readonly TextBlock count = Kit.Soft("Saved as you type"); Chip copy = null!; readonly StackPanel write = new(), read = new(); bool own; TimeSpan last; double y; bool rolling; readonly TextBlock script = new() { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Width = 520, FontWeight = FontWeights.SemiBold, FontFamily = Kit.Display, Foreground = Brushes.White }; readonly TranslateTransform move = new(); Round play = null!; FatSlider speed = null!, size = null!;
    static double Speed { get => Math.Clamp(Prefs.Num("promptSpeed", 34), 8, 120); set => Prefs.Set("promptSpeed", value); } static double Size { get => Math.Clamp(Prefs.Num("promptSize", 27), 16, 48); set => Prefs.Set("promptSize", value); }
    /// Reading a script aloud right now. The window can hide its tabs meanwhile.
    public bool Prompting { get; private set; }
    protected override void Build() {
        var box = Kit.Tile(field, 18, new(15, 12, 11, 12)); box.Height = 186; field.Box.TextChanged += (_, _) => { own = true; NotesStore.Text = field.Box.Text; own = false; Count(); }; copy = new("Copy", () => { if (ClipHistory.Copy(NotesStore.Text)) PanelHost.Say("Copied"); }, Glyphs.Copy); field.Box.GotKeyboardFocus += (_, _) => box.Hover = true; field.Box.LostKeyboardFocus += (_, _) => box.Hover = false;
        write.Children.Add(box); write.Children.Add(Kit.Side(8, (-1, count.Pad(4)), (0, copy), (0, new Chip("Paste", () => { if (ClipHistory.Now is { Length: > 0 } t) NotesStore.Append(t.ReplaceLineEndings("\n")); }, Glyphs.Paste)), (0, new Chip("Start teleprompter", () => Prompt(true), Glyphs.Play, true))).Pad(0, 10)); NotesStore.Changed += () => { if (!own) Soon(); };
        script.RenderTransform = move; var stage = new Canvas { Height = 196, ClipToBounds = true, Background = Brushes.Transparent, Children = { script }, OpacityMask = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1), GradientStops = { new(Color.FromArgb(0, 0, 0, 0), 0), new(Colors.Black, 0.1), new(Colors.Black, 0.5), new(Color.FromArgb(46, 0, 0, 0), 1) } } }; Canvas.SetLeft(script, (Inner - 520) / 2); stage.MouseLeftButtonDown += (_, _) => Roll(!rolling); stage.MouseWheel += (_, e) => { y = Math.Clamp(y - e.Delta * 0.4, 0, script.ActualHeight); Put(); e.Handled = true; };
        play = new(Glyphs.Play, 38, () => Roll(!rolling), "Play or pause") { On = true }; speed = new(Glyphs.Speed, "Speed", Kit.Hex(0xF4F4F7), v => Speed = 8 + v * 112) { Value = (Speed - 8) / 112 }; size = new(Glyphs.TextSize, "Text size", Kit.Hex(0xF4F4F7), v => { Size = 16 + v * 32; Shape(); }) { Value = (Size - 16) / 32 }; read.Children.Add(stage); read.Children.Add(Kit.Side(10, (0, play), (0, new Round(Glyphs.Prev, 38, () => { y = 0; Put(); }, "Back to the start")), (-1, speed), (-1, size), (0, new Chip("Done", () => Prompt(false), Glyphs.Close))).Pad(0, 12)); Add(new Grid { Children = { write, read.Show(false) } });
    }
    protected override void Fresh() { if (field.Box.Text != NotesStore.Text) field.Box.Text = NotesStore.Text; Count(); }
    void Count() { int n = NotesStore.Words; count.Text = n == 0 ? "Saved as you type" : $"{(n == 1 ? "1 word" : n + " words")}, about {Kit.Clock(n / 2.5)} to read"; copy.Show(n > 0); }
    protected override void Closed() { Prompt(false); NotesStore.Flush(); }
    void Shape() { script.FontSize = Size; script.LineHeight = Size * 1.42; } void Put() => move.Y = 34 - y;
    public void Prompt(bool on) {
        if (on == Prompting) return; if (on && NotesStore.Words == 0) { PanelHost.Say("Write or paste a script first"); return; } Prompting = on; Roll(false); if (on) { script.Text = NotesStore.Text; Shape(); y = 0; Put(); } write.Show(!on); read.Show(on); if (on) Later(async () => { await Task.Delay(1400); if (Prompting && Up && y == 0) Roll(true); });
    }
    void Roll(bool on) { if (on == rolling) return; rolling = on; play.Glyph = on ? Glyphs.Pause : Glyphs.Play; last = TimeSpan.Zero; if (on) CompositionTarget.Rendering += Step; else CompositionTarget.Rendering -= Step; }
    void Step(object? s, EventArgs e) { var t = ((RenderingEventArgs)e).RenderingTime; if (last != TimeSpan.Zero) y += Speed * Math.Min(0.1, (t - last).TotalSeconds); last = t; if (y >= script.ActualHeight) { y = script.ActualHeight; Roll(false); } Put(); }
}

// MARK: PC

public sealed class PcPage : Page {
    public override string Name => "PC"; public override string Glyph => Glyphs.Pulse; sealed record Look(double Cpu, double Used, double Total, double Down, double Up, double Free, double Disk, Pc.BatteryState? Battery, IReadOnlyList<Pc.AppUse> Apps);
    readonly Queue<double> cpu = new(), mem = new(), net = new(); readonly TextBlock verdict = Kit.Bold("Checking your PC"), disk = Kit.Soft("", 11.5); readonly Ellipse dot = new() { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Fill = Kit.White(0.35) }; readonly StackPanel apps = new(); Card a = null!, b = null!, c = null!, d = null!; bool busy, sample; string? armed; Look? now;
    sealed class Card { public readonly TextBlock Name, Value = Kit.Digits("–", 20), Note = Kit.Soft(" ", 11); public readonly Spark Line; public readonly Meter Bar; public readonly Tile View; public Card(string name, Color color, double? top, bool bar) { Name = Kit.Soft(name, 11.5); Line = new(color, top) { Height = 30, VerticalAlignment = VerticalAlignment.Bottom }; Bar = new(5, Kit.Of(color)) { VerticalAlignment = VerticalAlignment.Bottom, Margin = new(13, 0, 13, 12) }; View = new(18) { Height = 114, ClipToBounds = true, Child = new Grid { Children = { bar ? Bar : Line, new StackPanel { Margin = new(13, 11, 8, 0), Children = { Name.At(HorizontalAlignment.Left), Value.At(HorizontalAlignment.Left), Note.At(HorizontalAlignment.Left) } } } } }; View.SizeChanged += (_, _) => View.Clip = new RectangleGeometry(new(View.RenderSize), 18, 18); } }
    protected override void Build() {
        a = new("Processor", Kit.Hex(0x4C9BFF), 1, false); b = new("Memory", Kit.Hex(0x9A8BFF), 1, false); c = new("Network", Kit.Hex(0x3CCBA8), null, false); d = new("Battery", Kit.Good, 1, true); var top = Kit.Tile(Kit.Side(11, (0, dot), (-1, verdict)), 18, new(16, 0, 14, 0)); top.Height = 44;
        Add(top, Kit.Side(10, (-1, a.View), (-1, b.View), (-1, c.View), (-1, d.View)), Kit.Tile(Kit.Column(6, Kit.Side(8, (-1, Kit.Bold("Using the most memory", 12)), (0, disk)), apps), 18, new(15, 12, 12, 8))); apps.MinHeight = 160; Every(2, Read);
    }
    protected override void Opened() { if (!sample) { cpu.Clear(); mem.Clear(); net.Clear(); } Read(); } protected override void Fresh() { if (now != null) Draw(now); }
    void Read() { if (busy || sample) return; busy = true; Later(async () => { try { var l = await Task.Run(() => { var (u, t) = Pc.Memory; var (dn, up) = Pc.Network; var (f, all) = Pc.Disk; return new Look(Pc.Cpu, u, t, dn, up, f, all, Pc.Battery, Pc.TopApps(5)); }); if (!sample) Push(l); } finally { busy = false; } }); }
    internal void Push(object look) { var l = (Look)look; now = l; void add(Queue<double> q, double v) { q.Enqueue(v); if (q.Count > 40) q.Dequeue(); } add(cpu, l.Cpu); add(mem, l.Total > 0 ? l.Used / l.Total : 0); add(net, l.Down + l.Up); if (Up) Draw(l); }
    static string Rate(double v) => v >= 1e6 ? (v / 1e6).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB/s" : $"{v / 1e3:0} KB/s";
    void Draw(Look l) {
        double m = l.Total > 0 ? l.Used / l.Total : 0, full = l.Disk > 0 ? 1 - l.Free / l.Disk : 0; var big = l.Apps.Count > 0 ? $" {l.Apps[0].Name} is using the most: {Kit.Bytes(l.Apps[0].Memory)}." : "";
        var (s, col) = m > 0.92 ? ("Memory is very full, so everything feels slow." + big, Kit.Hot) : l.Cpu > 0.85 ? ("The processor is working flat out." + (l.Apps.Count > 0 ? $" Busiest: {l.Apps.MaxBy(x => x.Cpu)!.Name}." : ""), Kit.Hot) : m > 0.82 ? ("Memory is getting tight." + big, Kit.Amber) : full > 0.93 ? ($"The disk is nearly full: {Kit.Bytes(l.Free)} left.", Kit.Amber) : l.Battery is { Plugged: false, Percent: <= 15 } ? ("The battery is nearly empty.", Kit.Amber) : ("Your PC is running well.", Kit.Good);
        verdict.Text = s; dot.Fill = Kit.Of(col); a.Value.Text = $"{l.Cpu * 100:0}%"; a.Note.Text = Environment.ProcessorCount + " threads"; a.Line.Set(cpu); b.Value.Text = l.Total > 0 ? $"{m * 100:0}%" : "–"; b.Note.Text = l.Total > 0 ? "of " + Kit.Bytes(l.Total) : "Not available here"; b.Line.Set(mem); c.Value.Text = Rate(l.Down); c.Note.Text = "up " + Rate(l.Up); c.Line.Set(net); disk.Text = l.Disk > 0 && l.Battery != null ? Kit.Bytes(l.Free) + " of disk free" : "";
        if (l.Battery is { } p) { d.Name.Text = "Battery"; d.Value.Text = p.Percent + "%"; d.Note.Text = p.Charging ? "Charging" : p.Plugged ? "Plugged in" : p.Left is { } t ? Kit.Span(t) + " left" : "On battery"; d.Bar.Color = Kit.Of(p.Percent <= 20 && !p.Plugged ? Kit.Hot : Kit.Good); d.Bar.Go(p.Percent / 100.0); } else { d.Name.Text = "Disk"; d.Value.Text = l.Disk > 0 ? $"{full * 100:0}%" : "–"; d.Note.Text = l.Disk > 0 ? Kit.Bytes(l.Free) + " free" : "Not available here"; d.Bar.Color = Kit.Of(full > 0.93 ? Kit.Amber : Kit.Good); d.Bar.Go(full); }
        if (apps.IsMouseOver && armed != null) return; apps.Children.Clear(); if (l.Apps.Count == 0) { apps.Children.Add(Kit.Missing(Glyphs.Pulse, "No apps to show", "Not available here", 150)); return; } foreach (var x in l.Apps) apps.Children.Add(Row(x, l.Apps[0].Memory));
    }
    FrameworkElement Row(Pc.AppUse x, double most) {
        var icon = new Image { Width = 20, Height = 20 }; var none = Kit.Icon(Glyphs.Page, 14, 0.5); if (x.File != null) Later(async () => { if (await ShelfStore.Thumb(x.File, 48) is { } s) { icon.Source = s; none.Show(false); } }); var bar = new Meter(6, Kit.Of(Kit.Hex(0x9A8BFF))) { Value = x.Memory / most, VerticalAlignment = VerticalAlignment.Center }; var n = Kit.Digits(Kit.Bytes(x.Memory), 12, 0.92).At(HorizontalAlignment.Right); FrameworkElement quit = new Border(); 
        if (x.CanQuit) { Chip? q = null; q = new(armed == x.Key ? "Sure?" : "Quit", () => { if (armed == x.Key) { armed = null; if (!Pc.Quit(x.Key)) PanelHost.Say("It didn't close"); q!.Title = "Quit"; q.On = false; } else { armed = x.Key; q!.Title = "Sure?"; q.On = true; Later(async () => { await Task.Delay(3000); if (armed == x.Key) armed = null; }); } }, null, armed == x.Key, "Quit " + x.Name) { Tint = Kit.Of(Kit.Hex(0xE5484D)) }; quit = q.At(HorizontalAlignment.Right); }
        var g = Kit.Side(10, (22, new Grid { Children = { none, icon } }), (150, Kit.Label(x.Name, 12.5, FontWeights.Medium, 0.94)), (-1, bar), (58, n), (56, Kit.Soft(x.Cpu >= 0.005 ? $"{x.Cpu * 100:0}% cpu" : "", 11).At(HorizontalAlignment.Right)), (56, quit)); g.Height = 32; return g;
    }
    internal void Pretend() { sample = true; cpu.Clear(); mem.Clear(); net.Clear(); var r = new Random(4); var l = new List<Pc.AppUse> { new("Web browser", "browser", null, 3.4e9, 0.06, true), new("Photo editor", "photo", null, 2.1e9, 0.12, true), new("Music", "music", null, 6.2e8, 0.01, true), new("Mail", "mail", null, 4.8e8, 0, true), new("System", "system", null, 3.1e8, 0.02, false) }; for (int i = 0; i < 30; i++) Push(new Look(0.18 + 0.16 * r.NextDouble() + (i is > 11 and < 16 ? 0.3 : 0), 9.1e9 + i * 3e7, 17.1e9, 2.4e6 * r.NextDouble(), 3e5 * r.NextDouble(), 2.2e11, 5.1e11, new(82, false, false, TimeSpan.FromMinutes(312)), l)); }
}

// MARK: Settings

public sealed class SettingsPage : Page {
    public override string Name => "Settings"; public override string Glyph => Glyphs.Settings; readonly WrapPanel pages = new() { Margin = new(-3, 5, -3, -3) }; readonly StackPanel accents = new() { Orientation = Orientation.Horizontal }; Toggle boot = null!; Toggle[] rest = [];
    static (string title, string note, string key, bool def)[] Rows => [("Eyes", "They follow you and show the mood", "eyes", true), ("Sounds", "A soft sound when the timer ends", "sounds", true), ("Show music", "A small view while something plays", "peekMusic", true), ("Dim the screen in breaks", "Not while your microphone is in use", "breakCover", true), ("Clipboard history", "In memory only, shown on the Shelf", "clipboardHistory", false)];
    protected override void Build() {
        boot = new("Start with Windows", "Blinkline opens when you sign in", false, v => { if (!Pc.SetStartWithWindows(v)) { boot!.IsChecked = !v; PanelHost.Say("Windows didn't allow that"); } }); rest = [.. Rows.Select(r => new Toggle(r.title, r.note, Prefs.Bool(r.key, r.def), v => { Prefs.Set(r.key, v); if (r.key == "clipboardHistory") ClipHistory.Sync(); if (r.key == "breakCover") BreakScreen.Update(); }))];
        var left = Kit.Tile(Kit.Column(3, rest[0], rest[1], rest[2]), 18, new(15, 9, 15, 9)); var right = Kit.Tile(Kit.Column(3, rest[3], rest[4], boot), 18, new(15, 9, 15, 9)); var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3);
        var look = Kit.Tile(Kit.Side(14, (-1, Kit.Lines(Kit.Bold("Accent"), Kit.Soft("The one color for everything that is on", 11.5))), (0, accents)), 18, new(15, 9, 15, 10)); Add(look, Kit.Tile(Kit.Column(4, Kit.Lines(Kit.Bold("Pages"), Kit.Soft("Pick what you use. Home and Settings always stay.", 11.5)), pages), 18, new(15, 10, 15, 14)), Kit.Side(10, (-1, left), (-1, right)), Kit.Side(8, (-1, Kit.Soft("Blinkline " + version, 11.5).Pad(4)), (0, new Chip("Windows Settings", () => { Pc.OpenSettings(); PanelHost.Close?.Invoke(); }, Glyphs.Settings)), (0, new Chip("Quit", () => { Prefs.Flush(); NotesStore.Flush(); Pc.SetKeepAwake(false); Application.Current?.Shutdown(); }, Glyphs.Power))));
    }
    protected override void Fresh() {
        boot.IsChecked = Pc.StartsWithWindows; foreach (var (t, r) in rest.Zip(Rows)) t.IsChecked = Prefs.Bool(r.key, r.def); pages.Children.Clear(); accents.Children.Clear(); var hidden = Prefs.List("hiddenPages");
        foreach (var n in PanelPages.Optional) { Chip? c = null; c = new(n, () => { bool to = !c!.On; PanelPages.Switch(n, to); c.On = to; c.Glyph = to ? Glyphs.Check : Glyphs.Plus; }, hidden.Contains(n) ? Glyphs.Plus : Glyphs.Check, !hidden.Contains(n)) { Margin = new(3) }; pages.Children.Add(c); }
        var mine = Prefs.Str("accent", "Blue"); foreach (var (n, h) in Kit.Accents) { bool on = n == mine; accents.Children.Add(new Press(new Grid { Width = 32, Height = 32, Background = Brushes.Transparent, Children = { new Ellipse { Width = 22, Height = 22, Fill = Kit.Of(Kit.Hex(h)) }, new Ellipse { Width = 30, Height = 30, Stroke = Kit.White(on ? 0.9 : 0), StrokeThickness = 1.8 } } }, () => { Prefs.Set("accent", n); Kit.SetAccent(n); Fresh(); }, n + (on ? ", chosen" : "")) { Margin = new(3, 0, 0, 0) }); }
    }
}
