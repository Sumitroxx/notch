// ClaudeData: the Claude Code chats on this PC, the plan limits and the tokens. Pages only see the interface, so the reading can be swapped.
using System.Diagnostics; using System.Globalization; using System.IO; using System.Text; using System.Text.Json; using System.Text.Json.Nodes; using System.Text.RegularExpressions; using System.Threading;
namespace Blinkline;

public interface IClaudeSource {
    /// The chats that matter now first, then the latest ones. Calm when there are none.
    Task<IReadOnlyList<ClaudeData.Row>> Chats();
    Task<ClaudeData.Tokens> Count();
    /// What was known last, at once.
    ClaudeData.Plan Plan { get; }
    /// Asks Claude's own /usage command, which costs nothing. "now" means you pressed the button.
    Task<ClaudeData.Plan> Ask(bool now);
}
public static class ClaudeData {
    public enum State { Needs, Working, Done, Idle }
    public sealed record Row(string Id, string Title, State State, DateTime Since, string Note, string Model, string Folder, int Pid);
    public sealed record Limit(double Percent, DateTime? Reset, TimeSpan Window) {
        /// The reset has passed since these numbers were read, so the real value is close to zero.
        public bool Lapsed => Reset is { } r && r <= DateTime.Now; public double Now => Lapsed ? 0 : Percent;
        public double? Elapsed => Reset is { } r && !Lapsed ? Math.Clamp(1 - (r - DateTime.Now) / Window, 0, 1) : null;
        /// Where this lands at the reset if use goes on at the same average speed.
        public double? Heading => Elapsed is { } e and > 0.04 && Percent > 0 ? Percent / e : null;
        /// How long until it runs out at this speed, only if that is before the reset.
        public TimeSpan? RunsOut { get { if (Reset is not { } r || Percent <= 0 || Lapsed) return null; if (Percent >= 100) return TimeSpan.Zero; var gone = Math.Max(300, (DateTime.Now - (r - Window)).TotalSeconds); var left = TimeSpan.FromSeconds((100 - Percent) / (Percent / gone)); return DateTime.Now + left < r ? left : null; } }
    }
    public sealed record Plan(Limit? Five, Limit? Week, DateTime? Updated, string? Problem, IReadOnlyList<(DateTime at, double five, double week)> Line) { public static readonly Plan None = new(null, null, null, null, []); }
    /// New tokens per day, and per model over the last seven days.
    public sealed record Tokens(IReadOnlyDictionary<DateOnly, long> Days, IReadOnlyDictionary<string, long> Models);
    public static IClaudeSource Source { get; set; } = new ClaudeFiles();
    /// Claude Code has been used on this PC.
    public static bool Seen { get { try { return Directory.Exists(ClaudeFiles.Projects); } catch { return false; } } }
}

