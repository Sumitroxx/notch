// ChatMath: what every Claude Code chat on this PC is doing, read out of the files Claude writes. The app reads the files and passes their text in.
//   <home>\.claude\sessions\*.json            the chats that run now
//   <home>\.claude\projects\<folder>\*.jsonl  what was said in them
//   the Claude app's claude-code-sessions\**\local_*.json  their titles and accounts
using System.Text.Json;
namespace Blinkline;

public enum ChatState { Needs, Working, Done, Idle }
public sealed record Chat(string Id, string Title, string Account, ChatState State, double Since) { public string Note { get; init; } = ""; public string Model { get; init; } = ""; public bool Live { get; init; } = true; public string Host { get; init; } = ""; public int Pid { get; init; } public string? Transcript { get; init; } }

/// All times are seconds since 1970.
public static class ChatMath {
    /// A finished chat is only news for this long.
    public const double Fresh = 15 * 60;
    /// Markdown down to one readable line.
    public static string Plain(string s) {
        var t = s.Split('\n').Select(l => l.Bare()).FirstOrDefault(l => l != "" && !l.StartsWith("```") && !l.StartsWith('|')) ?? "";
        return Letters.First(t.Put(@"\[([^\]]*)\]\([^)]*\)", "$1").Put("[*_`#>]+", "").Bare(), 180);
    }

    // MARK: who owns a chat

    /// What the Claude app knows of a chat.
    public sealed record Card(string Id, string Title, string Account, string Model, string Note, double Last, double Seen, string Host);
    /// file: the name without its ending, for when the file doesn't say it.
    public static Card? Owned(string json, string account, string file) {
        var j = Letters.Json(json); return j.Str("cliSessionId") is not { } id ? null : new(id, j.Str("title") ?? "Untitled", account, UsageMath.Family(j.Str("model") ?? ""), j.At("turnWrapUp").Str("description") ?? "", (j.Num("lastActivityAt") ?? 0) / 1000, (j.Num("lastFocusedAt") ?? 0) / 1000, j.Str("sessionId") ?? file);
    }
    /// The same chat can exist in an old and a new profile: the later one counts.
    public static Dictionary<string, Card> Known(IEnumerable<Card> l) { var o = new Dictionary<string, Card>(); foreach (var c in l) if (!o.TryGetValue(c.Id, out var b) || b.Last <= c.Last) o[c.Id] = c; return o; }
    /// The chat that is open in this account's Claude window: the one looked at last.
    public static string? OnScreen(IEnumerable<Card> l, string account) => l.Where(c => c.Account == account).MaxBy(c => c.Seen)?.Id;

    // MARK: events from the Claude Code hook

    public sealed record Mark(bool Needs, double T, string Text);
    /// A chat that needs you or is done, and how many seconds it took. Only worth telling while it isn't old, see Marks.Old.
    public sealed record Told(string Id, bool Needs, double Took);
    /// Remembers what the hooks told. Not for several threads at once.
    public sealed class Marks {
        readonly Dictionary<string, Mark> marks = []; readonly Dictionary<string, double> started = [], early = []; readonly Dictionary<string, string> transcripts = [];
        public Mark? this[string id] => marks.GetValueOrDefault(id); public double? Started(string id) => started.TryGetValue(id, out var t) ? t : null; public string? Transcript(string id) => transcripts.GetValueOrDefault(id);
        /// One line of the file the hook writes.
        public Told? Hear(string line, double now) {
            var o = Letters.Json(line); var d = o.At("d"); if (d.Str("session_id") is not { } id || d.Str("hook_event_name") is not { } ev) return null; var t = o.Num("t") ?? now; if (d.Str("transcript_path") is { } p) transcripts[id] = p;
            switch (ev) {
                case "UserPromptSubmit": marks.Remove(id); started.TryAdd(id, t); return null;
                case "Notification":
                    var m = d.Str("message") ?? ""; if (m.Contains("waiting for your input", StringComparison.OrdinalIgnoreCase)) return null;        // a reminder about something already shown
                    bool told = early.Remove(id, out var e) && t - e < 20;      // already shown when it was asked
                    if (told && d.Str("notification_type") == "permission_prompt") { if (marks.TryGetValue(id, out var k)) marks[id] = k with { Text = m }; return null; }
                    marks[id] = new(true, t, m); return new(id, true, 0);
                case "Stop":
                    double took = started.Remove(id, out var s) ? t - s : 0; marks[id] = new(false, t, Plain(d.Str("last_assistant_message") ?? "")); return new(id, false, took);
                default: return null;
            }
        }
        /// Claude's log shows a question the moment it is asked. Its usual alert only follows about 6 seconds later.
        public Told? Asked(string id, string tool, double now) { if (now - early.GetValueOrDefault(id) < 2) return null; early[id] = now; marks[id] = new(true, now, "Claude needs your permission to use " + (tool.StartsWith("mcp__") ? "a connected app" : tool)); return new(id, true, 0); }
        /// Old news, for example after the PC slept.
        public bool Old(string id, double now) => marks.TryGetValue(id, out var m) && now - m.T > 60;
        public void Drop(string id) => marks.Remove(id);
        public void Tidy(double now) { foreach (var (id, m) in marks.ToList()) if (now - m.T >= (m.Needs ? 12 * 3600 : Fresh)) marks.Remove(id); }
    }

