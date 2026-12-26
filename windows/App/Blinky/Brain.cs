// Brain: one Claude process that stays open during a conversation. It runs the user's own Claude Code, with only the helper's tools.
using System.IO; using System.Diagnostics; using System.Text; using System.Text.Json; using System.Text.Json.Nodes;
namespace Blinkline;

public sealed class Brain(string rules, JsonArray tools, Func<string, JsonObject, Task<JsonArray>> tool, Action<string> words, Action<string> note) {
    Process? proc; string model = ""; readonly SemaphoreSlim pen = new(1, 1); TaskCompletionSource<(string, bool)>? done; int skip, turn, mine; long sign, sent; double spent; string text = ""; DateTime shown;
    public bool Running => proc is { HasExited: false }; public bool Blank { get; private set; } = true; public bool Tired { get; private set; } public int Count { get; private set; }
    public Action<double, double, double>? Used; public Action<JsonObject>? Limits;          // input tokens, output tokens and cost of a request
    /// The steps that are complete so far in a plan that is still being written, so the first one needn't wait for the last.
    public Action<List<JsonObject>>? Part; readonly MemoryStream plan = new(); bool first; int block = -1, given; double began, stepped; long letters;
    /// Where the time went, for the log. Only numbers.
    void Timed() { if (began <= 0) return; note($"Claude began after {began:0.0} s" + (stepped > 0 ? $", first step after {stepped:0.0} s" : "") + $", now {Since:0.0} s, asked with {letters} letters"); began = -1; } double Since => (Environment.TickCount64 - sent) / 1000.0;
    /// How long nothing may come back before it gives up.
    public static double Most = 45;
    /// npm puts a small script in front of the program, and a script can't be given long texts safely. So the program behind it is used.
    public static (string exe, string[] first)? Program(string? p) {
        if (p == null || !File.Exists(p)) return null; if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Rx.Hit(@"\.(cmd|bat|ps1)$", p)) return (p, []); var d = Path.Combine(Path.GetDirectoryName(p)!, "node_modules", "@anthropic-ai", "claude-code");
        foreach (var e in new[] { Path.Combine(d, "bin", "claude.exe"), Path.Combine(d, "claude.exe") }) if (File.Exists(e)) return (e, []); var js = Path.Combine(d, "cli.js"); return File.Exists(js) ? ("node.exe", [js]) : null;
    }
    public bool Warm(string m) { if (!Running || model != m) Open(m); return Running; }
    void Open(string m) {
        Close(); if (Program(Paths.Claude) is not { } c) return; model = m; var sheet = Path.Combine(Path.GetTempPath(), "blinkline-" + Guid.NewGuid().ToString("N"));
        try {
            // The rules hold your name and wishes. They go by a file that is gone once Claude has read it, not on the command line where every program could see them.
            File.WriteAllText(sheet, rules, new UTF8Encoding(false)); var i = new ProcessStartInfo(c.exe) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetTempPath() };
            // Only the helper's own tools, none of your settings, files or connected services, and nothing is kept afterwards.
            foreach (var a in (string[])[.. c.first, "-p", "--model", m, "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--include-partial-messages", "--effort", "low", "--strict-mcp-config", "--mcp-config", """{"mcpServers":{"pc":{"type":"sdk","name":"pc"}}}""", "--tools", "WebSearch",
                "--allowedTools", string.Join(",", tools.Select(t => "mcp__pc__" + (string)t!["name"]!).Append("WebSearch")), "--system-prompt-file", sheet, "--setting-sources", "", "--no-session-persistence"]) i.ArgumentList.Add(a);
            i.Environment["MAX_MCP_OUTPUT_TOKENS"] = "120000"; i.Environment["USAGECARD_SKIP"] = "1"; var p = Process.Start(i)!; proc = p; Blank = true; Tired = false; Count = 0; spent = 0; skip = 0; mine = 0; p.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } s) last = s; }; p.BeginErrorReadLine();
            _ = Task.Run(async () => { try { while (await p.StandardOutput.ReadLineAsync() is { } l) { if (sheet != null) { try { File.Delete(sheet); } catch { } sheet = null!; } if (proc != p) return; Interlocked.Exchange(ref sign, Environment.TickCount64); try { if (JsonNode.Parse(l) is JsonObject o) Take(o); } catch (JsonException) { } } } catch { } finally { if (sheet != null) try { File.Delete(sheet); } catch { } if (proc == p) { proc = null; End(last.Length > 0 ? last.Pre(200) : "Claude stopped unexpectedly. Try again.", false); } } });
            Send(new() { ["type"] = "control_request", ["request_id"] = "hello", ["request"] = new JsonObject { ["subtype"] = "initialize", ["hooks"] = null } });
        } catch (Exception e) { note("Claude didn't start: " + e.Message); proc = null; try { File.Delete(sheet); } catch { } }
    }
    string last = "";
    public void Close() { var p = proc; proc = null; End("", false); if (p != null) Task.Run(() => { try { p.StandardInput.Close(); if (!p.WaitForExit(1500)) p.Kill(true); } catch { } p.Dispose(); }); }
    void End(string t, bool ok) { var d = Interlocked.Exchange(ref done, null); d?.TrySetResult((t, ok)); }
    async void Send(JsonObject o) { if (proc is not { } p) return; await pen.WaitAsync(); try { await p.StandardInput.WriteAsync(o.ToJsonString() + "\n"); await p.StandardInput.FlushAsync(); } catch { } finally { pen.Release(); } }
    /// Asks and waits for the whole answer. Empty and false when it was interrupted.
    public async Task<(string text, bool ok)> Ask(string t, byte[]? picture, string m) {
        if (done != null) Interrupt(); if (!Warm(m)) return (Paths.Claude == null ? "Claude Code isn't installed\nOpen Settings, it shows how" : "I can't start Claude on this PC.", false); var d = new TaskCompletionSource<(string, bool)>(TaskCreationOptions.RunContinuationsAsynchronously); done = d; Blank = false; turn++; last = "";
        var c = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = t } }; if (picture != null) c.Add(new JsonObject { ["type"] = "image", ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(picture) } });
        sent = sign = Environment.TickCount64; began = stepped = 0; letters = t.Length; Send(new() { ["type"] = "user", ["message"] = new JsonObject { ["role"] = "user", ["content"] = c } }); _ = Guard(d); return await d.Task;
    }
    async Task Guard(TaskCompletionSource<(string, bool)> d) { while (done == d) { await Task.Delay(500); if (mine > 0) { sign = Environment.TickCount64; continue; } if (done == d && Environment.TickCount64 - Interlocked.Read(ref sign) > Most * 1000) { note("gave up: Claude gave no sign"); End("Claude isn't answering\nTry again in a moment", false); Close(); } } }          // while a tool works it is the helper's turn
    /// Stops the current thought but keeps the conversation, so the next words can build on it.
    public void Interrupt() { if (done == null || !Running) return; skip++; var p = proc; int at = turn; End("", false); Send(new() { ["type"] = "control_request", ["request_id"] = "cut" + at, ["request"] = new JsonObject { ["subtype"] = "interrupt" } }); _ = Task.Run(async () => { await Task.Delay(4000); if (proc == p && skip > 0 && done == null) Close(); }); }
    void Take(JsonObject o) {
        switch ((string?)o["type"]) {
            case "stream_event":
                if (skip > 0 || o["event"] is not JsonObject e) return;
                if ((string?)e["type"] == "message_start") { text = ""; first = true; block = -1; if (began == 0) began = Math.Max(.01, Since); if (e["message"]?["usage"] is JsonObject u && new[] { "input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens" }.Sum(k => (double?)u[k] ?? 0) > 90000) Tired = true; }
                // Only the first action of an answer may begin early: what stands before it has to be done first.
                else if ((string?)e["type"] == "content_block_start") { if ((string?)e["content_block"]?["type"] == "tool_use") { block = first && (string?)e["content_block"]?["name"] == "mcp__pc__do" ? (int?)e["index"] ?? -1 : -1; first = false; plan.SetLength(0); given = 0; } }
                else if ((string?)e["delta"]?["partial_json"] is { } j) { if (block < 0 || (int?)e["index"] != block) return; plan.Write(Encoding.UTF8.GetBytes(j)); if (j.Contains('}') && BrainText.Steps(plan.GetBuffer().AsSpan(0, (int)plan.Length)) is var l && l.Count > given) { given = l.Count; if (stepped == 0) stepped = Since; Part?.Invoke(l); } }
                else if ((string?)e["delta"]?["text"] is { } w) { text += w; if (DateTime.Now - shown > TimeSpan.FromMilliseconds(60)) { shown = DateTime.Now; words(text); } } break;
            case "rate_limit_event": if (o["rate_limit_info"] is JsonObject r) Limits?.Invoke(r); break;
            case "control_request": Request(o); break;
            case "result":
                if (o["usage"] is JsonObject v) { var t = (double?)o["total_cost_usd"] ?? spent; Used?.Invoke((double?)v["input_tokens"] ?? 0, (double?)v["output_tokens"] ?? 0, t - spent); spent = Math.Max(spent, t); }
                if (skip > 0) { skip--; return; } Timed(); var ok = (string?)o["subtype"] == "success" && (bool?)o["is_error"] != true; if (++Count > 24) Tired = true; End((string?)o["result"] ?? (ok ? "Done." : "Claude couldn't finish that."), ok); break;
        }
    }
    async void Request(JsonObject o) {
        if ((string?)o["request_id"] is not { } id || o["request"] is not JsonObject r) return; void Answer(JsonObject x) => Send(new() { ["type"] = "control_response", ["response"] = new JsonObject { ["subtype"] = "success", ["request_id"] = id, ["response"] = x } });
        if ((string?)r["subtype"] != "mcp_message" || r["message"] is not JsonObject m) { Answer(new() { ["behavior"] = "deny", ["message"] = "Not available" }); return; }
        void Rpc(JsonObject x) { var j = new JsonObject { ["jsonrpc"] = "2.0", ["result"] = x }; if (m["id"] is { } i) j["id"] = i.DeepClone(); Answer(new() { ["mcp_response"] = j }); }
        switch ((string?)m["method"]) {
            case "initialize": Rpc(new() { ["protocolVersion"] = (string?)m["params"]?["protocolVersion"] ?? "2024-11-05", ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = "pc", ["version"] = "1" } }); break;
            case "tools/list": Rpc(new() { ["tools"] = tools.DeepClone() }); break;
            case "tools/call":
                if (skip > 0 || done == null) { Rpc(new() { ["content"] = Say("Stopped by the user."), ["isError"] = true }); break; } Timed(); var p = proc; Interlocked.Increment(ref mine); JsonArray a;
                try { a = await tool((string?)m["params"]?["name"] ?? "", m["params"]?["arguments"] as JsonObject ?? []); } catch (Exception e) { note("a step broke: " + e.GetType().Name + " " + e.Message); a = Say("That step broke inside the app, so it may not have happened. Look before you go on."); }
                if (proc == p) { Interlocked.Decrement(ref mine); Interlocked.Exchange(ref sign, Environment.TickCount64); Rpc(new() { ["content"] = a }); } break;
            default: Rpc([]); break;
        }
    }
    public static JsonArray Say(string t) => [new JsonObject { ["type"] = "text", ["text"] = t }];
}
