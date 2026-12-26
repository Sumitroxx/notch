// Pages, part one: Home, Claude, Usage and Music, and the switches that Home shares with Controls.
using System.Windows; using System.Windows.Controls; using System.Windows.Documents; using System.Windows.Input; using System.Windows.Media; using System.Windows.Shapes; using System.Diagnostics; using System.Text.RegularExpressions;
namespace Blinkline;

/// The buttons and sliders for this PC. Every page that shows them has its own set, all of them read the same truth.
sealed class Switches {
    public readonly Pill Awake, Dark; public readonly Round DarkDot, Wifi, Mic, Lock, Shot, Pick, Off, Read, Mirror; public readonly FatSlider Volume, Light; double level = 0.5; bool? muted; bool sample; DateTime mine;
    public Switches(double size, bool names, Action? mirror = null) {
        string? n(string s) => names ? s : null;
        Awake = new(Glyphs.Cup, "Keep awake", () => { Pc.SetKeepAwake(!Pc.KeepAwake); Cup(); }); Dark = new(Glyphs.Moon, "Dark mode", Darken); DarkDot = new(Glyphs.Moon, size, Darken, "Dark mode", n("Dark mode"));
        Wifi = new(Glyphs.Wifi, size, async () => { bool to = !Wifi!.On; Wifi.On = to; if (!await Pc.SetWifi(to)) { Wifi.On = !to; PanelHost.Say("Windows didn't let me switch Wi-Fi"); } }, "Wi-Fi", n("Wi-Fi"));
        Mic = new(Glyphs.MicOff, size, () => { bool to = !Mic!.On; if (Pc.SetMicMuted(to)) { Mic.On = to; PanelHost.Say(to ? "Microphone is off" : "Microphone is on"); } else PanelHost.Say("No microphone here"); }, "Mute the microphone", n("Mic off")) { Tint = Kit.Of(Kit.Hex(0xE5484D)) };
        Lock = new(Glyphs.Lock, size, () => Pc.Lock(), "Lock this PC", n("Lock")); Off = new(Glyphs.Screen, size, () => { PanelHost.Close?.Invoke(); Pc.ScreenOff(); }, "Turn the screen off", n("Screen off"));
        Shot = new(Glyphs.Shot, size, async () => { PanelHost.Close?.Invoke(); await Task.Delay(300); Pc.Screenshot(); }, "Take a screenshot", n("Screenshot")); Pick = new(Glyphs.Picker, size, () => ColorPicker.Pick(), "Pick a color from the screen", n("Pick color"));
        Read = new(Glyphs.Read, size, ReadNow, "Read aloud what you copied", n("Read aloud")); Mirror = new(Glyphs.Person, size, () => mirror?.Invoke(), "Mirror", n("Mirror"));
        Volume = new(Glyphs.Sound, "Speakers", Kit.Hex(0xF4F4F7), v => { mine = DateTime.Now; level = v; muted = false; Pc.VolumeTo(v); Loud(); }, () => { bool to = muted != true; mine = DateTime.Now; if (Pc.SetMuted(to)) { muted = to; Loud(); } }); Light = new(Glyphs.Sun, "Brightness", Kit.Hex(0xFFE08A), v => { mine = DateTime.Now; Pc.DimTo(v); });
    }
    void Darken() { bool to = Pc.DarkMode != true; if (Pc.SetDarkMode(to)) Dark.On = DarkDot.On = to; else PanelHost.Say("Not available here"); }
    static async void ReadNow() { if (Pc.Reading) { Pc.StopReading(); return; } if (ClipHistory.Now is not { } t || t.Trim().Length == 0) { PanelHost.Say("Copy some text first, then I read it aloud"); return; } if (!await Pc.ReadAloud(t)) PanelHost.Say("There is no voice on this PC"); }
    void Cup() { Awake.On = Pc.KeepAwake; Awake.Note = Pc.AwakeUntil is { } u ? "Until " + Kit.Time(u) : null; }
    void Loud() { Volume.Glyph = muted == true || level < 0.005 ? Glyphs.Mute : level < 0.4 ? Glyphs.Quiet : Glyphs.Sound; Volume.Follow(muted == true ? 0 : level); }
    /// Reads how things are now. Away from the window, because some answers take a moment.
    public async Task Refresh(bool all) {
        if (sample) return; Cup(); Read.On = Pc.Reading; var d = Pc.DarkMode; Dark.On = DarkDot.On = d == true; Dark.Able = d != null; DarkDot.Able = d != null;
        var (v, m, who, mic) = await Task.Run(() => (Pc.Volume, Pc.Muted, Pc.Speaker, Pc.MicMuted));
        if (sample) return; if (DateTime.Now - mine > TimeSpan.FromSeconds(0.8)) { Volume.Able = v != null; if (v is { } x) { level = x; muted = m; Volume.Label = who ?? "Speakers"; Loud(); } } Mic.Able = mic != null; Mic.On = mic == true; if (!all) return;
        var w = await Pc.Wifi(); Wifi.Able = w != null; Wifi.On = w == true; var b = await Task.Run(() => Pc.Brightness); if (DateTime.Now - mine > TimeSpan.FromSeconds(0.8)) { Light.Able = b != null; if (b is { } y) Light.Follow(y); }
    }
    /// Made-up values, for pictures of the pages.
    internal void Pretend() { sample = true; Volume.Able = Light.Able = true; level = 0.42; muted = false; Loud(); Light.Follow(0.66); Volume.Label = "Speakers"; Wifi.Able = Mic.Able = DarkDot.Able = true; Dark.Able = true; Dark.On = DarkDot.On = Wifi.On = true; }
}
/// A picture with round corners, or a quiet symbol while there is none.
public class ArtBox : Border {
    readonly TextBlock icon; ImageSource? now;
    public ArtBox(double size, double corner, string glyph = Glyphs.Note) { Width = Height = size; CornerRadius = new(corner); Background = Kit.White(0.08); Child = icon = Kit.Icon(glyph, size * 0.34, 0.4); }
    public ImageSource? Art { get => now; set { if (now == value) return; now = value; Background = value == null ? Kit.White(0.08) : new ImageBrush(value) { Stretch = Stretch.UniformToFill }; icon.Show(value == null); } }
}