    // MARK: the list

    /// One running chat, from its file in .claude\sessions. wrote: when its log was last written. Nil: no chat. The app checks itself that Pid still runs.
    public static Chat? Live(string json, IReadOnlyDictionary<string, Card> cards, Marks marks, string account, Func<string, double> wrote) {
        var o = Letters.Json(json); if (o.Str("sessionId") is not { } id || o.Num("pid") is not { } pid) return null; var c = cards.GetValueOrDefault(id); var st = o.Str("status") ?? "idle"; var m = marks[id]; var path = marks.Transcript(id);
        var chat = new Chat(id, c?.Title ?? o.Str("name") ?? "Chat", c?.Account ?? account, ChatState.Idle, (o.Num("statusUpdatedAt") ?? 0) / 1000) { Note = c?.Note ?? "", Model = c?.Model ?? "", Host = c?.Host ?? o.Str("hostSessionId") ?? "", Pid = (int)pid, Transcript = path };
        // Once the chat writes again after asking, the question has been answered.
        if (m is { Needs: true } && (path == null ? 0 : wrote(path)) < m.T + 5) return chat with { State = ChatState.Needs, Since = m.T, Note = m.Text };
        if (st == "busy") return chat with { State = ChatState.Working, Since = marks.Started(id) ?? chat.Since, Note = "" };
        if (st == "waiting") return chat with { State = ChatState.Needs, Note = o.Str("waitingFor") ?? "Waiting for you" };
        return m is { Needs: false } && (c?.Seen ?? 0) < m.T + 1 ? chat with { State = ChatState.Done, Since = m.T, Note = m.Text == "" ? chat.Note : m.Text } : chat;
    }
    /// Live only: working, needs you, or just finished. What needs you comes first.
    public static List<Chat> Order(IEnumerable<Chat> l) => [.. l.Where(c => c.State != ChatState.Idle).DistinctBy(c => c.Id).OrderBy(c => c.State).ThenBy(c => c.Live ? 0 : 1).ThenByDescending(c => c.Since)];
    /// The log of a chat. folders: the ones in .claude\projects.
    public static string? Log(IEnumerable<string> folders, string id, Func<string, bool> there) => folders.Select(f => f.TrimEnd('/', '\\') + (f.Contains('\\') ? "\\" : "/") + id + ".jsonl").FirstOrDefault(there);
    /// What a busy chat is doing right now, from the last few kilobytes of its log. The first line may be cut.
    public static string? Activity(string tail) {
        foreach (var l in tail.Parts('\n').AsEnumerable().Reverse()) {
            if (Letters.Json(l) is not { } j || j.Str("type") != "assistant" || j.At("message").At("content") is not { ValueKind: JsonValueKind.Array } c || c.GetArrayLength() == 0) continue; var b = c[c.GetArrayLength() - 1];
            if (b.Str("type") != "tool_use" || b.Str("name") is not { } name) return b.Str("type") == "text" ? "Writing" : "Thinking";
            var i = b.At("input"); var f = i.Str("file_path") ?? ""; var file = f[(f.LastIndexOfAny(['/', '\\']) + 1)..];
            return name switch {
                "Bash" or "PowerShell" => i.Str("description") ?? "Running a command", "Read" => "Reading " + file, "Edit" or "Write" or "NotebookEdit" => "Editing " + file, "Grep" or "Glob" => "Searching files", "WebSearch" or "WebFetch" => "Searching the web",
                "Agent" or "Task" => "Working with a helper: " + (i.Str("description") ?? ""), _ => "Using " + name.Split("__")[^1].Replace('_', ' ')
            };
        }
        return null;
    }

    // MARK: the Claude app's own log

    /// A click on a notification may open the wrong copy of Claude. Then its log says that the session wasn't found.
    /// Returns a chat id when a chat was just opened somewhere that doesn't have it. Fires once per click.
    public static string? Step(string line, ref (string Id, double T)? focus, double now) {
        if (line.Find("local_[0-9a-fA-F-]{36}")?.Value is not { } id) return null; if (line.Contains("setFocusedSession: sessionId=")) { focus = (id, now); return null; }
        if (!line.Contains("not found after session load") || focus is not { } f || f.Id != id || now - f.T >= 5) return null; focus = null; return id;
    }
    /// The chat and the tool, when Claude has just asked for permission.
    public static (string Host, string Tool)? Ask(string line) {
        if (!line.Contains("Emitted tool permission request") || line.Find("local_[0-9a-fA-F-]{36}")?.Value is not { } id) return null; int a = line.IndexOf(" for ", StringComparison.Ordinal), b = line.IndexOf(" in session ", StringComparison.Ordinal); return a < 0 || b <= a + 5 ? null : (id, line[(a + 5)..b]);
    }
}
