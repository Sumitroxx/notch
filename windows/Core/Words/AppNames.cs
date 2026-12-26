// AppNames: finds an app by the name you say, also when it was misheard. Which apps there are is told by the app itself.
using App = (string Name, string Target);
namespace Blinkline;

/// An app is its name and its target: whatever starts it, such as the path of its shortcut or its app id.
public static class AppNames {
    /// Letters and digits only: "What's App", "whatsapp" and names with invisible marks are all the same.
    public static string Tidy(string s) => Text.Tidy(s);
    public static string Clean(string s) => string.Concat(Letters.Cut(Letters.Fold(s)));
    /// Without the maker and the year, as people say it: "Google Chrome" is Chrome, "Adobe Premiere Pro 2026" is Premiere Pro.
    public static string Short(string n) => Clean(n.Put("^(Google|Microsoft|Adobe|Windows) +| +20\\d\\d$", ""));
    /// Other names for what comes with Windows, also the ones from a Mac. The first one that is there counts.
    static readonly Dictionary<string, string[]> nick = Nicks([
        ("vscode|vs code|visual studio code", "visual studio code"), ("file explorer|windows explorer|explorer|finder|files|my computer|this pc", "file explorer|explorer"), ("notepad|text edit", "notepad"),
        ("settings|system settings|system preferences|pc settings|windows settings", "settings"), ("edge|ms edge|microsoft edge", "microsoft edge|edge"), ("terminal|windows terminal", "terminal|windows terminal|windows powershell|command prompt"),
        ("cmd|command prompt|command line", "command prompt|terminal|windows terminal"), ("powershell|power shell|windows powershell", "windows powershell|powershell|powershell 7|terminal"), ("word|ms word|microsoft word", "word|microsoft word"),
        ("excel|ms excel|microsoft excel", "excel|microsoft excel"), ("powerpoint|power point|ppt|ms powerpoint|microsoft powerpoint", "powerpoint|microsoft powerpoint"), ("outlook|ms outlook", "outlook|outlook classic|microsoft outlook"), ("calculator|calc", "calculator"), ("paint|ms paint", "paint"),
        ("snipping tool|snip tool|snip|screenshot tool", "snipping tool|snip and sketch|snip sketch"), ("photos|microsoft photos|photo viewer", "photos|microsoft photos"), ("task manager|activity monitor", "task manager"), ("store|app store|microsoft store|windows store", "microsoft store|store"), ("system monitor|resource monitor", "resource monitor")]);
    static Dictionary<string, string[]> Nicks((string, string)[] l) { var d = new Dictionary<string, string[]>(); foreach (var (said, to) in l) foreach (var s in said.Split('|')) d[Clean(s)] = [.. to.Split('|').Select(Clean)]; return d; }
    /// Is that another name for this app?
    public static bool Known(string said, string app) => nick.TryGetValue(Clean(said), out var l) && l.Contains(Clean(app));
    static App? One(IEnumerable<App> l, Func<App, bool> f) { foreach (var a in l) if (f(a)) return a; return null; }
    /// The exact name, the name without its maker, or the start of it.
    public static App? Named(string n, IReadOnlyList<App> l) {
        var q = Clean(n); if (Letters.Count(q) < 2) return null; if (One(l, a => Clean(a.Name) == q) is { } e) return e;
        if (nick.TryGetValue(q, out var k)) foreach (var x in k) if (One(l, a => Clean(a.Name) == x) is { } b) return b;
        return One(l, a => Short(a.Name) == q) ?? One(l.OrderBy(a => Letters.Count(a.Name)), a => Clean(a.Name).Begins(q));
    }
    /// The best guess for a name that was said, or nil when nothing comes close.
    public static App? Find(string n, IReadOnlyList<App> l) {
        if (Named(n, l) is { } a) return a; var q = Clean(n); int c = Letters.Count(q); if (c < 4) return null;
        if ((One(l, x => Clean(x.Name).Contains(q)) ?? One(l, x => Clean(x.Name) is var y && Letters.Count(y) >= 5 && q.Contains(y))) is { } b) return b;
        if (l.Count == 0) return null; var (app, far) = l.Select(x => (x, Far(q, Clean(x.Name)))).MinBy(x => x.Item2); return far <= Math.Max(1, c / 4) ? app : null;
    }
    /// The names that come closest.
    public static List<string> Like(string n, IReadOnlyList<App> l) { var q = Clean(n); return [.. l.OrderBy(a => Far(q, Clean(a.Name))).Take(5).Select(a => a.Name)]; }
    /// How many letters differ.
    public static int Far(string a, string b) {
        string[] x = Letters.Seen(a), y = Letters.Seen(b); if (x.Length == 0 || y.Length == 0) return Math.Max(x.Length, y.Length); var r = Enumerable.Range(0, y.Length + 1).ToArray();
        for (int i = 1; i <= x.Length; i++) { int d = r[0]; r[0] = i; for (int j = 1; j <= y.Length; j++) { int k = r[j]; r[j] = Math.Min(Math.Min(r[j] + 1, r[j - 1] + 1), d + (x[i - 1] == y[j - 1] ? 0 : 1)); d = k; } }
        return r[y.Length];
    }
}
