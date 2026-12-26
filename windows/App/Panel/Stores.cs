// Stores: the focus timer, the shelf, what you copied lately, notes, and what is playing.
using System.Collections.Specialized; using System.Globalization; using System.IO; using System.Runtime.InteropServices; using System.Text.Json; using System.Threading; using System.Windows; using System.Windows.Interop; using System.Windows.Media; using System.Windows.Media.Imaging; using Windows.Media.Control;
namespace Blinkline;

// MARK: focus timer. Any thread may call it. It keeps time without ticking.

public static class FocusTimer {
    static readonly Lock gate = new(); static DateTime? end; static TimeSpan? paused; static TimeSpan total; static bool resting, alone; static Timer? timer;
    static readonly string file = Path.Combine(Paths.Share, "focus.json"); static readonly Dictionary<string, int> log = Load();
    /// Something about the timer changed: started, paused, stopped, or ended.
    public static event Action? Changed;
    /// The time is up. True when it was a break that ended.
    public static event Action<bool>? Finished;
    public static bool Active => end != null || paused != null; public static bool Running => end != null; public static bool Paused => paused != null; public static bool Resting => resting && Active; public static DateTime? EndsAt => end;
    public static TimeSpan Remaining => paused ?? (end is { } e && e > DateTime.UtcNow ? e - DateTime.UtcNow : TimeSpan.Zero);
    /// How much is left, 1 to 0.
    public static double Share => total > TimeSpan.Zero ? Math.Clamp(Remaining / total, 0, 1) : 0;
    /// The length the dial is set to.
    public static int Minutes { get => (int)Math.Clamp(Prefs.Num("focusMinutes", 25), 1, 240); set => Prefs.Set("focusMinutes", (double)Math.Clamp(value, 1, 240)); }
    /// Focus, a short break, focus again, until you stop it.
    public static bool Cycle { get => Prefs.Bool("focusCycle"); set => Prefs.Set("focusCycle", value); }
    /// This break leaves the screen alone, because the microphone was in use when it began.
    public static bool Uncovered { get; private set; }
    public static void Start(int minutes) { minutes = Math.Clamp(minutes, 1, 240); Bank(); Minutes = minutes; Begin(minutes, false, false); }
    /// A break you ask for just ends. One from the repeating timer is followed by the next focus.
    public static void StartBreak(int minutes) { Bank(); Begin(Math.Clamp(minutes, 1, 240), true, true); }
    static void Begin(int m, bool rest, bool own) { var quiet = rest && !own && Pc.MicInUse; lock (gate) { total = TimeSpan.FromMinutes(m); end = DateTime.UtcNow + total; paused = null; resting = rest; alone = own; Uncovered = quiet; Arm(); } Tell(); }
    public static void Pause() { lock (gate) { if (end == null) return; paused = Remaining; end = null; timer?.Dispose(); timer = null; } Tell(); }
    public static void Resume() { lock (gate) { if (paused is not { } p) return; end = DateTime.UtcNow + p; paused = null; Arm(); } Tell(); }
    public static void Add(int minutes) { lock (gate) { var s = TimeSpan.FromMinutes(minutes); var least = TimeSpan.FromSeconds(5); if (end is { } e) { end = e + s > DateTime.UtcNow + least ? e + s : DateTime.UtcNow + least; Arm(); } else if (paused is { } p) paused = p + s > least ? p + s : least; else return; if (Remaining > total) total = Remaining; } Tell(); }
    public static void Stop() { Bank(); lock (gate) Clear(); Tell(); }
    /// Ends a break early.
    public static void Skip() { if (!Resting) return; if (Cycle && !alone) Begin(Minutes, false, false); else Stop(); }
    static void Clear() { end = null; paused = null; total = TimeSpan.Zero; resting = false; timer?.Dispose(); timer = null; }
    static void Arm() { timer?.Dispose(); var wait = end!.Value - DateTime.UtcNow; timer = new(_ => Kit.Ui(Check), null, wait > TimeSpan.Zero ? wait : TimeSpan.Zero, Timeout.InfiniteTimeSpan); }
    /// Ends it when the time is up. Also asked when a page opens, for a PC that was asleep.
    public static void Check() {
        bool rested, own; lock (gate) { if (end is not { } e) return; if (e - DateTime.UtcNow > TimeSpan.FromMilliseconds(300)) { Arm(); return; } end = DateTime.UtcNow; rested = resting; own = alone; }
        Bank(); if (Cycle && !(rested && own)) Begin(rested ? Minutes : Math.Max(3, Minutes / 5), !rested, false); else { lock (gate) Clear(); Tell(); }
        if (Prefs.Bool("sounds", true)) try { System.Media.SystemSounds.Asterisk.Play(); } catch { } try { Finished?.Invoke(rested); } catch { }
    }
    static void Tell() => Kit.Ui(() => { foreach (Action f in Changed?.GetInvocationList() ?? []) try { f(); } catch { } try { BreakScreen.Update(); } catch { } });

