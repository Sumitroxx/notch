// Sure: small helpers for the rules in this folder. The patterns are the ones of the Mac version, see Like.
using System.Globalization; using System.Text; using System.Text.RegularExpressions;
namespace Blinkline;

static class Sure {
    /// For a pattern that allows something. If it takes too long it counts as not found, so it is asked. For one that forbids, use Like.Hit.
    public static bool Hit(string p, string s) { try { return Like.Of(p, true).IsMatch(s); } catch (RegexMatchTimeoutException) { return false; } }
    /// The words in small letters: letters, their marks and every kind of number.
    public static string[] Words(string s) {
        var b = new StringBuilder(); foreach (var r in s.ToLowerInvariant().EnumerateRunes()) if (Is(r)) b.Append(r.ToString()); else b.Append(' ');
        return b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
    public static bool Is(Rune r) => Rune.GetUnicodeCategory(r) is var c && (c <= UnicodeCategory.OtherLetter || c is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber);
    /// The name of a file without its folders. Both kinds of slashes separate them.
    public static string Last(string f) => f[(f.LastIndexOfAny(['/', '\\']) + 1)..];
    /// What stands behind the last dot, in small letters. Windows leaves out dots and spaces at the end, so "tool.exe. " is a program too.
    public static string End(string f) { var n = Last(f).TrimEnd('.', ' '); int i = n.LastIndexOf('.'); return i > 0 ? n[(i + 1)..].ToLowerInvariant() : ""; }
    public static string Stem(string f) { var n = Last(f).TrimEnd('.', ' '); int i = n.LastIndexOf('.'); return i > 0 ? n[..i] : n; }
    /// The name of a program as Windows has it: "C:\…\Code.exe" is code.
    public static string Proc(string b) { var n = Last(b.Trim()).ToLowerInvariant(); return n.EndsWith(".exe", StringComparison.Ordinal) ? n[..^4] : n; }
    /// An address, or null when it isn't clear where it leads. The address bar leaves out "https://", so it is put back here.
    public static Uri? Web(string url) {
        var u = url.Trim(); if (u == "" || u.Any(c => c <= ' ' || c == '\\')) return null; if (!u.Contains("://")) { if (!Regex.IsMatch(u, @"^[^/?#:]+\.[^/?#:]+(:\d+)?([/?#]|$)")) return null; u = "https://" + u; }
        return Uri.TryCreate(u, UriKind.Absolute, out var x) ? x : null;
    }
}
