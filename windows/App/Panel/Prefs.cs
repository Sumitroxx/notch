// Prefs: where the app keeps its files, and the settings, in one small JSON file that you can read.
using System.IO; using System.Text; using System.Text.Json; using System.Text.Json.Nodes; using System.Threading;
namespace Blinkline;

public static class Paths {
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    /// Everything of ours is in here. BLINKLINE_SHARE points a test at another folder.
    public static readonly string Share = Folder(Environment.GetEnvironmentVariable("BLINKLINE_SHARE") is { Length: > 0 } s ? s : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Blinkline"));
    /// Large or private to this PC: speech models and the log. It never moves to another PC with your profile.
    public static readonly string Local = Folder(Environment.GetEnvironmentVariable("BLINKLINE_SHARE") is { Length: > 0 } t ? Path.Combine(t, "local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Blinkline"));
    public static string Shelf => Folder(Path.Combine(Share, "shelf"));
    static string Folder(string p) { try { Directory.CreateDirectory(p); } catch { } return p; }
    static readonly Lock gate = new(); static string? claude; static long looked = long.MinValue / 2;
    /// Claude's command line tool. Looked up again every few seconds at most, so an install while this runs is noticed.
    public static string? Claude { get { lock (gate) {
        var now = Environment.TickCount64; if (now - looked < 3000) return claude; looked = now;
        if (claude != null && File.Exists(claude)) return claude; return claude = Find();
    } } }
    static string? Find() {
        static string At(Environment.SpecialFolder f, string rest) => Path.Combine(Environment.GetFolderPath(f), rest);
        var list = new List<string>();
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) if (Path.IsPathFullyQualified(d.Trim('"'))) { list.Add(Path.Combine(d.Trim('"'), "claude.exe")); list.Add(Path.Combine(d.Trim('"'), "claude.cmd")); }
        list.Add(Path.Combine(Home, @".local\bin\claude.exe")); list.Add(At(Environment.SpecialFolder.ApplicationData, @"npm\claude.cmd")); list.Add(At(Environment.SpecialFolder.LocalApplicationData, @"Programs\claude\claude.exe"));
        foreach (var p in list) try { if (File.Exists(p)) return p; } catch { }
        return null;
    }
    /// Writes next to the file first and then swaps, so a crash never leaves half a file.
    public static bool Write(string path, string text) {
        var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try { File.WriteAllText(tmp, text, new UTF8Encoding(false)); File.Move(tmp, path, true); return true; } catch { try { File.Delete(tmp); } catch { } return false; }
    }
}

public static class Prefs {
    static readonly Lock gate = new(); static readonly string file = Path.Combine(Paths.Share, "settings.json"); static readonly JsonObject all = Load(); static Timer? later; static bool dirty;
    static readonly JsonSerializerOptions pretty = new() { WriteIndented = true };
    /// The key that changed. Comes on the thread that changed it.
    public static event Action<string>? Changed;
    static JsonObject Load() {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush(); if (!File.Exists(file)) return [];
        try { if (JsonNode.Parse(File.ReadAllText(file)) is JsonObject o) return o; } catch (IOException) { return []; } catch { }
        try { File.Copy(file, file + ".broken", true); } catch { } return [];          // kept, so nothing you set is lost for good
    }
    static T? Get<T>(string k) { lock (gate) try { return all[k] is JsonNode n ? n.GetValue<T>() : default; } catch { return default; } }
    static bool Has(string k) { lock (gate) return all[k] != null; }
    public static string Str(string key, string def = "") => Get<string>(key) ?? def;
    public static bool Bool(string key, bool def = false) => Has(key) ? Get<bool?>(key) ?? def : def;
    public static double Num(string key, double def = 0) => Has(key) ? Get<double?>(key) ?? def : def;
    public static HashSet<string> List(string key) { lock (gate) try { return all[key] is JsonArray a ? [.. a.Select(x => x?.GetValue<string>() ?? "")] : []; } catch { return []; } }
    public static void Set(string key, string value) => Put(key, JsonValue.Create(value));
    public static void Set(string key, bool value) => Put(key, JsonValue.Create(value));
    public static void Set(string key, double value) { if (double.IsFinite(value)) Put(key, JsonValue.Create(value)); }
    public static void Set(string key, IEnumerable<string> value) => Put(key, new JsonArray([.. value.Select(x => (JsonNode)JsonValue.Create(x))]));
    static void Put(string k, JsonNode v) {
        lock (gate) { if (JsonNode.DeepEquals(all[k], v)) return; all[k] = v; dirty = true; later ??= new(_ => Flush()); later.Change(250, Timeout.Infinite); }          // a slider changes often: written once it rests
        foreach (Action<string> f in Changed?.GetInvocationList() ?? []) try { f(k); } catch { }
    }
    /// Writes now. Happens by itself a moment after a change and when the app ends.
    public static void Flush() { lock (gate) { if (!dirty) return; if (Paths.Write(file, all.ToJsonString(pretty))) dirty = false; } }
}