    static string Key(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static Dictionary<string, int> Load() { try { return JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(file)) ?? []; } catch { return []; } }
    /// Minutes of focus on a day.
    public static int On(DateTime d) { lock (gate) return log.GetValueOrDefault(Key(d)); }
    static void Bank() { lock (gate) { if (resting || total <= TimeSpan.Zero) return; int m = (int)((total - Remaining).TotalMinutes + 0.02); if (m <= 0) return; var k = Key(DateTime.Now); log[k] = log.GetValueOrDefault(k) + m; while (log.Count > 60) log.Remove(log.Keys.Min()!); Paths.Write(file, JsonSerializer.Serialize(log)); } }
}

// MARK: shelf

public sealed record ShelfItem(string? File, string? Text, DateTime Added) {
    public string Name => File is { } f ? Path.GetFileName(f.TrimEnd('\\')) is { Length: > 0 } n ? n : f : (Text ?? "").Trim().ReplaceLineEndings(" ");
    public bool IsImage => File is { } f && Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".tif" or ".tiff" or ".heic";
    /// A copy that only the shelf has, such as a picture dragged out of a web page.
    public bool Own => File is { } f && f.StartsWith(Paths.Shelf + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
public static class ShelfStore {
    static readonly string file = Path.Combine(Paths.Share, "shelf.json"); static readonly List<ShelfItem> items = Load(); const int most = 24;
    public static IReadOnlyList<ShelfItem> Items => items; public static event Action? Changed;
    static List<ShelfItem> Load() { try { return [.. (JsonSerializer.Deserialize<List<ShelfItem>>(File.ReadAllText(file)) ?? []).Where(i => i.File is not { } f || File.Exists(f) || Directory.Exists(f))]; } catch { return []; } }
    static void Save() { Paths.Write(file, JsonSerializer.Serialize(items)); try { Changed?.Invoke(); } catch { } }
    static readonly string[] kinds = [DataFormats.FileDrop, DataFormats.UnicodeText, DataFormats.Bitmap, "PNG"];
    /// Drags that start here carry this, so letting go over the panel again adds nothing.
    public const string Mark = "Blinkline.Shelf";
    public static bool CanTake(IDataObject d) { try { return !d.GetDataPresent(Mark) && kinds.Any(d.GetDataPresent); } catch { return false; } }
    /// Takes what is dropped: files stay where they are and are only remembered, pictures without a file are kept as a copy, text as text.
    public static bool Take(IDataObject d) {
        try {
            if (!CanTake(d)) return false;
            if (d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } l) return Put([.. l.Take(most).Select(f => new ShelfItem(f, null, DateTime.Now))]);
            if (d.GetData("PNG") is MemoryStream png && Picture(s => png.WriteTo(s)) is { } p) return Put([new(p, null, DateTime.Now)]);
            if (d.GetData(DataFormats.UnicodeText) is string t && t.Trim().Length > 0) return Put([new(null, t, DateTime.Now)]);
            if (d.GetData(DataFormats.Bitmap) is BitmapSource b && Picture(s => { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(s); }) is { } q) return Put([new(q, null, DateTime.Now)]);
        } catch { }
        return false;
    }
    public static bool AddFile(string path) => (File.Exists(path) || Directory.Exists(path)) && Put([new(path, null, DateTime.Now)]);
    public static bool AddText(string text) => text.Trim().Length > 0 && Put([new(null, text, DateTime.Now)]);
    static string? Picture(Action<Stream> write) { var p = Path.Combine(Paths.Shelf, $"Image {DateTime.Now:yyyy-MM-dd HH.mm.ss.fff}.png"); try { using var s = File.Create(p); write(s); return p; } catch { return null; } }
    static bool Put(List<ShelfItem> l) { items.RemoveAll(o => l.Any(n => n.File != null && n.File == o.File)); items.InsertRange(0, l); while (items.Count > most) { Drop(items[^1]); items.RemoveAt(items.Count - 1); } Save(); return true; }
    static void Drop(ShelfItem i) { if (i.Own) try { File.Delete(i.File!); } catch { } }          // only our own copies, never your files
    public static void Remove(ShelfItem i) { if (items.Remove(i)) { Drop(i); Save(); } }
    public static void Clear() { foreach (var i in items) Drop(i); items.Clear(); Save(); }
    public static DataObject Pack(ShelfItem i) { var d = new DataObject(); if (i.File is { } f) d.SetFileDropList(new StringCollection { f }); else d.SetText(i.Text ?? ""); return d; }
    public static bool Copy(ShelfItem i) => ClipHistory.Put(Pack(i));

    [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = true)] static extern int SHCreateItemFromParsingName(string path, nint ctx, in Guid id, out IImages o);
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IImages { [PreserveSig] int GetImage(SIZE s, int flags, out nint bmp); }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int w, h; } [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    static readonly Dictionary<string, ImageSource?> pictures = [];
    /// The picture Explorer shows for a file: a preview, or the icon of its app. Null when there is none.
    public static async Task<ImageSource?> Thumb(string path, int size = 128) {
        var k = path + "|" + size; lock (pictures) if (pictures.TryGetValue(k, out var p)) return p;
        var got = await Task.Run(() => { ImageSource? r = null; var t = new Thread(() => r = Shell(path, size) ?? Plain(path, size)); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); t.Join(4000); return r; });
        lock (pictures) { if (pictures.Count > 120) pictures.Clear(); return pictures[k] = got; }
    }
    static ImageSource? Shell(string path, int size) { try { if (SHCreateItemFromParsingName(path, 0, typeof(IImages).GUID, out var o) != 0 || o.GetImage(new() { w = size, h = size }, 0, out var h) != 0 || h == 0) return null; try { return Alive(h); } finally { DeleteObject(h); } } catch { return null; } }
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, w, h, stride; public short planes, bits; public nint data; } [StructLayout(LayoutKind.Sequential)] struct HEAD { public int size, w, h; public short planes, bits; public int kind, bytes, x, y, used, important; public int extra; }
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int n, out BITMAP b); [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint h, int from, int lines, [Out] byte[] to, ref HEAD i, int use); [DllImport("user32")] static extern nint GetDC(nint h); [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    /// WPF's own way would lose what is see-through, so the points are read directly, top line first.
    static BitmapSource? Alive(nint h) {
        if (GetObjectW(h, Marshal.SizeOf<BITMAP>(), out var b) == 0 || b.w <= 0 || b.h <= 0) return null; var p = new byte[b.w * b.h * 4]; var i = new HEAD { size = 40, w = b.w, h = -b.h, planes = 1, bits = 32 }; var dc = GetDC(0); try { if (GetDIBits(dc, h, 0, b.h, p, ref i, 0) == 0) return null; } finally { ReleaseDC(0, dc); }
        if (!p.AsSpan().ContainsAnyExcept((byte)0)) return null; bool solid = true; for (int k = 3; k < p.Length; k += 4) if (p[k] != 0) { solid = false; break; } var s = BitmapSource.Create(b.w, b.h, 96, 96, solid ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null, p, b.w * 4); s.Freeze(); return s;
    }
    static ImageSource? Plain(string path, int size) { try { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelHeight = size; i.UriSource = new(path); i.EndInit(); i.Freeze(); return i; } catch { return null; } }
}

