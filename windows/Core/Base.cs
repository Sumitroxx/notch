// Base: small helpers that every part uses, and the one place that decides what stays on the PC when text goes to Claude.
// Only text and numbers, no screen: all of Core also builds and runs on Linux, and the checks run there.
using System.Collections.Concurrent; using System.Globalization; using System.Text; using System.Text.RegularExpressions;
namespace Blinkline;

/// Patterns as the Mac version writes them. They ignore case unless told otherwise.
public static class Rx {
    static readonly ConcurrentDictionary<(string, bool), Regex> made = new();
    public static Regex Of(string p, bool anyCase = true) => made.GetOrAdd((p, anyCase), k => new Regex(k.Item1, (k.Item2 ? RegexOptions.IgnoreCase : 0) | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)));
    /// A pattern that takes too long counts as found: for the safety rules that means "ask".
    public static bool Hit(string p, string s) { try { return Of(p).IsMatch(s); } catch (RegexMatchTimeoutException) { return true; } }
    public static bool HitCase(string p, string s) { try { return Of(p, false).IsMatch(s); } catch (RegexMatchTimeoutException) { return true; } }
    public static string Swap(string s, string p, string with, bool anyCase = false) => Of(p, anyCase).Replace(s, with);
    public static string? First(string p, string s) { var m = Of(p).Match(s); return m.Success ? m.Value : null; }
}
public static class Text {
    public static string Pre(this string s, int n) => s.Length <= n ? s : s[..(char.IsHighSurrogate(s[n - 1]) ? n - 1 : n)];
    /// At most n letters, and … shows that there was more.
    public static string Upto(this string s, int n) => s.Length <= n ? s : s.Pre(n - 1).TrimEnd() + "…";
    public static string Suf(this string s, int n) => s.Length <= n ? s : s[(char.IsLowSurrogate(s[^n]) ? s.Length - n + 1 : s.Length - n)..];
    public static string[] Lines(this string s) => s.Split('\n');
    /// Small letters and digits with single spaces between them.
    public static string Plain(string t) { var b = new StringBuilder(); foreach (var c in t.ToLowerInvariant()) { var k = char.GetUnicodeCategory(c); if (char.IsLetterOrDigit(c) || k is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) b.Append(c); else if (b.Length > 0 && b[^1] != ' ') b.Append(' '); } return b.ToString().TrimEnd(); }
    /// Without marks that nobody sees.
    public static string Tidy(string s) => string.Concat(s.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format)).Trim();
    /// Letters and digits only, without accents: "What's App" and "whatsapp" are the same.
    public static string Clean(string s) => string.Concat(s.Normalize(NormalizationForm.FormD).Where(c => char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) == UnicodeCategory.SpacingCombiningMark)).ToLowerInvariant();
    /// How many letters differ.
    public static int Far(string a, string b) {
        if (a.Length == 0 || b.Length == 0) return Math.Max(a.Length, b.Length); var r = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++) { int d = r[0]; r[0] = i; for (int j = 1; j <= b.Length; j++) { int k = r[j]; r[j] = Math.Min(Math.Min(r[j] + 1, r[j - 1] + 1), d + (a[i - 1] == b[j - 1] ? 0 : 1)); d = k; } }
        return r[b.Length];
    }
}
/// A key with what is held down. "cmd" is understood as Ctrl, because Claude and habits from a Mac say it that way.
public record Combo(string Key, bool Ctrl, bool Shift, bool Alt, bool Win) {
    static readonly HashSet<string> named = [.. "return enter del tab space delete backspace escape esc left right down up home end pageup pagedown forwarddelete insert printscreen menu ; ' \\ ` = - [ ] , / .".Split(' '), .. Enumerable.Range(1, 12).Select(i => "f" + i)];
    public static Combo? Of(string s) {
        bool c = false, h = false, a = false, w = false; string? k = null;
        foreach (var p in s.ToLowerInvariant().Replace(" ", "").Split('+')) switch (p) {
            case "cmd": case "command": case "ctrl": case "control": c = true; break; case "shift": h = true; break; case "alt": case "option": case "opt": a = true; break; case "win": case "windows": case "super": w = true; break;
            default: if (k != null || !(named.Contains(p) || p.Length == 1 && char.IsAsciiLetterOrDigit(p[0]))) return null; k = p switch { "enter" => "return", "esc" => "escape", "del" => "forwarddelete", _ => p }; break;
        }
        return k == null ? null : new(k, c, h, a, w);
    }
}
public static class Secret {
    public const string Mark = "(hidden)";
    const string Keys = @"\b(?:sk|pk|rk)[-_](?:ant-|live_|test_|proj-)?[A-Za-z0-9_-]{16,}|\bgh[pousr]_[A-Za-z0-9]{20,}|\bgithub_pat_[A-Za-z0-9_]{20,}|\bglpat-[A-Za-z0-9_-]{16,}|\bxox[abeprs]-[A-Za-z0-9-]{10,}|\bA(?:KIA|SIA)[A-Z0-9]{16}\b|\bAIza[A-Za-z0-9_-]{30,}|\bya29\.[A-Za-z0-9_-]{20,}|\bnpm_[A-Za-z0-9]{30,}|\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*|(?<=://)[^/\s:@]{1,80}:[^/\s@]{1,200}(?=@)";
    const string Block = "-----BEGIN [A-Z ]*PRIVATE KEY(?: BLOCK)?-----(?:[^\"”\\[]{0,6000}?-----END [A-Z ]*PRIVATE KEY(?: BLOCK)?-----|[^\"”\\[]{0,6000})";
    const string Query = "([?&#](?:access_token|id_token|refresh_token|token|api_?key|sig|signature|password)=)[^\\s&\"”#]{8,}";
    const string Long = @"(?<![\d.]|\d[ \-/])(?!(?:\d{1,3}\.){3}\d{1,3}(?![\d.]))(?!\d{1,4}[-./]\d{1,2}[-./]\d{1,4}(?:[ \-–]{1,3}\d{1,4}[-./]\d{1,2}[-./]\d{1,4})?(?![ .\-]?\d))\d(?:[ \u00A0\u2009\u202F.\-\u2010-\u2015]?\d){10,}(?!\d)";
    const string Iban = @"\b[A-Z]{2}\d{2}(?:[ \u00A0]?[A-Z0-9]{4}){3,7}(?:[ \u00A0]?[A-Z0-9]{1,3})?\b", Tax = @"\b[A-Z]{5}\d{4}[A-Z]\b";
    const string Named = "(?i)\\b(pass(?:word|phrase|code)|passwd|pwd|secret(?: key)?|api[ _-]?key|access[ _-]?token|recovery (?:code|key)|account (?:no|number)|a/c(?: no)?|cvv|cvc)\\b(\\.?[ \\t]*(?:[:=][ \\t]*[\"“']?|is[ \\t]+(?=\\S*\\d)))(?!\\s|\\(hidden)([^\\s\"”',;]{3,})";
    const string Code = "one[- ]?time|\\botp\\b|\\b2fa\\b|passcode|security code|verification|\\bverify\\b|(?:login|log[- ]?in|sign[- ]?in|access) code|(?<!zip |postal |pin |qr |promo |error |country )\\bcode(?: is|:)|(?<![\"“])\\bpin(?: is|:| no)|कोड|ओटीपी|पासवर्ड";
    /// Everything that could let someone in, or that is worth money, becomes "(hidden)". The number of lines stays, except inside a private key.
    public static string Hide(string s) {
        var t = s.Contains("PRIVATE KEY") ? Rx.Swap(s, Block, Mark) : s;
        t = Rx.Swap(Rx.Swap(Rx.Swap(Rx.Swap(Rx.Swap(Rx.Swap(t, Keys, Mark), Query, "$1" + Mark), Iban, Mark), Long, Mark), Tax, Mark), Named, "$1$2" + Mark);
        if (!Rx.Hit(Code, t)) return t; bool near = false;
        return string.Join("\n", t.Split('\n').Select(l => { bool own = Rx.Hit(Code, l), after = near; near = own; return own || after ? Rx.Swap(l, @"(?<![\d@,.:/₹$€£\[×w(])(?:[A-Z]{1,2}-)?" + (own ? "" : @"(?!(?:19|20)\d\d\b)") + @"\d(?:[ \-]?\d){3,7}(?![\d:%/×])(?!\])", Mark) : l; }));
    }
    public static bool Field(string name) => Rx.Hit(@"password|passcode|passphrase|\bpin\b(?! ?code)|cvv|cvc|card number|\botp\b|security code|aadhaar|\bpan\b|ifsc|account number|पासवर्ड|ओटीपी", name);
    public static bool Looks(string s) => s.Length is >= 8 and <= 64 && !Rx.Hit(@"\s|://|^[\w.+-]+@[\w.-]+$|^[~/]|^[A-Za-z]:\\", s) && Rx.Hit(@"\p{L}", s) && Rx.Hit(@"\d", s) && Rx.Hit("[!#$%^&*+=?~@]", s);
    public static bool Vault(string url) => Rx.Hit(@"^(chrome|edge|brave|vivaldi|opera)://(password-manager|settings/passwords|wallet)|^about:logins|^https://(vault\.bitwarden\.(com|eu)|(?!(www|support|blog|developer|status)\.)[\w-]+\.1password\.(com|eu|ca)/|(vault\.)?lastpass\.com/vault|app\.dashlane\.com|pass\.proton\.me|app\.nordpass\.com|keepersecurity\.(com|eu)/vault|passwords\.google\.com)", url);
    /// Private browser windows. On Windows the browser's name comes last: "New tab - InPrivate - Microsoft Edge".
    public static bool Closed(string title) => Rx.Hit(@"\b(private browsing|incognito|inprivate|privates surfen|navigation privée|navegación privada|navegação anônima|inkognito)\b[)\]]?( ?[-–—] ?[\p{L}\p{M}\u200b ]+)?$", title);
}
