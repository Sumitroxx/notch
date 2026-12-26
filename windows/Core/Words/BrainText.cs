// BrainText: reads what Claude writes while it is still writing, and turns its error messages into plain words.
using System.Text; using System.Text.Json; using System.Text.Json.Nodes;
namespace Blinkline;

public static class BrainText {
    /// The refusals you can do something about, in plain words. Nil for everything else. Final: trying again at once can't help.
    public static (string Text, bool Final)? Plain(string t) {
        var l = t.ToLowerInvariant(); bool Any(params string[] x) => x.Any(l.Contains);
        if (Any("/login", "not logged in", "session expired", "session has expired", "auth login")) return ("Claude is signed out on this PC\nOpen Terminal, type claude, then /login", true);
        if (Any("hit your", "limit reached", "out of usage credits", "out of extra usage")) {
            var at = t.Find("resets? (at )?", true) is { } m ? Letters.First(string.Concat(t[(m.Index + m.Length)..].TakeWhile(c => c is not ('\n' or '\r' or '·'))), 40).Bare() : "";
            return ("Your Claude plan limit is used up\n" + (at == "" ? "" : $"Works again: {at}. ") + "Simple commands still work", true);
        }
        return Any("overloaded") ? ("Claude is overloaded right now\nTry again in a moment", false) : null;
    }
    /// The steps that are complete in a plan that is still being written. Works on bytes, so letters of any language are safe.
    public static List<JsonObject> Steps(ReadOnlySpan<byte> d) => Scan(d).Done;
    public static List<JsonObject> Steps(string s) => Steps(Encoding.UTF8.GetBytes(s));
    static JsonObject? Read(ReadOnlySpan<byte> d) { try { return JsonNode.Parse(d, null, new() { AllowDuplicateProperties = false }) as JsonObject; } catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException) { return null; } }
    static (List<JsonObject> Done, int? From, bool InText, bool Skip) Scan(ReadOnlySpan<byte> d) {
        var o = new List<JsonObject>(); int k = d.IndexOf("\"steps\""u8); if (k < 0) return (o, null, false, false); int depth = 0; bool inText = false, skip = false, open = false; int? from = null;
        for (int i = k + 7; i < d.Length; i++) {
            var c = d[i];
            if (inText) { if (skip) skip = false; else if (c == '\\') skip = true; else if (c == '"') inText = false; continue; }
            switch (c) {
                case (byte)'"': if (!open) return ([], null, false, false); inText = true; break;
                case (byte)'[': if (open) depth++; else open = true; break;
                case (byte)'{': if (depth == 0) from = i; depth++; break;
                case (byte)'}' or (byte)']':
                    if (depth == 0) return (o, null, false, false); depth--;
                    if (c == '}' && depth == 0 && from is { } f) { if (Read(d[f..(i + 1)]) is not { } x) return (o, null, false, false); o.Add(x); from = null; }
                    break;
            }
        }
        return (o, from, inText, skip);
    }
    /// The text of a type step that is still being written, as far as it has come.
    public static (int At, JsonObject Step, string Text)? Typing(ReadOnlySpan<byte> d) {
        var s = Scan(d); if (!s.InText || s.From is not { } f) return null; var b = d[f..]; if (s.Skip) b = b[..^1];
        int n = b.Length; while (n > 0 && b.Length - n < 3 && (b[n - 1] & 0xC0) == 0x80) n--; if (n > 0 && b[n - 1] >= 0xC0) { int need = b[n - 1] >= 0xF0 ? 4 : b[n - 1] >= 0xE0 ? 3 : 2; if (b.Length - (n - 1) < need) b = b[..(n - 1)]; }                 // half a letter
        var t = Encoding.UTF8.GetString(b); if (!t.Has("\"do\"\\s*:\\s*\"type\"") || t.Find("\"text\"\\s*:\\s*\"") is not { } k || t[(k.Index + k.Length)..].Replace("\\\\", "").Replace("\\\"", "").Contains('"')) return null;
        t = t.Put(@"(?<!\\)((?:\\\\)*)\\u[0-9a-fA-F]{0,3}$", "$1");
        try { return Read(Encoding.UTF8.GetBytes(t + "\"}")) is { } o && o["text"]?.GetValue<string>() is { Length: > 0 } x ? (s.Done.Count, o, x) : null; } catch (InvalidOperationException) { return null; }
    }
    public static (int At, JsonObject Step, string Text)? Typing(string s) => Typing(Encoding.UTF8.GetBytes(s));
}