// MARK: what you copied lately. Off unless you turn it on, and never on disk.

public static class ClipHistory {
    static readonly List<string> items = []; static HwndSource? ear; static bool own; const int most = 20;
    public static IReadOnlyList<string> Items => items; public static event Action? Changed;
    public static bool On { get => Prefs.Bool("clipboardHistory"); set { Prefs.Set("clipboardHistory", value); Sync(); } }
    [DllImport("user32")] static extern bool AddClipboardFormatListener(nint h); [DllImport("user32")] static extern bool RemoveClipboardFormatListener(nint h);
    /// Call once at the start, on the window's thread. Windows then tells when something is copied, nothing has to keep looking.
    public static void Sync() {
        if (On == (ear != null)) return;
        if (!On) { RemoveClipboardFormatListener(ear!.Handle); ear.Dispose(); ear = null; items.Clear(); Tell(); return; }
        ear = new(new HwndSourceParameters("Blinkline clipboard") { ParentWindow = -3, WindowStyle = 0 }); ear.AddHook((nint h, int m, nint w, nint l, ref bool done) => { if (m == 0x31D) Heard(); return 0; }); AddClipboardFormatListener(ear.Handle);
    }
    static void Heard() {
        if (own) { own = false; return; }
        try {
            // Password managers mark what must not be kept.
            var d = Clipboard.GetDataObject(); if (d == null || d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || d.GetDataPresent("Clipboard Viewer Ignore") || d.GetData("CanIncludeInClipboardHistory") is MemoryStream s && s.ReadByte() == 0) return;
            if (d.GetData(DataFormats.UnicodeText) is not string t || t.Trim().Length == 0 || t.Length > 200_000 || Secret.Looks(t.Trim())) return; Front(t);
        } catch { }          // another app holds the clipboard at this moment
    }
    static void Front(string t) { items.Remove(t); items.Insert(0, t); if (items.Count > most) items.RemoveAt(most); Tell(); }
    static void Tell() { try { Changed?.Invoke(); } catch { } }
    internal static bool Put(IDataObject d) { for (int i = 0; i < 4; i++) try { own = ear != null; Clipboard.SetDataObject(d, true); return true; } catch { own = false; Thread.Sleep(30); } return false; }
    public static bool Copy(string t) { if (t.Length == 0 || !Put(new DataObject(DataFormats.UnicodeText, t))) return false; if (items.Contains(t)) Front(t); return true; }
    public static string? Now { get { try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch { return null; } } }
    public static void Clear() { items.Clear(); Tell(); }
}