// MARK: Home

public sealed class HomePage : Page {
    /// The next reminder in one line, for example "15:30 Call the dentist". Null when there is none. Set by Blinky.
    public static Func<string?>? NextReminder { get; set; }
    public override string Name => "Home"; public override string Glyph => Glyphs.Home;
    readonly ArtBox art = new(56, 11); readonly TextBlock song = Kit.Bold("Nothing playing"), who = Kit.Soft("Songs and videos show up here", 11.5); StackPanel keys = null!; Press play = null!; readonly TextBlock playIcon = Kit.Icon(Glyphs.Play, 15); Wave wave = null!;
    readonly Ring ring = new(48, 4, Kit.Accent); readonly TextBlock left = Kit.Bold(""), state = Kit.Soft("Ready when you are", 11.5); Round go = null!;
    readonly Ring five = new(48, 5, Kit.Accent), week = new(48, 5, Kit.AccentLight); readonly TextBlock fiveN = Kit.Digits("–", 13).At(HorizontalAlignment.Center), weekN = Kit.Digits("–", 13).At(HorizontalAlignment.Center), fiveT = Kit.Soft("", 11.5), weekT = Kit.Soft("", 11.5); readonly TextBlock next = Kit.Bold("Nothing coming up"); UIElement usage = null!; Grid second = null!; internal Switches S = null!;
    protected override void Build() {
        Press key(string g, double size, Action f, string says, TextBlock? t = null) => new(new Border { Width = 30, Height = 26, Background = Brushes.Transparent, Child = t ?? Kit.Icon(g, size) }, f, says) { Down = 0.8 };
        play = key("", 0, () => _ = MediaNow.PlayPause(), "Play or pause", playIcon); wave = new(5, 14, Kit.AccentLight); keys = Kit.Row(2, key(Glyphs.Prev, 12.5, () => _ = MediaNow.Prev(), "Previous"), play, key(Glyphs.Next, 12.5, () => _ = MediaNow.Next(), "Next")).Pad(-8, 3); wave.At(HorizontalAlignment.Right, VerticalAlignment.Bottom).Pad(0, 0, 0, 19);
        var music = Kit.Tap(Kit.Side(12, (0, art), (-1, new Grid { Children = { Kit.Column(1, song, who, keys).At(HorizontalAlignment.Stretch), wave } })), () => PanelHost.Go?.Invoke("Music"), "Music", 18, new(13, 0, 13, 0)); music.Height = 86;
        go = new(Glyphs.Play, 38, () => { if (FocusTimer.Running) FocusTimer.Pause(); else if (FocusTimer.Paused) FocusTimer.Resume(); else FocusTimer.Start(FocusTimer.Minutes); }, "Start or pause the timer") { On = true };
        var focus = Kit.Tap(Kit.Side(13, (0, new Grid { Children = { ring, Kit.Icon(Glyphs.Timer, 17, 0.8) } }), (-1, Kit.Lines(left, state)), (0, go)), () => PanelHost.Go?.Invoke("Focus"), "Focus timer", 18, new(15, 0, 15, 0)); focus.Height = 86;
        usage = Kit.Tap(Kit.Side(12, (-1, Dial(five, fiveN, "5-hour", fiveT)), (-1, Dial(week, weekN, "Week", weekT))), () => PanelHost.Go?.Invoke("Usage"), "Claude plan usage", 18, new(15, 0, 10, 0)); ((Press)usage).Height = 76;
        next.TextWrapping = TextWrapping.Wrap; next.MaxHeight = 36; var bell = new Border { Width = 40, Height = 40, CornerRadius = new(20), Background = Kit.White(0.1), Child = Kit.Icon(Glyphs.Bell, 15) }; var reminder = Kit.Tap(Kit.Side(12, (0, bell), (-1, Kit.Column(1, Kit.Soft("Next", 11.5), next).At(HorizontalAlignment.Stretch))), () => PanelHost.Go?.Invoke("Blinky"), "Next reminder", 18, new(15, 0, 15, 0)); reminder.Height = 76;
        second = Kit.Side(10, (-1, usage), (-1, reminder)); S = new(48, false);
        Add(Kit.Side(10, (-1, music), (-1, focus)), second, Kit.Side(10, (-1, S.Awake), (0, S.DarkDot), (0, S.Wifi), (0, S.Mic), (0, S.Lock), (0, S.Shot), (0, S.Pick)), Kit.Side(10, (-1, S.Volume), (-1, S.Light)));
        MediaNow.Changed += Soon; FocusTimer.Changed += Soon; Pc.AwakeChanged += () => Kit.Ui(() => { if (Up) Later(() => S.Refresh(false)); });
        Every(1, Tick); Every(2, () => Later(() => S.Refresh(false))); Every(30, Fresh);
    }
    static FrameworkElement Dial(Ring r, TextBlock n, string name, TextBlock when) => Kit.Side(10, (0, new Grid { Children = { r, n } }), (-1, Kit.Lines(Kit.Bold(name, 12.5), when)));
    protected override void Opened() { MediaNow.Start(); Later(() => S.Refresh(true)); if (PanelPages.IsOn("Usage")) Later(async () => { await ClaudeData.Source.Ask(false); Plan(); }); }
    protected override void Fresh() {
        bool has = MediaNow.Has; song.Text = has ? MediaNow.Title : "Nothing playing"; song.Foreground = Kit.White(has ? 0.96 : 0.7); who.Text = has ? MediaNow.Artist.Length > 0 ? MediaNow.Artist : MediaNow.App : MediaNow.Available ? "Songs and videos show up here" : "Not available here"; keys.Show(has); art.Art = MediaNow.Artwork; playIcon.Text = MediaNow.Playing ? Glyphs.Pause : Glyphs.Play; wave.Show(has).Playing = MediaNow.Playing;
        Tick(); bool claude = PanelPages.IsOn("Usage"); string? n = null; Safe(() => n = NextReminder?.Invoke()); next.Text = string.IsNullOrWhiteSpace(n) ? "Nothing coming up" : n; next.Foreground = Kit.White(string.IsNullOrWhiteSpace(n) ? 0.7 : 0.96); usage.Show(claude); second.ColumnDefinitions[0].Width = new(claude ? 1 : 0, claude ? GridUnitType.Star : GridUnitType.Pixel); second.ColumnDefinitions[1].Width = new(claude ? 10 : 0); second.Show(claude || NextReminder != null); Plan();
    }
    void Tick() {
        bool on = FocusTimer.Active; ring.Go(on ? FocusTimer.Share : 1, on ? 900 : 300); ring.Color = FocusTimer.Resting ? Kit.Of(Kit.Good) : Kit.Accent; left.Text = on ? Kit.Clock(Math.Ceiling(FocusTimer.Remaining.TotalSeconds)) : $"{FocusTimer.Minutes} min focus"; left.FontSize = on ? 19 : 13; left.FontFamily = on ? Kit.Display : Kit.Words; Typography.SetNumeralAlignment(left, on ? FontNumeralAlignment.Tabular : FontNumeralAlignment.Normal);
        state.Text = !on ? "Ready when you are" : FocusTimer.Paused ? "Paused" : FocusTimer.Resting ? "On a break" : "Stay with it"; go.Glyph = FocusTimer.Running ? Glyphs.Pause : Glyphs.Play; if (on) FocusTimer.Check();
    }
    void Plan() {
        var p = ClaudeData.Source.Plan; void put(ClaudeData.Limit? l, Ring r, TextBlock n, TextBlock t, bool day) { r.Go((l?.Now ?? 0) / 100); r.Color = l?.Now >= 85 ? Kit.Of(Kit.Hot) : r == five ? Kit.Accent : Kit.AccentLight; n.Text = l == null ? "–" : $"{Math.Round(l.Now)}%"; t.Text = l?.Reset is not { } at ? l == null ? "No numbers yet" : "Not started" : l.Lapsed ? "Has reset" : day ? "Resets " + Kit.Day(at) : Kit.Span(at - DateTime.Now) + " left"; }
        put(p.Five, five, fiveN, fiveT, false); put(p.Week, week, weekN, weekT, true);
    }
}

