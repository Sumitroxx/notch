// Letters: words and patterns the way the Mac version sees them, also in Hindi.
// .NET doesn't count Devanagari vowel signs as part of a word, so "\b" would land in the middle of one. Here \b and \w know them.
using System.Collections.Concurrent; using System.Globalization; using System.Text; using System.Text.Json; using System.Text.RegularExpressions;
namespace Blinkline;

static class Letters {
    static readonly ConcurrentDictionary<string, string> known = new();
    const string edge = @"(?:(?<=[\w\p{M}])(?![\w\p{M}])|(?<![\w\p{M}])(?=[\w\p{M}]))";
    /// The same pattern, with word edges that fit every language.
    static string Fit(string p) => known.GetOrAdd(p, p => {
        var b = new StringBuilder(); bool inside = false;
        for (int i = 0; i < p.Length; i++) {
            char c = p[i];
            if (c == '\\' && i + 1 < p.Length) { char n = p[++i]; b.Append(n == 'b' && !inside ? edge : n == 'w' ? inside ? @"\w\p{M}" : @"[\w\p{M}]" : "\\" + n); continue; }
            if (c == '[') inside = true; else if (c == ']') inside = false; b.Append(c);
        }
        return b.ToString();
    });
    public static Regex Of(string p, bool anyCase = false) => Rx.Of(Fit(p), anyCase);
    /// slow: what counts when the pattern takes too long. For a safety rule that is true.
    public static bool Has(this string s, string p, bool anyCase = false, bool slow = false) { try { return Of(p, anyCase).IsMatch(s); } catch (RegexMatchTimeoutException) { return slow; } }
    public static string Put(this string s, string p, string with, bool anyCase = false) { try { return Of(p, anyCase).Replace(s, with); } catch (RegexMatchTimeoutException) { return s; } }
    public static Match? Find(this string s, string p, bool anyCase = false) { try { var m = Of(p, anyCase).Match(s); return m.Success ? m : null; } catch (RegexMatchTimeoutException) { return null; } }
    /// The groups when the whole text fits, whatever its case. A group that wasn't used is "".
    public static string[]? Full(string p, string s) => Find(s, "^(?:" + p + ")$", true) is { } m ? [.. m.Groups.Cast<Group>().Select(g => g.Value)] : null;

    public static bool Mark(char c) => char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    public static bool Part(char c) => char.IsLetter(c) || char.IsNumber(c) || Mark(c);
    /// The pieces between everything that is no letter, number or mark. also: signs that count as a letter here.
    public static List<string> Cut(string s, string also = "") {
        var o = new List<string>(); int from = -1;
        for (int i = 0; i <= s.Length; i++) { bool y = i < s.Length && (Part(s[i]) || also.Contains(s[i]) || char.IsHighSurrogate(s[i]) && i + 1 < s.Length && Rune.IsLetterOrDigit(new Rune(s[i], s[i + 1])) || char.IsLowSurrogate(s[i]) && i > 0 && Rune.TryCreate(s[i - 1], s[i], out var r) && Rune.IsLetterOrDigit(r)); if (y && from < 0) from = i; else if (!y && from >= 0) { o.Add(s[from..i]); from = -1; } }
        return o;
    }
    /// Letters as you see them: a Hindi letter with its vowel sign is one.
    public static string[] Seen(string s) { if (Ascii(s)) return [.. s.Select(c => c.ToString())]; var l = new List<string>(); var e = StringInfo.GetTextElementEnumerator(s); while (e.MoveNext()) { var x = e.GetTextElement(); if (l.Count > 0 && joins.Contains(l[^1][^1]) && char.IsLetter(x[0]) && x[0] >= 0x900) l[^1] += x; else l.Add(x); } return [.. l]; }
    /// The sign that ties two Hindi letters together, as in क्या, and its sisters in other Indian scripts.
    const string joins = "\u094d\u09cd\u0acd\u0b4d\u0c4d\u0d4d";
    static bool Ascii(string s) { foreach (var c in s) if (c > 126 || c < 32) return false; return true; }
    public static int Count(string s) => Ascii(s) ? s.Length : Seen(s).Length;
    /// The first letters, never half of one.
    public static string First(this string s, int n) { if (s.Length <= n) return s; var l = Seen(s); return l.Length <= n ? s : string.Concat(l.Take(n)); }
    public static bool Begins(this string s, string p) => s.StartsWith(p, StringComparison.Ordinal) && (s.Length == p.Length || p.Length == 0 || !Mark(s[p.Length]));
    /// Small letters without accents. Written out, because .NET doesn't take letters apart when it runs without language data.
    public static string Fold(string s) {
        if (Ascii(s)) return s.ToLowerInvariant(); var b = new StringBuilder(s.Length);
        foreach (var c in s.ToLowerInvariant()) { if (c < 128) b.Append(c); else if (c >= 0x300 && c < 0x370) continue; else if (c is >= '\u0958' and <= '\u095f') b.Append("कखगजडढफय"[c - 0x958]).Append('\u093c'); else { int i = accents.IndexOf(c); b.Append(i < 0 ? c.ToString() : bare[i].ToString()); } }
        return b.ToString();
    }
    const string accents = "àáâãäåāăąǎçćĉċčďèéêëēĕėęěĝğġģĥìíîïĩīĭįǐĵķĺļľñńņňòóôõöōŏőǒơŕŗřśŝşšșţťțùúûüũūŭůűųǔưŵýÿŷźżžйёїάέήίόύώϊϋ";
    const string bare = "aaaaaaaaaacccccdeeeeeeeeegggghiiiiiiiiijklllnnnnoooooooooorrrssssstttuuuuuuuuuuuuwyyyzzzиеіαεηιουωιυ";
    static bool Blank(char c) => char.IsWhiteSpace(c) && c is not ('\n' or '\r' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029');
    /// Without spaces at the ends. Line breaks stay.
    public static string Bare(this string s) { int a = 0, z = s.Length; while (a < z && Blank(s[a])) a++; while (z > a && Blank(s[z - 1])) z--; return s[a..z]; }
    public static string Capital(string s) => string.Join(" ", s.Split(' ').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant()));
    public static string[] Parts(this string s, char by = ' ') => s.Split(by, StringSplitOptions.RemoveEmptyEntries);

    // Reading JSON without falling over what is missing.
    public static JsonElement? Json(string s) { try { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); } catch (JsonException) { return null; } }
    public static JsonElement? At(this JsonElement? j, string k) => j is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(k, out var v) ? v : null;
    public static JsonElement? At(this JsonElement j, string k) => ((JsonElement?)j).At(k);
    public static string? Str(this JsonElement? j, string k) { try { return j.At(k) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null; } catch (InvalidOperationException) { return null; } }
    public static string? Str(this JsonElement j, string k) => ((JsonElement?)j).Str(k);
    public static double? Num(this JsonElement? j, string k) => j.At(k) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    public static double? Num(this JsonElement j, string k) => ((JsonElement?)j).Num(k);
    public static IEnumerable<JsonElement> List(this JsonElement? j) => j is { ValueKind: JsonValueKind.Array } a ? a.EnumerateArray() : [];
}