/// Reads Claude Code's own files. It never opens a sign-in.
public sealed class ClaudeFiles : IClaudeSource {
    static readonly string root = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } s ? s : Path.Combine(Paths.Home, ".claude"); public static readonly string Projects = Path.Combine(root, "projects");
    static readonly TimeSpan fresh = TimeSpan.FromMinutes(15);

    // MARK: chats
    readonly Dictionary<string, (DateTime at, long size, Read r)> known = []; readonly Lock gate = new();
    sealed record Read(string Title, string Folder, string Model, ClaudeData.State State, string Note);
    public Task<IReadOnlyList<ClaudeData.Row>> Chats() => Task.Run<IReadOnlyList<ClaudeData.Row>>(() => { lock (gate) try {
        if (!Directory.Exists(Projects)) return []; var live = Live(); var all = new List<ClaudeData.Row>();
        var files = new DirectoryInfo(Projects).EnumerateDirectories().SelectMany(d => { try { return d.EnumerateFiles("*.jsonl"); } catch { return []; } }).Where(f => !f.Name.StartsWith("agent-") && f.LastWriteTime > DateTime.Now.AddDays(-7)).OrderByDescending(f => f.LastWriteTime).Take(24).ToList();
        foreach (var f in files) {
            if (!known.TryGetValue(f.FullName, out var k) || k.at != f.LastWriteTimeUtc || k.size != f.Length) { if (Look(f) is not { } r) continue; known[f.FullName] = k = (f.LastWriteTimeUtc, f.Length, r); }
            var id = Path.GetFileNameWithoutExtension(f.Name); var age = DateTime.Now - f.LastWriteTime; var st = k.r.State; var pid = 0; var note = k.r.Note;
            if (live.TryGetValue(id, out var l)) { pid = l.pid; st = l.status switch { "busy" => ClaudeData.State.Working, "waiting" => ClaudeData.State.Needs, _ => st == ClaudeData.State.Working ? ClaudeData.State.Done : st }; }
            // Without a word from Claude itself, a log that stopped growing says that nothing happens any more.
            else if (st == ClaudeData.State.Working && age > TimeSpan.FromMinutes(5) || st == ClaudeData.State.Needs && age > TimeSpan.FromHours(12)) st = ClaudeData.State.Idle;
            if (st == ClaudeData.State.Done && age > fresh) st = ClaudeData.State.Idle;
            all.Add(new(id, l.name is { Length: > 0 } n && k.r.Title.Length == 0 ? n : k.r.Title.Length > 0 ? k.r.Title : "Chat", st, f.LastWriteTime, note, k.r.Model, k.r.Folder, pid));
        }
        foreach (var gone in known.Keys.Except(files.Select(f => f.FullName)).ToList()) known.Remove(gone); return [.. all.OrderBy(r => r.State).ThenByDescending(r => r.Since)];
    } catch { return []; } });
    /// Claude Code notes the state of each running chat in a small file.
    static Dictionary<string, (string status, int pid, string name)> Live() {
        var r = new Dictionary<string, (string, int, string)>(); var d = Path.Combine(root, "sessions"); if (!Directory.Exists(d)) return r;
        foreach (var f in Directory.EnumerateFiles(d, "*.json")) try { if (JsonNode.Parse(File.ReadAllText(f)) is JsonObject o && Str(o["sessionId"]) is { Length: > 0 } id && o["pid"]?.GetValue<int>() is { } pid) { using var p = Process.GetProcessById(pid); r[id] = (Str(o["status"]), pid, Str(o["name"])); } } catch { }
        return r;
    }
    static string Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    static List<JsonObject> Lines(FileStream s, long from, int most, bool whole) {
        s.Seek(from, SeekOrigin.Begin); var b = new byte[most]; int n = s.ReadAtLeast(b, most, false); var l = new List<JsonObject>(); var parts = Encoding.UTF8.GetString(b, 0, n).Split('\n');
        for (int i = whole ? 0 : 1; i < parts.Length; i++) if (parts[i].StartsWith('{')) try { if (JsonNode.Parse(parts[i]) is JsonObject o) l.Add(o); } catch { }
        return l;
    }
    static Read? Look(FileInfo f) { try {
        using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); const int part = 128 * 1024; var head = Lines(s, 0, (int)Math.Min(part, s.Length), true); var tail = s.Length > part ? Lines(s, s.Length - part, part, false) : head;
        string title = "", first = "", folder = "", model = "", note = ""; var st = ClaudeData.State.Idle;
        foreach (var o in head.Concat(tail)) { title = Str(o["customTitle"]) is { Length: > 0 } a ? a : Str(o["aiTitle"]) is { Length: > 0 } b ? b : title.Length == 0 && Str(o["type"]) == "summary" ? Str(o["summary"]) : title; if (folder.Length == 0) folder = Str(o["cwd"]); if (first.Length == 0 && Str(o["type"]) == "user" && o["isMeta"]?.GetValue<bool>() != true && Words(o) is { Length: > 0 } w && !w.StartsWith('<')) first = w; }
        for (int i = tail.Count - 1; i >= 0; i--) {
            var o = tail[i]; var t = Str(o["type"]); if (t is not ("assistant" or "user") || o["isSidechain"]?.GetValue<bool>() == true || o["isMeta"]?.GetValue<bool>() == true) continue;
            if (t == "user") { var w = Words(o); st = w.StartsWith("[Request interrupted") ? ClaudeData.State.Idle : ClaudeData.State.Working; note = st == ClaudeData.State.Idle ? "Stopped" : "Thinking"; break; }
            var last = o["message"]?["content"] is JsonArray { Count: > 0 } c ? c[^1] : null; if (Str(last?["type"]) == "tool_use") { var name = Str(last!["name"]); st = name is "AskUserQuestion" or "ExitPlanMode" ? ClaudeData.State.Needs : ClaudeData.State.Working; note = Doing(name, last["input"]); }
            else if (Str(o["message"]?["stop_reason"]) is "end_turn" or "stop_sequence") { st = ClaudeData.State.Done; note = Plain(Str(last?["text"])); } else { st = ClaudeData.State.Working; note = Str(last?["type"]) == "text" ? "Writing" : "Thinking"; } break;
        }
        for (int i = tail.Count - 1; i >= 0 && model.Length == 0; i--) if (Str(tail[i]["message"]?["model"]) is { Length: > 0 } m && m[0] != '<') model = Family(m);
        return title.Length + first.Length == 0 && st == ClaudeData.State.Idle ? null : new(Plain(title.Length > 0 ? title : first), folder, model, st, note);
    } catch { return null; } }
    static string Words(JsonObject o) => o["message"]?["content"] switch { JsonValue v => Str(v), JsonArray a => a.Select(x => Str(x?["type"]) == "text" ? Str(x!["text"]) : "").FirstOrDefault(x => x.Length > 0) ?? "", _ => "" };
    static string Doing(string name, JsonNode? i) {
        var f = Str(i?["file_path"]).Split('/', '\\')[^1]; return name switch { "Bash" or "PowerShell" => Str(i?["description"]) is { Length: > 0 } d ? d : "Running a command", "Read" => "Reading " + f, "Edit" or "Write" or "NotebookEdit" => "Editing " + f, "Grep" or "Glob" => "Searching files", "WebSearch" or "WebFetch" => "Searching the web", "Agent" or "Task" => "Working with a helper", "AskUserQuestion" => Str(i?["questions"]?[0]?["question"]) is { Length: > 0 } q ? Plain(q) : "Has a question for you", "ExitPlanMode" => "Its plan is ready for you", _ => "Using " + name.Split("__")[^1].Replace('_', ' ') };
    }
    /// Markdown down to one readable line, without keys or codes.
    internal static string Plain(string s) { var t = s.Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0 && !x.StartsWith("```") && !x.StartsWith('|')) ?? ""; t = Regex.Replace(t, @"\[([^\]]*)\]\([^)]*\)", "$1"); return Secret.Hide(Regex.Replace(t, @"[*_`#>]+", "").Trim().Pre(180)); }
    /// "claude-opus-5-6" becomes "Opus 5.6".
    internal static string Family(string m) { var p = m.Replace("claude-", "").Split('[')[0].Split('-').ToList(); if (p.Count > 1 && p[^1].Length >= 8 && p[^1].All(char.IsAsciiDigit)) p.RemoveAt(p.Count - 1); return p[0].Length == 0 || !char.IsLetter(p[0][0]) ? "Other" : char.ToUpperInvariant(p[0][0]) + p[0][1..] + (p.Count > 1 ? " " + string.Join(".", p.Skip(1)) : ""); }

    // MARK: tokens. Only what was added to a log since last time is read.
    sealed class Mark { public long Offset { get; set; } public Dictionary<string, Dictionary<string, long>> Days { get; set; } = []; public List<string> Recent { get; set; } = []; }
    static readonly string cache = Path.Combine(Paths.Share, "tokens.json"); Dictionary<string, Mark>? marks; readonly Lock counting = new();
    public Task<ClaudeData.Tokens> Count() => Task.Run(() => { lock (counting) {
        var days = new Dictionary<DateOnly, long>(); var models = new Dictionary<string, long>(); try {
            if (marks == null) try { marks = JsonSerializer.Deserialize<Dictionary<string, Mark>>(File.ReadAllText(cache)); } catch { } marks ??= []; var changed = false; var alive = new HashSet<string>(); var oldest = DateTime.Now.AddDays(-35);
            if (Directory.Exists(Projects)) foreach (var f in new DirectoryInfo(Projects).EnumerateFiles("*.jsonl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) {
                if (f.LastWriteTime < oldest) continue; var k = Path.GetRelativePath(Projects, f.FullName); alive.Add(k); var m = marks.GetValueOrDefault(k); if (m == null || f.Length < m.Offset) m = marks[k] = new(); if (f.Length > m.Offset) { try { Add(f.FullName, m, oldest); changed = true; } catch (IOException) { } }
            }
            foreach (var k in marks.Keys.Where(k => !alive.Contains(k)).ToList()) { marks.Remove(k); changed = true; } if (changed) Paths.Write(cache, JsonSerializer.Serialize(marks));
            var week = DateOnly.FromDateTime(DateTime.Now.AddDays(-6)); foreach (var m in marks.Values) foreach (var (d, by) in m.Days) if (DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) foreach (var (n, c) in by) { days[day] = days.GetValueOrDefault(day) + c; if (day >= week) models[n] = models.GetValueOrDefault(n) + c; }
        } catch { } return new ClaudeData.Tokens(days, models);
    } });
    static void Add(string path, Mark m, DateTime oldest) {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); s.Seek(m.Offset, SeekOrigin.Begin); var buf = new byte[1 << 20]; var rest = new MemoryStream(); int n;
        while ((n = s.Read(buf)) > 0) { int from = 0; for (int i; (i = Array.IndexOf(buf, (byte)10, from, n - from)) >= 0; from = i + 1) { rest.Write(buf, from, i - from); m.Offset += rest.Length + 1; One(rest.GetBuffer().AsSpan(0, (int)rest.Length), m, oldest); rest.SetLength(0); } rest.Write(buf, from, n - from); }
    }
    static void One(ReadOnlySpan<byte> l, Mark m, DateTime oldest) {
        if (l.IndexOf("\"usage\""u8) < 0) return; try {
            if (JsonNode.Parse(l) is not JsonObject o || o["message"] is not JsonObject g || g["usage"] is not JsonObject u || !DateTimeOffset.TryParse(Str(o["timestamp"]), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) || t.LocalDateTime < oldest) return;
            var id = Str(g["id"]) + "|" + Str(o["requestId"]); if (m.Recent.Contains(id)) return; m.Recent.Add(id); if (m.Recent.Count > 60) m.Recent.RemoveRange(0, 20);          // one reply is logged once per block
            long c(string k) => u[k] is JsonValue v && v.TryGetValue<long>(out var x) ? x : 0; var all = c("input_tokens") + c("cache_creation_input_tokens") + c("output_tokens"); if (all <= 0) return;
            var d = t.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); if (!m.Days.TryGetValue(d, out var by)) by = m.Days[d] = []; var f = Family(Str(g["model"])); by[f] = by.GetValueOrDefault(f) + all;
        } catch (JsonException) { }
    }

    // MARK: plan limits
    static readonly string snap = Path.Combine(Paths.Share, "usage.json"); readonly Lock planning = new(); ClaudeData.Plan? plan; DateTime asked = DateTime.MinValue; int misses; Task<ClaudeData.Plan>? running;
    public ClaudeData.Plan Plan { get { lock (planning) return plan ??= Load(); } }
    public Task<ClaudeData.Plan> Ask(bool now) { lock (planning) {
        if (running is { IsCompleted: false }) return running; plan ??= Load(); if (Paths.Claude is not { } exe) return Task.FromResult(plan);
        // A Claude that gave no numbers three times in a row is asked four times a day, not all the time.
        var wait = now ? TimeSpan.FromSeconds(5) : misses > 2 ? TimeSpan.FromHours(6) : TimeSpan.FromMinutes(10); if (DateTime.Now - asked < wait || !now && plan.Updated is { } u && DateTime.Now - u < wait) return Task.FromResult(plan);
        asked = DateTime.Now; return running = Task.Run(() => Fetch(exe));
    } }
    async Task<ClaudeData.Plan> Fetch(string exe) {
        (ClaudeData.Limit? five, ClaudeData.Limit? week) got = default; try {
            var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() }; foreach (var a in new[] { "-p", "/usage", "--output-format", "stream-json", "--verbose", "--strict-mcp-config", "--no-session-persistence", "--tools", "", "--setting-sources", "" }) i.ArgumentList.Add(a);
            using var p = Process.Start(i)!; p.StandardInput.Close(); _ = p.StandardError.ReadToEndAsync(); using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            try { got = Report(await p.StandardOutput.ReadToEndAsync(stop.Token)); } catch (OperationCanceledException) { try { p.Kill(true); } catch { } }          // a Claude that never ends doesn't block the button
        } catch { }
        lock (planning) {
            var old = plan ?? ClaudeData.Plan.None; if (got.five == null && got.week == null) { misses++; return plan = old with { Problem = "No new numbers from Claude" }; } misses = 0; var now = DateTime.Now;
            // Every point for a day, then one every 20 minutes for eight days.
            var line = new List<(DateTime at, double five, double week)>(); foreach (var x in old.Line) if (x.at > now.AddDays(-1) || x.at > now.AddDays(-8) && (line.Count == 0 || x.at - line[^1].at >= TimeSpan.FromMinutes(20))) line.Add(x); line.Add((now, got.five?.Percent ?? 0, got.week?.Percent ?? 0));
            plan = new(got.five, got.week, now, null, line); Save(plan); return plan;
        }
    }
    /// Reads the limits out of what the command wrote.
    internal static (ClaudeData.Limit?, ClaudeData.Limit?) Report(string text) {
        foreach (var l in text.Split('\n')) { if (!l.Contains("\"usage_report\"")) continue; try {
            if (JsonNode.Parse(l)?["usage_report"]?["rate_limits"]?["limits"] is not JsonArray a) continue; ClaudeData.Limit? five = null, week = null;
            foreach (var x in a) { var k = Str(x?["kind"]); if (k is not ("session" or "weekly_all")) continue; var v = new ClaudeData.Limit(x!["percent"]!.GetValue<double>(), DateTimeOffset.TryParse(Str(x["resets_at"]), CultureInfo.InvariantCulture, DateTimeStyles.None, out var r) ? r.LocalDateTime : null, k == "session" ? TimeSpan.FromHours(5) : TimeSpan.FromDays(7)); if (k == "session") five = v; else week = v; } return (five, week);
        } catch { } } return default;
    }
    // Percentages and times only, nothing that identifies you.
    sealed record Snap(double? Five, DateTime? FiveReset, double? Week, DateTime? WeekReset, DateTime? Updated, List<double[]>? Line);
    static void Save(ClaudeData.Plan p) => Paths.Write(snap, JsonSerializer.Serialize(new Snap(p.Five?.Percent, p.Five?.Reset, p.Week?.Percent, p.Week?.Reset, p.Updated, [.. p.Line.Select(x => new[] { new DateTimeOffset(x.at).ToUnixTimeSeconds(), x.five, x.week })])));
    static ClaudeData.Plan Load() { try { var s = JsonSerializer.Deserialize<Snap>(File.ReadAllText(snap))!; return new(s.Five is { } a ? new(a, s.FiveReset, TimeSpan.FromHours(5)) : null, s.Week is { } b ? new(b, s.WeekReset, TimeSpan.FromDays(7)) : null, s.Updated, null, [.. (s.Line ?? []).Where(x => x.Length == 3).Select(x => (DateTimeOffset.FromUnixTimeSeconds((long)x[0]).LocalDateTime, x[1], x[2]))]); } catch { return ClaudeData.Plan.None; } }
}