// MARK: Claude

public sealed class ClaudePage : Page {
    /// Asks Claude something and gives back its answer. Set by the part that talks to Claude.
    public static Func<string, Task<string>>? Ask { get; set; }
    public override string Name => "Claude"; public override string Glyph => Glyphs.Chat;
    readonly Field field = new("Ask Claude anything"); Round send = null!; Tile box = null!; readonly Border answer = new(); readonly StackPanel list = new(); readonly TextBlock head = Kit.Soft(""); int turn; IReadOnlyList<ClaudeData.Row> rows = []; bool read;
    protected override void Build() {
        send = new(Glyphs.Up, 32, Go, "Send"); box = Kit.Tile(Kit.Side(12, (0, Kit.Star(17, Kit.Of(Kit.Ember))), (-1, field), (0, send)), 23, new(16, 0, 7, 0)); box.Height = 46; field.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Go(); e.Handled = true; } }; field.Box.TextChanged += (_, _) => send.On = field.Box.Text.Trim().Length > 0; field.Box.GotKeyboardFocus += (_, _) => box.Hover = true; field.Box.LostKeyboardFocus += (_, _) => box.Hover = false; answer.Show(false); head.Margin = new(4, 2, 0, 0); Add(box, answer, head, list); list.Margin = new(0, 7, 0, 0); Every(3, () => Later(Load));
    }
    protected override void Opened() { Later(Load); }
    async void Go() {
        var q = field.Box.Text.Trim(); if (q.Length == 0) return; field.Box.Text = ""; var mine = ++turn; if (Ask is not { } ask) { Say(q, Paths.Claude == null ? "Claude Code isn't on this PC yet. Once it is installed and signed in, you can ask here." : "Not available here."); return; }
        Say(q, null); string a; try { a = await ask(q); } catch { a = ""; } if (mine == turn) Say(q, string.IsNullOrWhiteSpace(a) ? "Claude didn't answer. Try again." : a.Trim());
    }
    /// The question and its answer, or a mark that turns while Claude thinks.
    internal void Say(string q, string? a) {
        var bar = new List<(double, UIElement)> { (-1, Kit.Label(q.ReplaceLineEndings(" "), 12, FontWeights.SemiBold, 0.66)) }; if (a != null) { Chip? copy = null; copy = new("Copy", () => { if (ClipHistory.Copy(a)) copy!.Title = "Copied"; }, Glyphs.Copy); bar.Add((0, copy)); } bar.Add((0, new Chip("", () => { turn++; answer.Show(false); answer.Child = null; }, Glyphs.Close, false, "Clear the answer")));
        FrameworkElement text; if (a == null) text = Kit.Row(10, new Spinner(16, Kit.Of(Kit.Ember)), Kit.Label("Claude is thinking")); else { var t = new Field("", 13, true); t.Box.Text = a; t.Box.IsReadOnly = true; t.Box.Focusable = true; t.Box.Say("Answer"); text = new Scroll(t) { MaxHeight = 170 }; } text.Margin = new(0, 6, 0, 2);
        answer.Child = Kit.Tile(Kit.Column(0, Kit.Side(6, [.. bar]), text), 18, new(15, 9, 10, 11)); answer.Show(true);
    }
    async Task Load() { var l = await ClaudeData.Source.Chats(); bool live = l.Any(r => r.State != ClaudeData.State.Idle); l = [.. l.Take(Math.Max(l.Count(r => r.State != ClaudeData.State.Idle), 6))]; if (read && l.SequenceEqual(rows)) { return; } rows = l; read = true; Fresh(); }
    protected override void Fresh() {
        field.Hint = "Ask Claude anything"; if (!read) return; int w = rows.Count(r => r.State == ClaudeData.State.Working), n = rows.Count(r => r.State == ClaudeData.State.Needs); head.Text = n > 0 ? n == 1 ? "1 chat needs you" : $"{n} chats need you" : w > 0 ? w == 1 ? "1 chat is working" : $"{w} chats are working" : "Latest chats"; head.Show(rows.Count > 0); list.Children.Clear();
        if (rows.Count == 0) list.Children.Add(Kit.Missing(Glyphs.Chat, "All quiet", PanelPages.IsOn("Claude") ? "Your Claude Code chats show up here." : "Not available here"));
        foreach (var r in rows) { var e = Line(r); if (list.Children.Count > 0) e.Margin = new(0, 6, 0, 0); list.Children.Add(e); }
    }
    static FrameworkElement Line(ClaudeData.Row r) {
        bool idle = r.State == ClaudeData.State.Idle; var note = Kit.Label(r.State switch { ClaudeData.State.Needs => r.Note.Length > 0 ? r.Note : "Waiting for you", ClaudeData.State.Working => r.Note.Length > 0 ? r.Note : "Working", _ => r.Note.Length > 0 && r.State == ClaudeData.State.Done ? r.Note : Folder(r.Folder) }, 12, null, r.State == ClaudeData.State.Needs ? 0.9 : 0.6);
        var p = Kit.Tap(Kit.Side(12, (22, Mark(r.State)), (-1, Kit.Lines(Kit.Bold(r.Title, 13, idle ? 0.82 : 0.96), note)), (0, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Kit.Soft(r.Model, 11).At(HorizontalAlignment.Right), Kit.Soft(r.State == ClaudeData.State.Working ? "" : Kit.Ago(r.Since), 11).At(HorizontalAlignment.Right).Pad(0, 1).Show(r.State != ClaudeData.State.Working) } })), () => Open(r), r.Title + ", " + note.Text, 16, new(14, 0, 15, 0)); p.Height = 52; if (r.State == ClaudeData.State.Needs) ((Tile)p.Content).Tint = Kit.Of(Color.FromArgb(38, Kit.Amber.R, Kit.Amber.G, Kit.Amber.B)); return p;
    }
    static string Folder(string f) => f.Length == 0 ? "Closed" : f.TrimEnd('\\', '/').Split('\\', '/')[^1];
    static FrameworkElement Mark(ClaudeData.State s) {
        if (s == ClaudeData.State.Working) return new Spinner(18, Kit.Of(Kit.Ember)).At(HorizontalAlignment.Center); if (s == ClaudeData.State.Idle) return new Ellipse { Width = 7, Height = 7, Fill = Kit.White(0.34) }.At(HorizontalAlignment.Center);
        var c = s == ClaudeData.State.Done ? Kit.Good : Kit.Amber; var g = Geometry.Parse(s == ClaudeData.State.Done ? "M5.2 9.6 L8 12.3 L13 6.4" : "M9 4.8 L9 9.6 M9 12.9 L9 13"); return new Grid { Width = 18, Height = 18, Children = { new Ellipse { Fill = Kit.Of(c) }, new Path { Data = g, Stroke = Kit.Of(Kit.Hex(0x101012)), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round } } }.At(HorizontalAlignment.Center);
    }
    /// A running chat: its window comes to the front. A closed one goes on in a new terminal, in its own folder.
    static void Open(ClaudeData.Row r) {
        if (r.Pid > 0) { if (Pc.Front(r.Pid)) PanelHost.Close?.Invoke(); else PanelHost.Say("I can't find the window of this chat"); return; }
        if (r.State is ClaudeData.State.Working) { PanelHost.Say("This chat is still running somewhere else"); return; } if (Paths.Claude is not { } exe || !Regex.IsMatch(r.Id, "^[0-9a-fA-F-]{36}$")) { PanelHost.Say("Claude Code isn't on this PC"); return; }
        try { Process.Start(new ProcessStartInfo("cmd.exe", $"/k \"\"{exe}\" --resume {r.Id}\"") { UseShellExecute = true, WorkingDirectory = System.IO.Directory.Exists(r.Folder) ? r.Folder : Paths.Home })?.Dispose(); PanelHost.Close?.Invoke(); } catch { PanelHost.Say("The chat couldn't be opened"); }
    }
}

