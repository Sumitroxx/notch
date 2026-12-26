// Like: patterns and text lengths that work as on the Mac, so the rules in this folder could be taken over word for word.
// In .NET the vowel signs of Hindi are no part of a word, so \b would lie in the middle of one, and a length counts halves of letters. Here a word is a word and a letter a letter.
using System.Collections.Concurrent; using System.Globalization; using System.Text; using System.Text.RegularExpressions;
namespace Blinkline;

static class Like {
    const string W = @"\w\p{M}\u200c\u200d";
    static readonly ConcurrentDictionary<(string, bool), Regex> made = new();
    /// Building them takes far longer than using them, so each is built once.
    public static Regex Of(string p, bool any = false) => made.GetOrAdd((p, any), k => new Regex(Words(k.Item1), (k.Item2 ? RegexOptions.IgnoreCase : 0) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));
    static string Words(string p) {
        var b = new StringBuilder(); bool set = false;
        for (int i = 0; i < p.Length; i++) {
            char c = p[i]; if (c != '\\' || i + 1 == p.Length) { if (c == '[' && !set) set = true; else if (c == ']') set = false; b.Append(c); continue; }
            char n = p[++i]; b.Append(n switch { 'b' when !set => $"(?:(?<=[{W}])(?![{W}])|(?<![{W}])(?=[{W}]))", 'w' => set ? W : $"[{W}]", 'W' when !set => $"[^{W}]", _ => "\\" + n });
        }
        return b.ToString();
    }
    /// A pattern that takes too long counts as found, as in Rx.
    public static bool Hit(string p, string s, bool any = true) { try { return Of(p, any).IsMatch(s); } catch (RegexMatchTimeoutException) { return true; } }
    /// The same, with small and capital letters apart.
    public static bool Case(string p, string s) => Hit(p, s, false);
    public static string Swap(string s, string p, string with, bool any = false) => Of(p, any).Replace(s, with);
    public static string? First(string s, string p, bool any = false) { var m = Of(p, any).Match(s); return m.Success ? m.Value : null; }

    /// Letters as you see them.
    public static int Len(this string s) => new StringInfo(s).LengthInTextElements;
    public static string Cut(this string s, int n) { if (s.Length <= n) return s; int i = 0; while (n-- > 0 && i < s.Length) i += StringInfo.GetNextTextElementLength(s, i); return s[..i]; }
    public static string[] Parts(this string s, params char[] by) => s.Split(by, StringSplitOptions.RemoveEmptyEntries);
    /// One line with single spaces.
    public static string Flat(this string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    public static bool Starts(this string s, string p) => s.StartsWith(p, StringComparison.Ordinal);
    public static bool Closes(this string s, string p) => s.EndsWith(p, StringComparison.Ordinal);
    /// "9 may" with AM and PM as they were.
    public static string Low(this string s) => s.ToLowerInvariant().Replace(" am", " AM").Replace(" pm", " PM");
}