// MARK: notes, which double as a teleprompter script

public static class NotesStore {
    static readonly string file = Path.Combine(Paths.Share, "notes.txt"); static readonly Lock gate = new(); static string text = Load(); static Timer? later; static bool dirty;
    static string Load() { AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush(); try { return File.ReadAllText(file); } catch { return ""; } }
    public static event Action? Changed;
    public static string Text { get => text; set { lock (gate) { if (value == text) return; text = value; dirty = true; later ??= new(_ => Flush()); later.Change(600, Timeout.Infinite); } try { Changed?.Invoke(); } catch { } } }
    public static void Append(string s) => Text += (text.Length == 0 || text.EndsWith('\n') ? "" : "\n") + s.TrimEnd() + "\n";
    public static void Flush() { lock (gate) { if (dirty && Paths.Write(file, text)) dirty = false; } }
    public static int Words => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}

// MARK: what is playing, in any app that tells Windows

public static class MediaNow {
    static GlobalSystemMediaTransportControlsSessionManager? all; static GlobalSystemMediaTransportControlsSession? session; static bool begun; static int turn; static string shown = "";
    public static string Title { get; private set; } = ""; public static string Artist { get; private set; } = ""; public static string App { get; private set; } = ""; public static ImageSource? Artwork { get; private set; } public static Color Tint { get; private set; } = Kit.Hex(0x8C8C96); public static bool Playing { get; private set; } public static TimeSpan Length { get; private set; }
    static TimeSpan at; static DateTime when; static double rate = 1;
    public static bool Has => Title.Length > 0;
    /// False when Windows can't tell what is playing.
    public static bool Available { get; private set; } = true; public static bool CanSeek { get; private set; }
    public static event Action? Changed;
    public static TimeSpan Position { get { var p = Playing ? at + (DateTime.UtcNow - when) * rate : at; return p < TimeSpan.Zero ? TimeSpan.Zero : Length > TimeSpan.Zero && p > Length ? Length : p; } }
    /// Call once, on the window's thread. After that Windows tells about every change.
    public static async void Start() {
        if (begun) return; begun = true;
        try { all = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); all.CurrentSessionChanged += (_, _) => Kit.Ui(Pick); Pick(); } catch { Available = false; Tell(); }
    }
    static void Pick() {
        try {
            var s = all?.GetCurrentSession(); if (session is { } o) { o.MediaPropertiesChanged -= Song; o.PlaybackInfoChanged -= State; o.TimelinePropertiesChanged -= Time; } session = s;
            if (s == null) { Title = Artist = App = shown = ""; Artwork = null; Playing = false; Length = at = TimeSpan.Zero; Tell(); return; }
            s.MediaPropertiesChanged += Song; s.PlaybackInfoChanged += State; s.TimelinePropertiesChanged += Time; App = Nice(s.SourceAppUserModelId); Read(); _ = Load();
        } catch { }
    }
    static void Song(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => Kit.Ui(() => _ = Load());
    static void State(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => Kit.Ui(Read);
    static void Time(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => Kit.Ui(Read);
    static void Read() {
        try {
            if (session is not { } s) return; var i = s.GetPlaybackInfo(); Playing = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; rate = i.PlaybackRate is { } r and > 0 ? r : 1; CanSeek = i.Controls.IsPlaybackPositionEnabled;
            var t = s.GetTimelineProperties(); Length = t.EndTime - t.StartTime; at = t.Position - t.StartTime; when = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime.UtcDateTime : DateTime.UtcNow; Tell();
        } catch { }
    }
    static async Task Load() {
        var mine = ++turn; try {
            if (session is not { } s) return; var p = await s.TryGetMediaPropertiesAsync(); if (mine != turn || p == null) return; Title = p.Title ?? ""; Artist = string.IsNullOrEmpty(p.Artist) ? p.AlbumArtist ?? "" : p.Artist; var k = Title + "|" + Artist; if (k != shown) Artwork = null; shown = k; Tell();
            if (p.Thumbnail == null) return; using var w = await p.Thumbnail.OpenReadAsync(); using var m = new MemoryStream(); await w.AsStreamForRead().CopyToAsync(m); if (mine != turn) return; m.Position = 0;
            var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 400; b.StreamSource = m; b.EndInit(); b.Freeze(); Artwork = b; Tint = TintOf(b); Tell();
        } catch { }
    }
    /// The colour a picture is remembered by: the lively points count more than grey ones.
    internal static Color TintOf(BitmapSource b) {
        try {
            var s = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(24.0 / b.PixelWidth, 24.0 / b.PixelHeight)), PixelFormats.Bgra32, null, 0); int w = s.PixelWidth, h = s.PixelHeight; var p = new byte[w * h * 4]; s.CopyPixels(p, w * 4, 0); double r = 0, g = 0, l = 0, n = 0.001;
            for (int i = 0; i < p.Length; i += 4) { double hi = Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])), lo = Math.Min(p[i], Math.Min(p[i + 1], p[i + 2])), k = 0.03 + Math.Pow((hi - lo) / 255, 1.4) * (hi / 255); l += p[i] * k; g += p[i + 1] * k; r += p[i + 2] * k; n += k; }
            var c = Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(l / n)); var top = Math.Max(c.R, Math.Max(c.G, c.B)); return top < 150 ? Kit.Mix(c, Colors.White, 0.32) : c;
        } catch { return Kit.Hex(0x8C8C96); }
    }
    /// "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify" and "chrome.exe" become names.
    internal static string Nice(string id) {
        var s = id.Contains('!') ? id[(id.LastIndexOf('!') + 1)..] : id; if (s is "App" or "Microsoft.ZuneMusic" or "") s = id.Split('_')[0].Split('.')[^1]; if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4]; s = s.Split('.')[^1];
        return s.ToLowerInvariant() switch { "chrome" => "Chrome", "msedge" => "Edge", "firefox" or "308046b0af4a39cb" => "Firefox", "brave" => "Brave", "zunemusic" => "Media Player", "vlc" => "VLC", "" => "", _ => char.ToUpperInvariant(s[0]) + s[1..] };
    }
    static void Tell() { foreach (Action f in Changed?.GetInvocationList() ?? []) try { f(); } catch { } }
    static async Task<bool> Do(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> f) { try { return session is { } s && await f(s); } catch { return false; } }
    public static Task<bool> PlayPause() => Do(s => s.TryTogglePlayPauseAsync()); public static Task<bool> Play() => Do(s => s.TryPlayAsync()); public static Task<bool> Pause() => Do(s => s.TryPauseAsync()); public static Task<bool> Next() => Do(s => s.TrySkipNextAsync()); public static Task<bool> Prev() => Do(s => s.TrySkipPreviousAsync());
    public static Task<bool> Seek(TimeSpan t) { at = t; when = DateTime.UtcNow; return Do(s => s.TryChangePlaybackPositionAsync(t.Ticks)); }
    /// Shows made-up music, for pictures of the pages.
    internal static void Pretend(string title, string artist, string app, ImageSource art, TimeSpan pos, TimeSpan length) { begun = true; Title = title; Artist = artist; App = app; Artwork = art; if (art is BitmapSource b) Tint = TintOf(b); Playing = true; at = pos; when = DateTime.UtcNow; Length = length; CanSeek = true; Available = true; Tell(); }
}