// MARK: Usage

public sealed class UsagePage : Page {
    public override string Name => "Usage"; public override string Glyph => Glyphs.Chart;
    Segments pick = null!; readonly TextBlock now = Kit.Digits("–", 28), reset = Kit.Soft(""), story = Kit.Bold("", 12), when = Kit.Soft("", 11.5); readonly Ellipse dot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center }; readonly PaceChart chart = new() { Height = 126 }; readonly HeatMap map = new(); readonly StackPanel models = new(); Round again = null!; Spinner busy = null!; ClaudeData.Tokens? tokens;
    protected override void Build() {
        pick = new(["5-hour", "Week"], "5-hour", _ => Fresh()); again = new(Glyphs.Refresh, 30, () => Load(true), "Ask Claude for new numbers"); busy = new(18, Kit.AccentLight) { Visibility = Visibility.Collapsed }; story.TextWrapping = TextWrapping.Wrap;
        var left = Kit.Tile(Kit.Column(0, Kit.Side(8, (0, now), (0, Kit.Soft("used", 12.5).At(HorizontalAlignment.Left, VerticalAlignment.Bottom).Pad(0, 0, 0, 5)), (-1, reset.At(HorizontalAlignment.Right, VerticalAlignment.Bottom).Pad(0, 0, 0, 5))), chart.Pad(0, 6), Kit.Side(8, (0, dot), (-1, story)).Pad(0, 8)), 18, new(15, 9, 15, 13)); var right = Kit.Tile(Kit.Column(10, Kit.Bold("Last 5 weeks", 12), map), 18, new(15, 13, 15, 12));
        Add(Kit.Side(8, (0, pick), (-1, when.At(HorizontalAlignment.Right)), (30, new Grid { Children = { again, busy.At(HorizontalAlignment.Center) } })), Kit.Side(10, (-1, left), (212, right)), Kit.Tile(models, 18, new(15, 12, 15, 12))); Every(60, Fresh);
    }
    protected override void Opened() { Load(false); Later(async () => { tokens = await ClaudeData.Source.Count(); Fresh(); }); }
    void Load(bool mine) => Later(async () => { if (mine && Paths.Claude == null) { PanelHost.Say("Claude Code isn't on this PC"); return; } again.Show(false); busy.Show(true); try { await ClaudeData.Source.Ask(mine); } finally { again.Show(true); busy.Show(false); } Fresh(); });
    protected override void Fresh() {
        var p = ClaudeData.Source.Plan; bool five = pick.Pick == "5-hour"; var l = five ? p.Five : p.Week; now.Text = l == null ? "–" : $"{Math.Round(l.Now)}%"; reset.Text = l?.Reset is { } r ? (l.Lapsed ? "Reset " : "Resets ") + (r.Date == DateTime.Today ? Kit.Time(r) : Kit.Day(r) + " " + Kit.Time(r)) : ""; when.Text = p.Problem ?? (p.Updated is { } u ? Kit.Ago(u) == "now" ? "Just now" : Kit.Ago(u) + " ago" : "");
        var (s, c) = Tell(l); story.Text = s; dot.Fill = Kit.Of(c); chart.Set(l, five, p.Line); map.Set(tokens?.Days); Models();
    }
    /// The forecast in one plain sentence.
    static (string, Color) Tell(ClaudeData.Limit? l) => l == null ? ("No numbers yet", Kit.Hex(0x8C8C96)) : l.Lapsed ? ("This limit has reset", Kit.Good) : l.RunsOut is { } t ? t <= TimeSpan.Zero ? ($"Limit reached. Back {Kit.Day(l.Reset!.Value)} {Kit.Time(l.Reset.Value)}", Kit.Hot) : ($"At this pace it runs out in {Kit.Span(t)}, {Kit.Span(l.Reset!.Value - DateTime.Now - t)} too early", Kit.Hot) : l.Heading is { } h ? ($"At this pace you'll be at {Math.Min(99, (int)h)}% when it resets", h > 80 ? Kit.Amber : Kit.Good) : ("Just started, plenty of room", Kit.Good);
    void Models() {
        models.Children.Clear(); var l = (tokens?.Models ?? new Dictionary<string, long>()).Where(m => m.Value > 0).OrderByDescending(m => m.Value).Take(4).ToList(); if (l.Count == 0) { models.Children.Add(Kit.Soft("The models you used in the last 7 days show up here").At(HorizontalAlignment.Left)); return; }
        double all = l.Sum(m => m.Value); Brush[] shade = [Kit.Accent, Kit.AccentLight, Kit.White(0.55), Kit.White(0.28)]; var bar = Kit.Side(3, [.. l.Select((m, i) => (-Math.Max(0.02, m.Value / all), (UIElement)new Border { Height = 7, CornerRadius = new(3.5), Background = shade[i] }))]);
        var words = Kit.Row(16, [.. l.Select((m, i) => (UIElement)Kit.Row(6, new Ellipse { Width = 7, Height = 7, Fill = shade[i], VerticalAlignment = VerticalAlignment.Center }, Kit.Bold(m.Key, 12), Kit.Soft($"{Math.Round(m.Value / all * 100)}%")))]); models.Children.Add(bar); models.Children.Add(Kit.Side(8, (-1, words), (0, Kit.Soft("Last 7 days", 11.5))).Pad(0, 9));
    }
}
/// Use so far, and where it is heading. Move the pointer over it to read any moment.
public class PaceChart : FrameworkElement {
    ClaudeData.Limit? limit; bool five; List<(DateTime at, double v)> pts = []; double? over;
    public PaceChart() { MouseMove += (_, e) => { over = e.GetPosition(this).X; InvalidateVisual(); }; MouseLeave += (_, _) => { over = null; InvalidateVisual(); }; }
    public void Set(ClaudeData.Limit? l, bool five, IReadOnlyList<(DateTime at, double five, double week)> line) {
        limit = l; this.five = five; pts = []; if (l?.Reset is { } r) { var from = r - l.Window; var now = DateTime.Now < r ? DateTime.Now : r; pts.Add((from, 0)); foreach (var x in line) { var v = five ? x.five : x.week; if (x.at > from && x.at <= now && x.at - pts[^1].at >= (now - from) / 40) pts.Add((x.at, Math.Max(v, pts[^1].v))); } if (!l.Lapsed) pts.Add((now, Math.Max(l.Percent, pts[^1].v))); } InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d) {
        double w = ActualWidth, h = ActualHeight - 17; d.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, ActualHeight)); double y(double v) => h - Math.Min(v, 100) / 100 * (h - 6);
        foreach (var v in new[] { 0.0, 50 }) d.DrawLine(new Pen(Kit.White(0.1), 1), new(0, y(v)), new(w, y(v))); d.DrawLine(new Pen(Kit.Of(Color.FromArgb(130, Kit.Hot.R, Kit.Hot.G, Kit.Hot.B)), 1) { DashStyle = new([4, 4], 0) }, new(0, y(100)), new(w, y(100)));
        if (limit?.Reset is not { } r || pts.Count < 2) { var t = Kit.Ink(this, "The chart starts with your next message", 12, Kit.White(0.6)); d.DrawText(t, new((w - t.Width) / 2, h / 2 + 4)); return; }
        var from = r - limit.Window; double x(DateTime t) => (t - from) / limit.Window * w; var p = pts.Select(q => new Point(x(q.at), y(q.v))).ToArray(); var here = p[^1];
        if (limit.Heading is { } to) { var hot = to > 100; var end = hot ? new Point(Math.Min(w, w * (limit.Elapsed ?? 1) * 100 / limit.Percent), y(100)) : new(w, y(to)); d.DrawLine(new Pen(hot ? Kit.Of(Kit.Hot) : Kit.AccentLight, 2) { DashStyle = new([0.1, 2.4], 0), DashCap = PenLineCap.Round }, here, end); }
        StreamGeometry curve(bool fill) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(p[0], fill, false); c.PolyLineTo(p[1..], true, true); if (fill) { c.LineTo(new(here.X, h), false, false); c.LineTo(new(p[0].X, h), false, false); } } return g; }
        var a = Kit.Accent.Color; d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(120, a.R, a.G, a.B), Color.FromArgb(8, a.R, a.G, a.B), 90), null, curve(true)); d.DrawGeometry(null, new Pen(Kit.AccentLight, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, curve(false)); d.DrawEllipse(Brushes.White, null, here, 4, 4);
        string at(DateTime t) => five ? Kit.Time(t) : Kit.Day(t) + " " + Kit.Time(t); var b = Kit.Ink(this, at(from), 10.5, Kit.White(0.55)); var e = Kit.Ink(this, at(r), 10.5, Kit.White(0.55)); d.DrawText(b, new(0, h + 4)); d.DrawText(e, new(w - e.Width, h + 4));
        if (over is { } o && o <= here.X + 8) { var q = pts.MinBy(z => Math.Abs(x(z.at) - o)); var X = x(q.at); d.DrawLine(new Pen(Kit.White(0.35), 1), new(X, 0), new(X, h)); d.DrawEllipse(Brushes.White, null, new(X, y(q.v)), 3, 3); var t = Kit.Ink(this, $"{Math.Round(q.v)}% at {at(q.at)}", 11, Brushes.White, FontWeights.SemiBold); double m = Math.Clamp(X, t.Width / 2 + 9, w - t.Width / 2 - 9); d.DrawRoundedRectangle(Kit.Of(Kit.Hex(0x2A2A30)), null, new(m - t.Width / 2 - 8, 0, t.Width + 16, 20), 10, 10); d.DrawText(t, new(m - t.Width / 2, 10 - t.Height / 2)); }
    }
}
/// Five weeks of tokens, one square a day. Rest the pointer on one to read it.
public class HeatMap : FrameworkElement {
    const double left = 17, cell = 16, gap = 4; IReadOnlyDictionary<DateOnly, long>? days; DateOnly? over; static readonly string[] names = ["M", "T", "W", "T", "F", "S", "S"];
    public HeatMap() { Height = 7 * (cell + gap) + 18; MouseMove += (_, e) => { var p = e.GetPosition(this); over = At(p); InvalidateVisual(); }; MouseLeave += (_, _) => { over = null; InvalidateVisual(); }; }
    static DateOnly First { get { var t = DateOnly.FromDateTime(DateTime.Now); return t.AddDays(-((int)t.DayOfWeek + 6) % 7 - 28); } } double Wide => (ActualWidth - left - 4 * gap) / 5;
    DateOnly? At(Point p) { int c = (int)((p.X - left) / (Wide + gap)), r = (int)(p.Y / (cell + gap)); if (p.X < left || c is < 0 or > 4 || r is < 0 or > 6) return null; var d = First.AddDays(c * 7 + r); return d > DateOnly.FromDateTime(DateTime.Now) ? null : d; }
    public void Set(IReadOnlyDictionary<DateOnly, long>? d) { days = d; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) {
        d.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); var today = DateOnly.FromDateTime(DateTime.Now); double top = Math.Max(1, days?.Count > 0 ? days.Values.Max() : 1), w = Wide; if (w <= 0) return;
        for (int r = 0; r < 7; r++) { var t = Kit.Ink(this, names[r], 10, Kit.White(0.5), FontWeights.SemiBold); d.DrawText(t, new(5 - t.Width / 2, r * (cell + gap) + (cell - t.Height) / 2)); for (int c = 0; c < 5; c++) { var k = First.AddDays(c * 7 + r); if (k > today) continue; var v = days?.GetValueOrDefault(k) ?? 0; var b = v > 0 ? Kit.Accent.Clone() : null; if (b != null) b.Opacity = 0.22 + 0.78 * Math.Pow(v / top, 0.55); var q = new Rect(left + c * (w + gap), r * (cell + gap), w, cell); d.DrawRoundedRectangle(b ?? (Brush)Kit.White(0.08), k == today || k == over ? new Pen(Kit.White(k == over ? 0.95 : 0.7), 1.3) : null, q, 4.5, 4.5); } }
        var show = over ?? today; var n = Kit.Count(days?.GetValueOrDefault(show) ?? 0); var s = Kit.Ink(this, show == today ? $"Today: {n} new tokens" : $"{show.ToString("ddd d MMM", System.Globalization.CultureInfo.GetCultureInfo("en-US"))}: {n}", 11.5, Kit.White(0.72)); d.DrawText(s, new(0, 7 * (cell + gap) + 2));
    }
}

