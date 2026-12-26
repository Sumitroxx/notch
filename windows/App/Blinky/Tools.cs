// FileDesk: finds your files by what you remember about them, and opens, moves or renames them. It stays inside your own folders, never touches hidden or system
// ones, never overwrites, and can take its changes back. Facts: weather, the time elsewhere and currencies, asked directly because that takes a second instead of eight.
using System.Diagnostics; using System.Globalization; using System.IO; using System.Net.Http; using System.Runtime.InteropServices; using System.Text.Json.Nodes;
namespace Blinkline;

public static class FileDesk {
    static readonly Lock gate = new(); static Dictionary<int, string> hits = []; static int count; static string Store => Path.Combine(Paths.Share, "undo.json"); static Undo? log; static Undo Log => log ??= Undo.Load(Store, DateTimeOffset.Now);
    /// The request that changes belong to, and the file that is about to be given to somebody: copied last, or typed into a file chooser.
    public static string Job = ""; public static (string path, uint copy)? Given;
    static readonly Dictionary<string, string> kinds = new() { ["image"] = "png jpg jpeg gif webp heic bmp tif tiff svg", ["screenshot"] = "png jpg jpeg", ["pdf"] = "pdf", ["video"] = "mp4 mov mkv webm avi wmv m4v", ["audio"] = "mp3 wav m4a flac ogg aac wma", ["document"] = "doc docx odt rtf txt md pages html tex pdf", ["spreadsheet"] = "xls xlsx csv ods tsv", ["presentation"] = "ppt pptx odp key" };
    static readonly Dictionary<string, int> times = new() { ["today"] = 0, ["yesterday"] = 1, ["week"] = 7, ["month"] = 31, ["year"] = 366 };
    static readonly (string name, Environment.SpecialFolder at)[] places = [("Desktop", Environment.SpecialFolder.DesktopDirectory), ("Documents", Environment.SpecialFolder.MyDocuments), ("Pictures", Environment.SpecialFolder.MyPictures), ("Videos", Environment.SpecialFolder.MyVideos), ("Music", Environment.SpecialFolder.MyMusic)];
    /// Your usual folders. Windows may keep them in OneDrive, so it is asked where they are.
    public static string? Folder(string n) {
        var q = n.Trim().ToLowerInvariant(); if (q.Length < 3) return null; if (q == "home") return Paths.Home; if ("downloads".StartsWith(q) || q.StartsWith("download")) return Path.Combine(Paths.Home, "Downloads"); if (q.StartsWith("movie")) q = "videos";
        foreach (var (name, at) in places) { var l = name.ToLowerInvariant(); if (l.StartsWith(q) || q.StartsWith(l.TrimEnd('s'))) { var p = Environment.GetFolderPath(at); return p.Length > 0 ? p : null; } } return null;
    }
    /// Your own files only: nothing hidden, no program folders, no keys. A link counts as the place it leads to.
    public static bool Mine(string p) {
        try { var f = Path.GetFullPath(p); var real = Real(f); return Inside(f) && (real == f || Inside(real)); } catch { return false; }
    }
    static bool Inside(string f) => FileRules.Mine(f, Paths.Home, places.Select(x => Environment.GetFolderPath(x.at)).Where(d => d.Length > 3));          // Documents may live on another disk
    /// Follows links in the file itself and in every folder above it.
    static string Real(string f) {
        for (int i = 0; i < 12; i++) { var rest = ""; string? d = f, next = null; while (d != null) { FileSystemInfo x = Directory.Exists(d) ? new DirectoryInfo(d) : new FileInfo(d); if (x.Exists && x.ResolveLinkTarget(true) is { } t) { next = rest.Length == 0 ? t.FullName : Path.Combine(t.FullName, rest); break; } rest = rest.Length == 0 ? Path.GetFileName(d) : Path.Combine(Path.GetFileName(d), rest); d = Path.GetDirectoryName(d); } if (next == null) return f; f = next; } throw new IOException("links");
    }
    static IEnumerable<string> Search(string root, bool folders) {
        var o = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint }; var todo = new Queue<(string, int)>(); todo.Enqueue((root, 0)); var t = Stopwatch.StartNew();
        while (todo.Count > 0 && t.Elapsed.TotalSeconds < 5) {          // near folders first, so what lies on the desktop is found before what lies deep
            var (d, deep) = todo.Dequeue(); List<string> dirs, files; try { dirs = [.. Directory.EnumerateDirectories(d, "*", o).Where(Mine)]; files = folders ? [] : [.. Directory.EnumerateFiles(d, "*", o)]; } catch { continue; }
            foreach (var x in folders ? dirs : files) yield return x; if (deep < 7) foreach (var x in dirs) todo.Enqueue((x, deep + 1));
        }
    }
    static DateTime Date(string p) { try { var a = File.GetLastWriteTime(p); var b = File.GetCreationTime(p); return a > b ? a : b; } catch { return DateTime.MinValue; } }
    static bool Fits(string p, string kind) => !kinds.TryGetValue(kind, out var e) || e.Split(' ').Contains(Path.GetExtension(p).TrimStart('.').ToLowerInvariant()) && (kind != "screenshot" || Path.GetFileName(p).Contains("screen", StringComparison.OrdinalIgnoreCase) || p.Contains("\\Screenshots\\", StringComparison.OrdinalIgnoreCase));
    /// In the background. The newest first, with a number for each.
    public static string Find(string words, string kind, string since, string at) {
        var w = words.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Take(6).ToArray(); var f = at.Length == 0 || at == "any" ? null : Folder(at); bool any = w.Length == 0 && (kind.Length == 0 || kind == "any") && !times.ContainsKey(since);
        DateTime? from = any ? DateTime.Today.AddDays(-7) : times.TryGetValue(since, out var d) ? DateTime.Today.AddDays(-d) : null; var roots = f != null ? [f] : places.Select(x => Environment.GetFolderPath(x.at)).Append(Path.Combine(Paths.Home, "Downloads")).Append(Paths.Home).Where(x => x.Length > 3 && Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var r in roots) foreach (var p in Search(r, kind == "folder")) { if (Mine(p) && Fits(p, kind)) all.Add(p); if (all.Count > 60000) break; }
        List<string> pick(string[] ws) => [.. all.Where(p => ws.All(x => Path.GetFileName(p).Contains(x, StringComparison.CurrentCultureIgnoreCase)) && (from == null || Date(p) >= from))]; var l = pick(w); if (l.Count == 0 && w.Length > 1) l = pick([w.MaxBy(x => x.Length)!]); if (l.Count == 0) return "No file fits. Try fewer or other words, another kind, or a longer time.";
        var s = l.Select(p => (p, Date(p))).OrderByDescending(x => x.Item2).Take(12).ToList(); lock (gate) { if (count > 900) { count = 0; hits = []; } return (l.Count > 12 ? $"The newest 12 of {l.Count}:\n" : "") + string.Join("\n", s.Select(x => { hits[++count] = x.p; return $"f{count} {Line(x.p, x.Item2)}"; })); }
    }
    static string Line(string p, DateTime d) {
        var t = d.ToString("h:mm tt", CultureInfo.InvariantCulture); var day = d.Date == DateTime.Today ? "today " + t : d.Date == DateTime.Today.AddDays(-1) ? "yesterday " + t : d.ToString("d MMM yyyy", CultureInfo.InvariantCulture); var dir = (Path.GetDirectoryName(p) ?? "").Replace(Paths.Home + "\\", "").Replace(Paths.Home, "home"); long n = 0; try { if (File.Exists(p)) n = new FileInfo(p).Length; } catch { }
        return $"“{Path.GetFileName(p)}”{(Directory.Exists(p) ? ", folder" : "")}, in {dir}, {day}" + (n > 0 ? ", " + (n > 1 << 30 ? $"{n / 1073741824.0:0.0} GB" : n > 1 << 20 ? $"{n / 1048576.0:0.0} MB" : $"{Math.Max(1, n / 1024)} KB") : "");
    }
    /// "My latest video": the app's own search, with nothing of the model in it.
    public static List<string> Newest(IReadOnlyCollection<string> ends, string said) {
        var k = ends.Contains("mp4") ? "video" : ends.Contains("png") ? "image" : ends.Count == 1 && ends.Contains("pdf") ? "pdf" : null; if (k == null) return []; var s = said.ToLowerInvariant(); var f = new[] { "desktop", "downloads", "documents", "videos", "pictures" }.FirstOrDefault(s.Contains) is { } n ? Folder(n) : null;
        return [.. (f != null ? [f] : places.Take(4).Select(x => Environment.GetFolderPath(x.at)).Append(Path.Combine(Paths.Home, "Downloads"))).Where(Directory.Exists).SelectMany(r => Search(r, false)).Where(p => Fits(p, k) && Mine(p) && Date(p) > DateTime.Today.AddDays(-31)).Distinct().OrderByDescending(Date).Take(3)];
    }
    public static string? At(int n) { lock (gate) return hits.TryGetValue(n, out var p) && (File.Exists(p) || Directory.Exists(p)) ? p : null; }
    /// Files that run or install something.
    static readonly HashSet<string> runs = [.. "exe msi msix msixbundle appx appxbundle appinstaller com scr bat cmd ps1 psm1 vbs vbe js jse wsf wsh hta reg lnk url jar py pyw pif cpl msc inf iso img vhd vhdx application gadget chm sh rb pl settingcontent-ms library-ms search-ms".Split(' ')];
    public static bool Runs(string p) => runs.Contains(Path.GetExtension(p.TrimEnd('.', ' ')).TrimStart('.').ToLowerInvariant());
    public static Guard.Say Check(string what, string p) => what == "open" && Runs(p) ? new Guard.Say.Ask($"Open “{Path.GetFileName(p)}”? It can run or install something.", Guard.Kind.Trust) : Guard.Say.Fine;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FILEOP { public nint h; public uint f; public string from; public string? to; public ushort flags; public bool aborted; public nint map; public string? title; } [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FILEOP o);
    /// In the background. Returns what is true now, or what went wrong.
    public static (bool ok, string say) Act(string what, string? p, string to) {
        if (what == "undo") lock (gate) { var r = Log.Back(Job); Log.Save(Store); return r; }
        if (p == null || !Mine(p)) return (false, "That file isn't there any more. Search again."); var n = Path.GetFileName(p);
        (bool, string) put(string t, string say) {
            if (!Mine(t)) return (false, "That place is outside the user's own folders."); if (File.Exists(t) || Directory.Exists(t)) return (false, $"There is already something called “{Path.GetFileName(t)}” there. Nothing was changed.");
            try { if (Directory.Exists(p)) Directory.Move(p, t); else File.Move(p, t, false); } catch (Exception e) { return (false, "That didn't work: " + (e is UnauthorizedAccessException ? "Windows doesn't allow it." : e is IOException ? "it may be open in another app." : e.Message)); }
            lock (gate) { foreach (var k in hits.Where(x => x.Value == p).Select(x => x.Key).ToList()) hits[k] = t; Log.Note(p, t, Job, DateTimeOffset.Now); Log.Save(Store); } return (true, say);
        }
        switch (what) {
            case "open": try { Process.Start(new ProcessStartInfo(p) { UseShellExecute = true }); return (true, $"Opened “{n}”."); } catch { return (false, $"No app here opens “{n}”."); }
            case "show": try { Process.Start("explorer.exe", $"/select,\"{p}\""); return (true, $"“{n}” is selected in File Explorer."); } catch { return (false, "File Explorer didn't open."); }
            case "copy": if (!On.Ui(() => ShelfStore.Copy(new(p, null, DateTime.Now)))) return (false, "The clipboard is in use. Try again."); Given = (p, Native.GetClipboardSequenceNumber()); return (true, $"“{n}” is copied. Ctrl+V puts it in a folder, a chat or a mail. In an open file chooser: type {p} into File name, then return.");
            case "move": var d = Folder(to) ?? (int.TryParse(new string([.. to.Where(char.IsAsciiDigit)]), out var k) ? At(k) : null) ?? Search(Paths.Home, true).FirstOrDefault(x => Path.GetFileName(x).Equals(to.Trim(), StringComparison.OrdinalIgnoreCase)); return d == null || !Directory.Exists(d) ? (false, $"I don't know the folder “{to}”. Find it first, then give its number.") : put(Path.Combine(d, n), $"Moved “{n}” to {Path.GetFileName(d)}.");
            case "rename": var t = string.Concat(to.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).TrimEnd('.', ' '); if (t.Length == 0 || t[0] == '.') return (false, "It needs a new name."); var e = Path.GetExtension(p); if (e.Length > 0 && !Path.GetExtension(t).Equals(e, StringComparison.OrdinalIgnoreCase)) t += e; return put(Path.Combine(Path.GetDirectoryName(p)!, t), $"It is called “{t}” now.");
            case "trash": var o = new FILEOP { f = 3, from = p + "\0", flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000 }; return SHFileOperationW(ref o) == 0 && !o.aborted && !File.Exists(p) && !Directory.Exists(p) ? (true, $"“{n}” is in the Recycle Bin. It can be restored there.") : (false, "It couldn't be put in the Recycle Bin, so it is still there.");          // 0x4000: asks before it would be gone for good, as on a USB stick
            default: return (false, "I can open, show, copy, move, rename, trash or undo.");
        }
    }
}
public static class Facts {
    // Weather and places come from Open-Meteo, rates from ExchangeRate-API. They only get the name of the place or the currency.
    static readonly HttpClient net = new(new SocketsHttpHandler { UseCookies = false }) { Timeout = TimeSpan.FromSeconds(6) }; static async Task<JsonNode?> Json(string u) { try { return JsonNode.Parse(await net.GetStringAsync(u)); } catch { return null; } }
    static async Task<JsonNode?> Place(string n) => (await Json("https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&format=json&name=" + Uri.EscapeDataString(n.Pre(60))))?["results"]?[0];
    static string Sky(int c) => c switch { 0 => "clear", 1 => "mostly clear", 2 => "partly cloudy", 3 => "cloudy", 45 or 48 => "fog", >= 51 and <= 57 => "drizzle", >= 61 and <= 67 => "rain", >= 71 and <= 77 or 85 or 86 => "snow", >= 80 and <= 82 => "showers", >= 95 => "thunderstorms", _ => "" };
    static string N(JsonNode? v) => v == null ? "?" : Math.Round(v.GetValue<double>()).ToString(CultureInfo.InvariantCulture); static string S(double d) => d.ToString(CultureInfo.InvariantCulture);
    public static async Task<string> Get(string what, string of) { try { switch (what) {
        case "weather":
            var zone = TimeZoneInfo.Local; if (of.Trim().Length == 0) { if (!TimeZoneInfo.TryConvertWindowsIdToIanaId(zone.Id, out var iana)) iana = zone.Id; of = iana.Split('/')[^1].Replace('_', ' ').Replace("Calcutta", "Kolkata"); } var p = await Place(of); if (p == null) return "That place wasn't found.";
            var w = await Json($"https://api.open-meteo.com/v1/forecast?latitude={S(p["latitude"]!.GetValue<double>())}&longitude={S(p["longitude"]!.GetValue<double>())}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max,weather_code&timezone=auto&forecast_days=4"); if (w?["current"] is not { } c || w["daily"] is not { } d) return "The weather service didn't answer.";
            return $"{p["name"]}, now: {N(c["temperature_2m"])}°C, feels like {N(c["apparent_temperature"])}°C, {Sky((int?)c["weather_code"] ?? -1)}, humidity {N(c["relative_humidity_2m"])}%, wind {N(c["wind_speed_10m"])} km/h\n" + string.Join("\n", d["time"]!.AsArray().Select((x, i) => $"{x}: {N(d["temperature_2m_min"]?[i])} to {N(d["temperature_2m_max"]?[i])}°C, {Sky((int?)d["weather_code"]?[i] ?? -1)}, rain chance {N(d["precipitation_probability_max"]?[i])}%"));
        case "time": var q = await Place(of); if (q?["timezone"] is not { } z) return "That place wasn't found."; return $"In {q["name"]} it is {TimeZoneInfo.ConvertTime(DateTimeOffset.Now, TimeZoneInfo.FindSystemTimeZoneById(z.ToString())).ToString("h:mm tt, dddd d MMMM", CultureInfo.InvariantCulture)}.";
        case "money":
            var names = new Dictionary<string, string> { ["dollar"] = "USD", ["dollars"] = "USD", ["$"] = "USD", ["rupee"] = "INR", ["rupees"] = "INR", ["₹"] = "INR", ["euro"] = "EUR", ["euros"] = "EUR", ["€"] = "EUR", ["pound"] = "GBP", ["pounds"] = "GBP", ["£"] = "GBP", ["yen"] = "JPY", ["dirham"] = "AED", ["dirhams"] = "AED" }; foreach (var s in "$₹€£") of = of.Replace(s.ToString(), $" {s} ");
            var t = of.Replace(",", "").Split(' ', StringSplitOptions.RemoveEmptyEntries); var l = t.Select(x => names.GetValueOrDefault(x.ToLowerInvariant()) ?? (x.Length == 3 && x.All(char.IsAsciiLetter) && x.ToLowerInvariant() is not ("how" or "the") ? x.ToUpperInvariant() : null)).OfType<string>().ToList(); if (l.Count == 0) return "Say it like 100 USD to INR.";
            double a = t.Select(x => double.TryParse(x, CultureInfo.InvariantCulture, out var v) ? v : (double?)null).FirstOrDefault(x => x != null) ?? 1; string from = l[0], to = l.Count > 1 ? l[1] : from == "INR" ? "USD" : "INR"; var j = await Json("https://open.er-api.com/v6/latest/" + from); if (j?["rates"]?[to] is not { } r) return "No rate for that."; double rate = r.GetValue<double>(), sum = a * rate; string f(double v) => v.ToString(v < 1 ? "0.####" : "#,##0.00", CultureInfo.InvariantCulture);
            return $"{a.ToString("#,##0.##", CultureInfo.InvariantCulture)} {from} = {f(sum)} {to} (1 {from} = {f(rate)} {to}, rate of {(j["time_last_update_utc"]?.ToString() ?? "").Pre(16)})";
        default: return "what has to be weather, time or money.";
    } } catch { return "That service didn't answer."; } }
}
