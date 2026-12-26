// Hearing: what is made of the words that the recognizers deliver. Only text, no microphone: the checks cover all of it.
namespace Blinkline;

public static class Hearing {
    /// Which graphics card the speech engine should use, from the list it writes when it starts. One with its own memory (uma: 0) is a real card. Null: there is none.
    public static int? Card(IEnumerable<string> log) => log.Select(l => Rx.Of(@"^ggml_vulkan: (\d+) = .*\| uma: 0 \|").Match(l)).FirstOrDefault(m => m.Success) is { } x ? int.Parse(x.Groups[1].Value) : null;
    public static string[] Words(string t) => [.. Letters.Cut(t.ToLowerInvariant().Replace('’', '\''), "'").Select(w => w.Trim('\'')).Where(w => w != "")];
    /// One row of the table that counts what is wrong, missing or too many.
    static void Row(int[] row, string a, string[] b) { int left = row[0]; row[0]++; for (int j = 0; j < b.Length; j++) { int up = row[j + 1]; row[j + 1] = Math.Min(Math.Min(up + 1, row[j] + 1), left + (a == b[j] ? 0 : 1)); left = up; } }
    /// How many words are wrong, missing or too many, counted against what was really said.
    public static int Errors(string said, string heard) { var b = Words(heard); var row = Enumerable.Range(0, b.Length + 1).ToArray(); foreach (var a in Words(said)) Row(row, a, b); return row[b.Length]; }
    /// 0: one is the beginning of the other. 1: they have nothing in common. Counted in letters.
    public static double Apart(string old, string now) {
        string[] a = Letters.Seen(old), b = Letters.Seen(now); if (a.Length == 0 || b.Length == 0) return 1; var row = Enumerable.Range(0, b.Length + 1).ToArray(); int least = b.Length;
        foreach (var c in a) { Row(row, c, b); least = Math.Min(least, row[b.Length]); } return (double)Math.Min(least, row.Min()) / Math.Min(a.Length, b.Length);
    }
    /// What can be shown while somebody still speaks: only the words that two readings in a row agree on. The last one is often half a word, and then something else is written for it.
    public static string Steady(string before, string now) {
        var a = before.Parts(); var b = now.Parts(); int n = 0; static string k(string w) => string.Concat(Words(w)); while (n < a.Length && n < b.Length && k(a[n]) == k(b[n])) n++; return string.Join(' ', b[..n]);
    }
    /// The language of a sentence. first: the best guess among all, near: the best among those this person is likely to speak. An accent easily looks like a language they never use, so that needs far more certainty.
    /// Settled: it needn't be asked again in this sentence.
    public static (string Tongue, bool Settled) Tongue((string? Name, double Sure) first, (string? Name, double Sure) near, IReadOnlyCollection<string> likely, string last) {
        if (first.Name is { } f && (likely.Contains(f) ? first.Sure >= .6 : first.Sure >= .9)) return (f, true); return near.Name is { } n && (n == last || near.Sure >= .6) ? (n, near.Sure >= .8) : (last, false);
    }
    public static bool Same(string a, string b) => Words(a).SequenceEqual(Words(b));

    /// One sentence while it is being recognized. After a pause a recognizer may start its text over, and then the first half would be lost.
    /// A struct: a copy goes its own way.
    public struct Sentence {
        public string Kept { readonly get => kept ?? ""; private set => kept = value; } public string Piece { readonly get => piece ?? ""; private set => piece = value; }
        string? kept, piece, doubt;                                // doubt: what stood there before a pause, while it isn't clear yet whether the new words replace it
        public readonly string Text => Kept == "" ? Piece : Piece == "" ? Kept : Kept + " " + Piece;
        /// pause: seconds since the words last changed.
        public void Hear(string t, double pause) {
            var n = Words(t); var now = string.Concat(n); if (now == "") return;
            // The complete sentence came after all, so nothing has to be added in front.
            var k = Words(Kept); if (k.Length > 0 && n.Length >= k.Length && k.Zip(n).Count(x => x.First == x.Second) * 3 >= k.Length * 2) { Kept = ""; Piece = t; doubt = ""; return; }
            // A correction sounds like the old words, so most letters stay. A new start sounds different, or has far fewer words. One short word says little, so the next ones may still decide.
            if (pause > 0.35) doubt = Piece; var o = Words(doubt ?? ""); var old = string.Concat(o); int a = Letters.Count(now), b = Letters.Count(old);
            if (o.Length > 0) {
                if (n.Length * 2 <= o.Length && a * 5 < b * 3 || Apart(old, now) > 0.6) { Kept = Kept == "" ? doubt! : Kept + " " + doubt; doubt = ""; } else if (a >= b) doubt = "";
            }
            Piece = t;
        }
    }

    /// Names to listen for. Every one of them pulls other words towards it, so ordinary words and long lists do harm.
    public static List<string> Hints(IEnumerable<string> learned, IEnumerable<string> screen, IEnumerable<string> apps, bool few) {
        var seen = new HashSet<string>(); var l = new List<string>();
        void Add(IEnumerable<string> s, int most) { int n = 0; foreach (var x in s) { if (n >= most) break; var t = x.Trim(); var k = t.ToLowerInvariant(); if (Letters.Count(t) is < 3 or > 39 || t.Parts().Length > 3 || common.Contains(k) || !seen.Add(k)) continue; l.Add(t); n++; } }
        Add(learned, 40); Add(["Blinky", "WhatsApp", "YouTube", "Gmail"], 4); if (!few) { Add(screen, 25); Add(apps, 15); } return l;
    }
    /// Names of apps and buttons that are everyday words. The recognizer knows them anyway.
    static readonly HashSet<string> common = [.. (string[])["home", "notes", "mail", "music", "photos", "maps", "calendar", "messages", "reminders", "contacts", "books", "news", "stocks", "clock", "weather", "preview", "terminal", "finder", "settings", "system settings", "files", "search", "back", "next", "open", "close", "edit", "view", "file", "window", "help", "share", "save", "send", "reply", "forward", "delete", "new", "more", "menu", "inbox", "today", "yesterday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "phone", "tips", "podcasts", "shortcuts", "freeform", "journal", "passwords", "pages", "numbers", "keynote", "cancel", "done", "start", "stop", "play", "pause", "all", "chat", "chats", "code", "download", "downloads", "upload", "video", "videos", "image", "images", "text", "title", "comment", "comments", "insert", "format", "tools", "history", "bookmarks", "profile", "account"], "file explorer", "notepad", "paint", "word", "edge", "camera", "store", "calculator", "movies", "people", "recycle bin", "this pc", "task manager"];

    // MARK: the voice check

    public static readonly string[] Lines = ["Open Edge and search for cheap flights to Goa", "Scroll down and click the second link", "Write a message saying I will be a little late", "Turn the volume down and pause the music", "Make the title bold and move to the next slide"];
    /// One way to listen: the language, the newer recognizer or the older one, and whether names on the screen are listened for.
    public readonly record struct Way(string Tongue, bool New, bool Hints);
    /// The way with the fewest mistakes. The one in use stays unless another is clearly better, so chance changes nothing.
    public static Way Best(IReadOnlyDictionary<Way, int> l, Way now, int of) {
        if (l.Count == 0) return now; var b = l.OrderBy(x => x.Value).ThenBy(x => x.Key.Tongue, StringComparer.Ordinal).ThenBy(x => x.Key.New).ThenBy(x => x.Key.Hints).First(); if (!l.TryGetValue(now, out var n)) return b.Key;
        return n - b.Value >= Math.Max(2, of / 25) ? b.Key : now;
    }
}