// MARK: Music

public sealed class MusicPage : Page {
    public override string Name => "Music"; public override string Glyph => Glyphs.Note;
    readonly ArtBox art = new(158, 22); readonly TextBlock title = Kit.Label("", 19, FontWeights.SemiBold), artist = Kit.Soft("", 13.5), app = Kit.Soft("", 12), a = Kit.Soft("0:00", 11.5), b = Kit.Soft("", 11.5), playIcon = Kit.Icon(Glyphs.Play, 26); Grid full = null!, empty = null!; Wave wave = null!; readonly Scrub bar = new(); readonly System.Windows.Media.Effects.DropShadowEffect glow = new() { BlurRadius = 44, ShadowDepth = 4, Opacity = 0.5 }; readonly TextBlock none = Kit.Soft("");
    protected override void Build() {
        Press key(TextBlock t, Action f, string says) => new(new Border { Width = 46, Height = 40, Background = Brushes.Transparent, Child = t }, f, says) { Down = 0.82 }; wave = new(7, 24, bar.Color); title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 52; title.LineHeight = 25; Typography.SetNumeralAlignment(a, FontNumeralAlignment.Tabular); Typography.SetNumeralAlignment(b, FontNumeralAlignment.Tabular);
        bar.Moved += t => a.Text = Kit.Clock(t.TotalSeconds); bar.Chosen += t => _ = MediaNow.Seek(t); var words = Kit.Side(12, (-1, Kit.Column(3, title, artist).At(HorizontalAlignment.Stretch, VerticalAlignment.Top)), (0, wave.At(HorizontalAlignment.Right, VerticalAlignment.Top)));
        var low = Kit.Column(0, bar, Kit.Side(0, (-1, a), (0, b)), Kit.Side(4, (0, key(Kit.Icon(Glyphs.Prev, 18), () => _ = MediaNow.Prev(), "Previous")), (0, key(playIcon, () => _ = MediaNow.PlayPause(), "Play or pause")), (0, key(Kit.Icon(Glyphs.Next, 18), () => _ = MediaNow.Next(), "Next")), (-1, app.At(HorizontalAlignment.Right))).Pad(-12, 4)); low.VerticalAlignment = VerticalAlignment.Bottom;
        art.Effect = glow; full = Kit.Side(24, (0, art), (-1, new Grid { Height = 158, Children = { words, low } })); full.Margin = new(6, 6, 8, 8); empty = new() { Height = 172, Children = { Kit.Column(6, Kit.Icon(Glyphs.Note, 30, 0.36), Kit.Bold("Nothing is playing", 15).At(HorizontalAlignment.Center).Pad(0, 6), none.At(HorizontalAlignment.Center)).At(HorizontalAlignment.Center) } }; Add(new Grid { Children = { full, empty } }); MediaNow.Changed += Soon; Every(0.5, Tick);
    }
    protected override void Opened() => MediaNow.Start();
    protected override void Fresh() {
        bool has = MediaNow.Has; full.Show(has); empty.Show(!has); none.Text = MediaNow.Available ? "Start a song or a video in any app and it shows up here." : "Not available here"; if (!has) return; title.Text = MediaNow.Title; artist.Text = MediaNow.Artist; artist.Show(MediaNow.Artist.Length > 0); app.Text = MediaNow.App.Length > 0 ? "Playing in " + MediaNow.App : ""; art.Art = MediaNow.Artwork; playIcon.Text = MediaNow.Playing ? Glyphs.Pause : Glyphs.Play; wave.Playing = MediaNow.Playing; bar.Color.Color = Kit.Mix(MediaNow.Tint, Colors.White, 0.15); glow.Color = MediaNow.Tint; glow.Opacity = MediaNow.Artwork != null && MediaNow.Playing ? 0.5 : 0; Tick();
    }
    void Tick() { var l = MediaNow.Length; bar.Set(MediaNow.Position, l, MediaNow.CanSeek); if (!bar.Held) a.Text = Kit.Clock(MediaNow.Position.TotalSeconds); b.Text = l > TimeSpan.Zero ? "-" + Kit.Clock((l - MediaNow.Position).TotalSeconds) : "Live"; }
}
/// Where the song is. Drag it to go somewhere else.
public class Scrub : FrameworkElement {
    TimeSpan at, length; bool can, over; public bool Held { get; private set; } public readonly SolidColorBrush Color = new(Colors.White); public event Action<TimeSpan>? Moved, Chosen; public Scrub() { Height = 20; this.Say("Position"); }
    public void Set(TimeSpan p, TimeSpan l, bool seek) { length = l; can = seek && l > TimeSpan.Zero; if (!Held) at = p; InvalidateVisual(); }
    void Put(MouseEventArgs e) { at = length * Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1); Moved?.Invoke(at); InvalidateVisual(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (!can) return; Held = true; CaptureMouse(); PanelHost.Hold?.Invoke(true); Put(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Held) Put(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (Held) { Chosen?.Invoke(at); ReleaseMouseCapture(); } }
    protected override void OnLostMouseCapture(MouseEventArgs e) { Held = false; PanelHost.Hold?.Invoke(false); InvalidateVisual(); }
    protected override void OnMouseEnter(MouseEventArgs e) { over = true; InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { over = false; InvalidateVisual(); }
    protected override void OnRender(DrawingContext d) { double w = ActualWidth, m = ActualHeight / 2, h = Held || over && can ? 9 : 6, s = length > TimeSpan.Zero ? Math.Clamp(at / length, 0, 1) : 0; d.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); d.DrawRoundedRectangle(Kit.White(0.16), null, new(0, m - h / 2, w, h), h / 2, h / 2); if (s > 0) d.DrawRoundedRectangle(Color, null, new(0, m - h / 2, Math.Max(h, w * s), h), h / 2, h / 2); if (can && (Held || over)) d.DrawEllipse(Brushes.White, null, new(Math.Clamp(w * s, 7, w - 7), m), 7, 7); }
}
