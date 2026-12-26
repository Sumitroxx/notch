// UsageMath: the plan limits of the Claude accounts, where they are heading, and the tokens in Claude Code's own logs. Only numbers and text, the app asks Claude and reads the files.
using System.Globalization; using System.Text.Json;
namespace Blinkline;

public static class UsageMath {
    static DateTimeOffset At(DateTimeOffset? now) => now ?? DateTimeOffset.UtcNow;
    /// Window: how many seconds it lasts, such as five hours.
    public sealed record Limit(string Key, string Title, double Pct, DateTimeOffset? Reset, double? Window) {
        /// The reset time has passed since these numbers were read, so the real value is close to zero.
        public bool Lapsed(DateTimeOffset? now = null) => Reset is { } r && r <= At(now);
        public double Now(DateTimeOffset? now = null) => Lapsed(now) ? 0 : Pct;
        /// How much of the window is over, from 0 to 1.
        public double? Elapsed(DateTimeOffset? now = null) => Reset is { } r && Window is { } w && !Lapsed(now) ? Math.Clamp(1 - (r - At(now)).TotalSeconds / w, 0, 1) : null;
        /// Where this lands at the reset if use goes on at the same average speed.
        public double? Projected(DateTimeOffset? now = null) => Elapsed(now) is { } e && e > 0.04 && Pct > 0 ? Pct / e : null;
        /// Seconds until it runs out at this speed, only if that is before the reset.
        public double? RunsOut(DateTimeOffset? now = null) {
            if (Reset is not { } r || Window is not { } w || Pct <= 0 || Lapsed(now)) return null; if (Pct >= 100) return 0;
            double gone = Math.Max(300, (At(now) - r.AddSeconds(-w)).TotalSeconds), left = (100 - Pct) / (Pct / gone); return left < (r - At(now)).TotalSeconds ? left : null;
        }
    }
    public sealed record Usage(IReadOnlyList<Limit> Limits, string? Error = null, DateTimeOffset? Updated = null) {
        public static readonly Usage None = new([]);
        public Limit? this[string k] => Limits.FirstOrDefault(l => l.Key == k);
        public Limit? Five => this["five_hour"]; public Limit? Week => this["seven_day"];
        public bool Locked => Limits.Count == 0 && Updated == null && Error != "Offline" || Error != null && ((string[])["signed in", "Sign-in", "logged in", "expired"]).Any(Error.Contains);
        /// How much can still be used right now: the tighter of the two limits.
        public double Free(DateTimeOffset? now = null) => Limits.Count == 0 ? 0 : 100 - Math.Max(Five?.Now(now) ?? 0, Week?.Now(now) ?? 0);
        /// What is shown after the next answer: with an error the last good numbers stay, but it says so.
        public Usage Then(Usage next) => next.Error == null || Limits.Count == 0 ? next : this with { Error = next.Error };
    }
    /// The account with clearly more room, if switching is worth it.
    public static string? Better(IReadOnlyDictionary<string, Usage> l, DateTimeOffset? now = null) { var s = l.Where(x => x.Value.Limits.Count > 0).OrderByDescending(x => x.Value.Free(now)).ToList(); return s.Count > 1 && s[0].Value.Free(now) - s[1].Value.Free(now) >= 10 ? s[0].Key : null; }
    /// Seconds until it may ask again. A Claude that gave no numbers three times in a row is asked four times a day, not all the time.
    public static double Gap(int misses, bool open) => misses > 2 ? 21600 : open ? 120 : 600;
    /// Claude's own command tells the limits with /usage, which costs nothing. The app never sees or opens a sign-in.
    public static readonly string[] Ask = ["-p", "/usage", "--output-format", "stream-json", "--verbose", "--strict-mcp-config", "--no-session-persistence", "--tools", "", "--setting-sources", ""];
    /// Where Claude keeps each account. A folder with the account's name, such as .claude-work, is clear. The usual folder, written as "", belongs to the one account that is left. When several are left nobody can say whose it is, so none of them gets its numbers.
    public static Dictionary<string, string> Places(IReadOnlyList<string> names, Func<string, bool> there, IReadOnlyDictionary<string, string[]>? profiles = null) {
        var p = new Dictionary<string, string>();
        foreach (var n in names) if (profiles?.GetValueOrDefault(n)?.Select(f => "." + f.ToLowerInvariant()).FirstOrDefault(f => f.StartsWith(".claude-") && there(f)) is { } f && !p.ContainsValue(f)) p[n] = f;          // the app's own folder says it best, whatever you call the account
        foreach (var n in names) if (!p.ContainsKey(n)) { var s = n.ToLowerInvariant(); if (s.StartsWith("claude ")) s = s[7..]; var f = ".claude-" + s.Replace(' ', '-'); if (there(f) && !p.ContainsValue(f)) p[n] = f; }
        var left = names.Where(n => !p.ContainsKey(n)).ToList(); if (left.Count == 1) p[left[0]] = ""; return p;
    }
    static DateTimeOffset? When(string? s) => DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
    static DateTimeOffset Unix(double s) => DateTimeOffset.UnixEpoch.AddSeconds(s);
    /// Reads the limits out of what the command wrote.
    public static List<Limit> Report(string output) {
        foreach (var l in output.Split('\n')) if (l.Contains("\"usage_report\"") && Letters.Json(l).At("usage_report").At("rate_limits").At("limits") is { ValueKind: JsonValueKind.Array } all)
            return [.. all.EnumerateArray().Where(x => x.Num("percent") != null && (x.Str("kind") is "session" or "weekly_all")).Select(x => { bool five = x.Str("kind") == "session"; return new Limit(five ? "five_hour" : "seven_day", five ? "5-hour" : "Weekly", x.Num("percent")!.Value, When(x.Str("resets_at")), five ? 18000 : 604800); })];
        return [];
    }
    /// The limits in a saved snapshot.
    public static List<Limit> Limits(JsonElement? x) => [.. x.List().Where(l => l.Str("key") != null && l.Str("title") != null && l.Num("pct") != null).Select(l => { var k = l.Str("key")!; return new Limit(k, l.Str("title")!, l.Num("pct")!.Value, l.Num("resets_at") is { } r ? Unix(r) : null, l.Num("window") ?? (k == "five_hour" ? 18000 : k.StartsWith("seven_day") ? 604800 : null)); })];
    /// T: seconds since 1970. Week is -1 where it wasn't known.
    public readonly record struct Point(double T, double Five, double Week);
    /// Percentages only, no secrets.
    public static string Snapshot(IEnumerable<(string Name, Usage Usage, IReadOnlyList<Point> History)> accounts, DateTimeOffset now) => JsonSerializer.Serialize(new Dictionary<string, object?> { ["updated"] = now.ToUnixTimeSeconds(), ["accounts"] = accounts.Select(a => {
        var o = new Dictionary<string, object?> { ["name"] = a.Name, ["limits"] = a.Usage.Limits.Select(l => new Dictionary<string, object?> { ["key"] = l.Key, ["title"] = l.Title, ["pct"] = l.Pct, ["resets_at"] = l.Reset?.ToUnixTimeSeconds() }), ["history"] = a.History.Select(h => new[] { Math.Floor(h.T), h.Five, h.Week }) };
        if (a.Usage.Error is { } e) o["error"] = e; if (a.Usage.Updated is { } t) o["updated"] = t.ToUnixTimeSeconds(); return o; }) });
    public static List<(string Name, Usage Usage, List<Point> History)> Load(string json) => [.. Letters.Json(json).At("accounts").List().Where(a => a.Str("name") != null).Select(a => (a.Str("name")!, new Usage(Limits(a.At("limits")), a.Str("error"), a.Num("updated") is { } t ? Unix(t) : null),
        a.At("history").List().Where(h => h.ValueKind == JsonValueKind.Array && h.GetArrayLength() >= 2 && h.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number)).Select(h => new Point(h[0].GetDouble(), h[1].GetDouble(), h.GetArrayLength() > 2 ? h[2].GetDouble() : -1)).ToList()))];
    /// Every point for a day, then one per 20 minutes for eight days.
    public static List<Point> Thin(IEnumerable<Point> l, double now) { double last = 0; return [.. l.Where(p => { if (p.T > now - 86400) return true; if (p.T < now - 8 * 86400 || p.T - last < 1200) return false; last = p.T; return true; })]; }
    /// What is worth a word after new numbers: high at 80 and 95 percent, or fresh again. Tell each Id only once.
    public static List<(string Id, Limit Limit, bool Fresh)> Warnings(string account, Usage old, Usage now) {
        var o = new List<(string, Limit, bool)>();
        foreach (var l in now.Limits) {
            var key = l.Reset is { } r ? (r.ToUnixTimeSeconds() / 600).ToString(CultureInfo.InvariantCulture) : "-"; int th = l.Pct >= 95 ? 95 : l.Pct >= 80 ? 80 : 0; if (th > 0) o.Add(($"alert|{account}|{l.Key}|{key}|{th}", l, false));
            if (old[l.Key] is { Pct: >= 50 } b && l.Pct < b.Pct - 30) o.Add(($"reset|{account}|{l.Key}|{key}", l, true));
        }
        return o;
    }

    // MARK: tokens, counted from Claude Code's own chat logs

    public readonly record struct Tok(long All, long Fresh, double Cost) {
        public static Tok operator +(Tok a, Tok b) => new(a.All + b.All, a.Fresh + b.Fresh, a.Cost + b.Cost);
        /// What a reply weighs against your limits, in list prices. Measured from Claude's own cost reports, December 2026.
        public static double Weigh(string family, JsonElement? u) {
            static double N(JsonElement? d, string k) => d.Num(k) ?? 0; var f = family.ToLowerInvariant();
            double p = f.StartsWith("haiku") ? 0.1 : f.StartsWith("sonnet") ? 2 : f.StartsWith("fable") ? 8 : 4, few = N(u.At("cache_creation"), "ephemeral_5m_input_tokens"), all = N(u, "cache_creation_input_tokens");
            return p * (N(u, "input_tokens") + 1.25 * few + 2 * Math.Max(0, all - few) + 0.1 * N(u, "cache_read_input_tokens") + 5 * N(u, "output_tokens")) / 1_000_000;
        }
        public static double Weigh(string family, string json) => Weigh(family, Letters.Json(json));
    }
    /// "claude-opus-5-6" -> "Opus 5.6"
    public static string Family(string m) {
        var p = m.Replace("claude-", "").Parts('-').ToList(); if (p.Count > 0 && p[^1].Length >= 8 && p[^1].All(char.IsAsciiDigit)) p.RemoveAt(p.Count - 1);
        return p.Count == 0 || !char.IsLetter(p[0][0]) ? "Other" : Letters.Capital(p[0]) + (p.Count > 1 ? " " + string.Join(".", p.Skip(1)) : "");
    }
    public const double Keep = 35 * 86400.0;
    /// What is known of one log: how far it was read, and its tokens by hour and model. Only what was added since last time is read, so a 200 MB log costs a few kilobytes per check.
    /// When the file got shorter than Offset, it was replaced: start with a new one.
    public sealed class Log {
        public long Offset { get; set; } public Dictionary<long, Dictionary<string, Tok>> Hours { get; set; } = []; public List<string> Recent { get; set; } = [];
        public Log Copy() => new() { Offset = Offset, Hours = Hours.ToDictionary(h => h.Key, h => new Dictionary<string, Tok>(h.Value)), Recent = [.. Recent] };
        /// One line of it.
        public void Read(string line, double now) {
            if (!line.Contains("\"usage\"")) return; var j = Letters.Json(line); var msg = j.At("message"); var u = msg.At("usage"); if (When(j.Str("timestamp")) is not { } w || u is not { ValueKind: JsonValueKind.Object }) return; double t = w.ToUnixTimeMilliseconds() / 1000.0; if (t <= now - Keep) return;
            var id = msg.Str("id") + "|" + j.Str("requestId"); if (Recent.Contains(id)) return;          // one reply is logged once per block
            Recent.Add(id); if (Recent.Count > 60) Recent.RemoveRange(0, 20); long N(string k) => (long)(u.Num(k) ?? 0);
            long fresh = N("input_tokens") + N("cache_creation_input_tokens") + N("output_tokens"), all = fresh + N("cache_read_input_tokens"); if (all <= 0) return;
            var f = Family(msg.Str("model") ?? ""); long h = (long)(t / 3600); if (!Hours.TryGetValue(h, out var by)) Hours[h] = by = []; by[f] = by.GetValueOrDefault(f) + new Tok(all, fresh, Tok.Weigh(f, u));
        }
        /// Forgets the hours that are too old.
        public bool Trim(double now) { var old = Hours.Keys.Where(h => h < (long)((now - Keep) / 3600)).ToList(); old.ForEach(h => Hours.Remove(h)); return old.Count > 0; }
    }
    public sealed class Totals {
        /// This weekly window per account.
        public Dictionary<string, Tok> Week { get; } = [];
        /// Account, day number, fresh tokens.
        public Dictionary<string, Dictionary<long, long>> Days { get; } = [];
        /// Account, model, fresh tokens of the last 7 days. Clock: the same by hour of the day.
        public Dictionary<string, Dictionary<string, long>> Models { get; } = []; public long[] Clock { get; } = new long[24];
        /// Account, hour number, cost of the last 8 days.
        public Dictionary<string, Dictionary<long, double>> Costs { get; } = [];
    }
    public static long Day(double t, TimeSpan zone) => (long)Math.Floor((t + zone.TotalSeconds) / 86400);
    /// The chat a log belongs to. rel: its path under .claude\projects. What a helper of a chat did counts for that chat.
    public static string Session(string rel) { var p = rel.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries); int i = Array.IndexOf(p, "subagents"); return i > 0 ? p[i - 1] : p.Length == 0 ? "" : p[^1].EndsWith(".jsonl") ? p[^1][..^6] : p[^1]; }
    /// owner: whose chat it is. starts: when each account's week began, in seconds since 1970.
    public static Totals Total(IReadOnlyDictionary<string, Log> files, Func<string, string> owner, IReadOnlyDictionary<string, double> starts, double now, TimeSpan zone) {
        var o = new Totals(); static D In<D>(Dictionary<string, D> d, string k) where D : new() => d.TryGetValue(k, out var v) ? v : d[k] = new();
        foreach (var (rel, f) in files) {
            var a = owner(Session(rel));
            foreach (var (h, by) in f.Hours) {
                double t = h * 3600.0; var sum = by.Values.Aggregate(new Tok(), (x, y) => x + y); if (starts.TryGetValue(a, out var s) && t + 1800 >= s) o.Week[a] = o.Week.GetValueOrDefault(a) + sum;
                var d = In(o.Days, a); d[Day(t, zone)] = d.GetValueOrDefault(Day(t, zone)) + sum.Fresh; if (h >= (long)(now / 3600) - 8 * 24) { var c = In(o.Costs, a); c[h] = c.GetValueOrDefault(h) + sum.Cost; }
                if (t >= now - 7 * 86400) { var m = In(o.Models, a); foreach (var (k, v) in by) m[k] = m.GetValueOrDefault(k) + v.Fresh; o.Clock[(int)((long)((t + zone.TotalSeconds) / 3600) % 24)] += sum.Fresh; }
            }
        }
        return o;
    }

    // MARK: numbers in words

    /// "3h 20m", "5m"
    public static string Span(double s) { long n = (long)s; return n >= 3600 ? $"{n / 3600}h {n % 3600 / 60}m" : $"{Math.Max(1, n / 60)}m"; }
    /// "1:04:09", "4:09"
    public static string Clock(double s) { long n = Math.Max(0, (long)s); return n >= 3600 ? $"{n / 3600}:{n / 60 % 60:00}:{n % 60:00}" : $"{n / 60}:{n % 60:00}"; }
    /// "93.2M"
    public static string Count(long n) { static string F(double x, string s) => x.ToString(x >= 100 ? "0" : x >= 10 ? "0.0" : "0.00", CultureInfo.InvariantCulture) + s; return n >= 1e9 ? F(n / 1e9, "B") : n >= 1e6 ? F(n / 1e6, "M") : n >= 1e3 ? F(n / 1e3, "K") : n.ToString(CultureInfo.InvariantCulture); }
    /// "0.3%", "under 0.1%"
    public static string Share(double p) => p < 0.1 ? "under 0.1%" : p < 10 ? p.ToString("0.0", CultureInfo.InvariantCulture) + "%" : Math.Round(p, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";
}
