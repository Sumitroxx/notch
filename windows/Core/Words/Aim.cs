// Aim: finds the one thing on the screen that you mean, without asking Claude. Only when there is no doubt.
// As soon as two things could be meant it says nothing, and Claude decides.
using System.Collections.Concurrent; using System.Text.RegularExpressions;
namespace Blinkline;

public static class Aim {
    /// A link that leads to another page, so that page is worth waiting for. One that only moves within this page isn't.
    public static bool Leaves(string role, string target, string here) => role == "link" && Uri.TryCreate(target, UriKind.Absolute, out var t) && t.Scheme is "http" or "https" && target.Split('#')[0].TrimEnd('/') != here.Split('#')[0].TrimEnd('/');
    /// After Return in such a field another page comes. In a chat it only sends.
    public static bool Goes(string field) => Rx.Hit(@"\b(address|url|search|find|suche\w*|adresse?|buscar|rechercher|pesquisar|cerca)\b|खोज|सर्च", field) && !Rx.Hit(@"\b(message|chat|prompt|reply|comment)\b", field);
    /// A control on the screen: its number, name and role, and where it is.
    public record Item(int N, string Name, string Role, double X, double Y, double W, double H);
    /// The words of the name that was asked for, and what kind of thing it should be ("" when that wasn't said).
    /// Joined: all of them in one piece, because "in fra" can be Backend. Exact: only a name that is exactly this will do.
    public record Goal(string[] Words, string Kind, string Joined = "", bool Exact = false);

    // MARK: what was asked

    const string verb = "(?:click|press|tap|hit|select|choose|pick|open up|open|go to|go into|go in|go inside|get into|enter|show me|show|view|watch|check out|check|switch to|take me to|bring me to|jump to|move to|visit)(?: on| onto| into| in)?";
    const string karo = "(?:kholo|khol do|khol de|khol|open karo|open kar do|open kar|pe click karo|par click karo|click karo|click kar do|dabao|daba do|daba|chalao|chala do|dikhao|dikha do|dikha|pe jao|par jao|me jao|mein jao|select karo|select kar do)";
    /// Words that mean there is more to it than one name. Then only a thing called exactly that counts, such as "Play all" or "Terms and conditions".
    static readonly HashSet<string> more = ["and", "then", "but", "not", "dont", "don", "without", "except", "if", "when", "after", "before", "also", "or", "instead", "aur", "phir", "lekin", "mat", "nahi", "agar", "first", "second", "third", "fourth", "fifth", "last", "latest", "newest", "other", "another", "pehla", "pehle", "dusra", "dusre", "teesra", "tisra", "akhri", "left", "right", "top", "bottom", "above", "below", "middle", "daayen", "baayen", "upar", "neeche", "red", "blue", "green", "yellow", "orange", "black", "white", "small", "big", "little", "chhota", "chota", "bada", "all", "every", "everything"];
    /// Words that point at something without naming it.
    static readonly HashSet<string> points = ["it", "this", "that", "these", "those", "one", "ones", "here", "there", "him", "her", "them", "same", "something", "anything", "thing", "yeh", "ye", "woh", "wo", "isko", "usko", "isse", "usse"];
    static readonly HashSet<string> small = ["the", "a", "an", "my", "your", "our", "his", "of", "in", "on", "to", "for", "with", "from", "at", "please", "wala", "wali", "wale", "ka", "ki", "ke", "ko", "called", "named", "again", "up", "is", "s"];
    static readonly HashSet<string> mine = ["the", "a", "an", "my", "your", "our"], about = ["with", "from", "of", "called", "named", "about", "by"];
    static readonly Dictionary<string, string> kinds = new() { ["button"] = "button", ["buttons"] = "button", ["link"] = "link", ["tab"] = "tab", ["icon"] = "button", ["option"] = "option", ["menu"] = "menu", ["chat"] = "row", ["chats"] = "row", ["message"] = "row", ["conversation"] = "row", ["thread"] = "row", ["dm"] = "row", ["email"] = "row", ["mail"] = "row", ["video"] = "link", ["reel"] = "link", ["post"] = "link", ["story"] = "link", ["song"] = "link", ["playlist"] = "link", ["article"] = "link", ["page"] = "link", ["section"] = "link", ["folder"] = "row", ["file"] = "row", ["channel"] = "row", ["profile"] = "link", ["project"] = "row", ["field"] = "field", ["box"] = "field", ["bar"] = "field", ["checkbox"] = "check", ["switch"] = "check", ["toggle"] = "check", ["one"] = "", ["wala"] = "", ["wali"] = "", ["wale"] = "" };
    static readonly Dictionary<string, string> digits = new() { ["zero"] = "0", ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10" };
    static readonly ConcurrentDictionary<string, string[]> split = new(); static readonly ConcurrentDictionary<string, string> sounds = new();
    public static string[] Words(string s) { if (split.TryGetValue(s, out var k)) return k; k = Cut(s); if (split.Count > 6000) split.Clear(); return split[s] = k; }
    static string[] Cut(string s) => [.. Letters.Cut(Letters.Fold(s).Replace('’', '\'').Put("'s\\b", "s").Replace("'", "")).Select(w => digits.GetValueOrDefault(w, w))];
    static string? Full(string p, string s) => Letters.Full(p, s) is { } m ? m.Length > 1 ? m[1] : "" : null;
    /// "Open my Backend chat" → backend, a row. Empty when this isn't simply one thing by its name. The first goal is what was said in full.
    public static List<Goal> Goals(string said) {
        var s = Reflex.Tidy(said); if (Letters.Count(s) >= 80 || (Full(verb + " (.+)", s) ?? Full("(.+?) " + karo, s)) is not { } name) return [];
        var say = Words(name).Where(w => !mine.Contains(w)).ToArray(); if (say.Length is 0 or > 9) return [];
        static Goal? Make(string[] l, string kind) {
            var k = l.Where(w => !small.Contains(w)).ToArray(); var use = k.Length == 0 ? l : k; if (use.Length == 0 || use.Any(points.Contains)) return null;
            return new(use, kind, string.Concat(l), l.Any(more.Contains));
        }
        var o = new List<Goal>(); if (Make(say, "") is { } a) o.Add(a); if (say.Length > 1 && kinds.TryGetValue(say[^1], out var k) && Make(say[..^1], k) is { } b) o.Add(b);
        if (say.Length > 2 && kinds.TryGetValue(say[0], out k) && about.Contains(say[1]) && Make(say[2..], k) is { } c) o.Add(c); return o;          // "the chat with Marco"
    }

    // MARK: how much two words are alike

    /// How a word sounds, roughly: "clawed" and "Claude", "atlus" and "Atlas" are the same.
    public static string Sound(string w) { if (sounds.TryGetValue(w, out var k)) return k; k = Heard(w); if (sounds.Count > 6000) sounds.Clear(); return sounds[w] = k; }
    static readonly (string, string)[] swaps = [("ph", "f"), ("ck", "k"), ("sch", "sk"), ("tion", "sn"), ("sh", "$"), ("ch", "$"), ("th", "t"), ("dh", "d"), ("bh", "b"), ("gh", "g"), ("kh", "k"), ("wh", "v"), ("x", "ks"), ("q", "k"), ("z", "s"), ("w", "v"), ("ce", "se"), ("ci", "si"), ("cy", "si"), ("c", "k")];
    static string Heard(string w) {
        var s = Regex.Replace(w, "([aeiou])w", "$1"); foreach (var (a, b) in swaps) s = s.Replace(a, b);
        string o = "", last = ""; var l = Letters.Seen(s); for (int i = 0; i < l.Length; i++) { var c = l[i]; if (c.Length == 1 && "aeiouyh".Contains(c[0])) { if (i == 0) o += last = "a"; continue; } if (last != c) o += last = c; } return o;
    }
    public static double Like(string a, string b) {
        if (a == b) return 1; int m = Letters.Count(a), n = Letters.Count(b); if (m > 3 && (a + "s" == b || b + "s" == a || a + "es" == b || b + "es" == a)) return 0.96;
        if (m > 3 && b.Begins(a)) return b[a.Length..].All(char.IsNumber) ? 0.97 : 0.9;
        if (m <= 2 || n <= 2 || a.Any(char.IsDigit) || b.Any(char.IsDigit) || Math.Abs(m - n) >= 4) return 0;
        int l = Math.Max(m, n); string x = Sound(a), y = Sound(b); if (x != y && (x.Length == 0 || y.Length == 0 || Letters.Seen(x)[0] != Letters.Seen(y)[0])) return 0; int d = AppNames.Far(a, b); if (x == y && (Letters.Count(x) > 1 || d == 1 && l > 3)) return 0.88;
        if (n > 4 && a.Begins(b)) return 0.82; return l > 4 && d == 1 || l > 7 && d == 2 ? 0.82 : 0;                  // spelled nearly the same, but it sounds different: only good enough next to a word that fits
    }
    /// The part of a name that says what it is: "Riya, see you at 5" → Riya.
    public static string Head(string name) { int i = name.IndexOfAny([',', ':', '|', '·', '•', '\n', '(', '–', '—']); var h = (i < 0 ? name : name[..i]).Bare(); return h == "" ? name : h; }
    /// How well a name fits, from 0 to 1. Every word that was said has to be in it.
    public static double? Score(Goal g, string name) {
        string[] w = g.Words, all = [.. Words(name).Take(18)], top = Words(Head(name)); if (all.Length == 0 || w.Length == 0) return null;
        if (g.Joined == string.Concat(top) || g.Joined == string.Concat(all) || string.Concat(w) == string.Concat(top)) return 1; if (g.Exact) return null;                       // also when it was split differently: "what's app", "in fra"
        var used = new HashSet<int>(); double sum = 0; int sure = 0; bool front = false;
        for (int k = 0; k < w.Length; k++) {
            var x = w[k]; double best = 0; int at = -1, i;
            for (i = 0; i < all.Length; i++) if (!used.Contains(i)) { var v = Like(x, all[i]); if (v > best) { best = v; at = i; } }
            if (best < 0.8) { for (i = 0; i < all.Length - 1; i++) if (all[i] + all[i + 1] == x) { best = 0.95; at = i; used.Add(i + 1); } if (best < 0.8 && k + 1 < w.Length && (i = Array.IndexOf(all, x + w[k + 1])) >= 0) { best = 0.95; at = i; } }          // one word on the screen, two in your mouth, or the other way round
            if (best < 0.8 && k > 0 && (i = Array.IndexOf(all, w[k - 1] + x)) >= 0) { sum += 0.95; sure++; if (i < top.Length) front = true; continue; }
            if (best < 0.8) return null; if (best > 0.85) sure++; used.Add(at); if (at < top.Length) front = true; sum += at < Math.Max(3, top.Length) ? best : best * 0.72;          // words far behind the name count less
        }
        if (sure == 0) return null; return (front ? 1 : 0.7) * (0.7 * sum / w.Length + 0.3 * Math.Min(1, (double)w.Length / Math.Max(1, Math.Min(6, top.Length))));          // only in the preview, such as "Design Team, Neha: ok": Claude decides
    }

    // MARK: choosing

    static bool Fits(string role, string kind) => kind switch {
        "button" => role is "button" or "menu button" or "link" or "option" or "tab",
        "link" or "row" or "option" => !role.StartsWith("text"),
        "tab" => role is "tab" or "option" or "button" or "link" or "row",
        "menu" => role.Contains("menu") || role == "button",
        "field" => role.StartsWith("text"),
        "check" => role is "checkbox" or "switch" or "option" or "button",
        _ => true
    };
    /// The taskbar is no part of what is on the screen.
    static bool Bar(Item i) => i.Role is "dock item" or "taskbar item";
    static bool Text(Item i) => i.Role.StartsWith("text");
    /// A link and the button inside it, or a row and its text, are one thing.
    static bool One(Item a, Item b) { double w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X), h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y), s = Math.Min(a.W * a.H, b.W * b.H); return w >= 0 && h >= 0 && s > 0 && w * h > s * 0.7; }
    static int? Only(List<Item> l) => l.Count > 0 && l.All(x => One(x, l[0])) ? l[0].N : null;
    /// The number of the one thing that is clearly meant. exact: only a name that fits completely will do, because not everything on the screen is known.
    public static int? Pick(Goal g, IReadOnlyList<Item> items, bool exact = false) {
        var l = items.Where(i => !Bar(i) && i.Name != "" && Fits(i.Role, g.Kind)).Select(i => (i, s: Score(g, i.Name))).Where(x => x.s != null).Select(x => (x.i, s: x.s!.Value)).OrderByDescending(x => x.s).ThenBy(x => x.i.N).ToList();
        if (l.Count == 0) return null; var a = l[0]; foreach (var b in l.Skip(1)) if (!One(b.i, a.i)) { if (a.s - b.s < 0.12) return null; break; }                                          // two could be meant
        return a.s >= 0.995 || !exact && a.s >= 0.74 && (g.Words.Length > 1 || Words(Head(a.i.Name)).Length <= (Letters.Count(g.Words[0]) > 4 ? 3 : 2)) ? a.i.N : null;
    }
    /// The sentence is the name itself: "load the report", "play all", "Atlas Ads Dashboard". One word alone may be just talk.
    public static int? Named(string said, IReadOnlyList<Item> items) {
        var w = Words(Reflex.Tidy(said)); if (w.Length is < 2 or > 9) return null; var q = w.Where(x => x != "the").ToArray();
        return Only([.. items.Where(i => !Text(i) && !Bar(i) && Words(i.Name) is var n && (n.SequenceEqual(w) || n.Where(x => x != "the").SequenceEqual(q)))]);
    }
    /// Could anything on the screen be meant at all?
    public static bool Maybe(string said, IReadOnlyList<Item> items) => Goals(said).Any(g => items.Any(i => !Bar(i) && i.Name != "" && Score(g, i.Name) != null));
    public static int? Pick(string said, IReadOnlyList<Item> items, bool exact = false) { foreach (var g in Goals(said)) if (Pick(g, items, exact) is { } n) return n; return null; }
    /// Apps whose names are ordinary words. "Open notes" next to a button called Notes means the button.
    static readonly HashSet<string> everyday = [.. (string[])["notes", "home", "messages", "mail", "calendar", "photos", "music", "contacts", "reminders", "maps", "news", "books", "clock", "weather", "preview", "files", "settings", "shortcuts", "podcasts", "stocks", "tips", "phone", "games", "journal", "passwords", "launchpad", "terminal", "console", "automator", "tv"], "word", "paint", "camera", "store", "people", "movies", "edge", "explorer", "calculator", "notepad"];
    /// Is something on the screen called exactly that, while the name could also be an app?
    public static int? Sure(string said, IReadOnlyList<Item> items) {
        foreach (var g in Goals(said)) if (g.Words.Length == 1 && everyday.Contains(g.Words[0])) { var l = items.Where(i => !Text(i) && !Bar(i) && Words(Head(i.Name)).SequenceEqual(g.Words)).ToList(); if (l.Count > 0) return Only(l); } return null;
    }

    // MARK: single words that are nearly always a button

    static readonly (string, string[])[] buttons = [
        ("next|aage|agla", ["next", "nextvideo", "nextstory", "nextslide", "nextpage", "nextreel", "nextphoto", "nextpost"]), ("previous|pichla", ["previous", "previousvideo", "previousstory", "previousslide", "previouspage", "previousreel", "previousphoto"]),
        ("skip|skip (?:the |this )?(?:ad|ads|intro)|ad skip karo", ["skip", "skipad", "skipads", "skipintro"]), ("continue", ["continue"]), ("cancel", ["cancel"]), ("ok|okay", ["ok", "okay"]), ("done", ["done"]), ("retry|try again", ["retry", "tryagain"]),
        ("show more|see more|read more|load more|more", ["showmore", "seemore", "readmore", "loadmore", "more"]), ("like(?: (?:it|this|that))?(?: (?:video|reel|post|photo|song|one))?", ["like", "likethisvideo", "ilikethis"]), ("follow(?: (?:him|her|them|this|it))?", ["follow"]), ("close(?: (?:it|this|that))?|close (?:the |this |that )?(?:pop ?up|dialog|box|panel)|band karo|band kar do|isko band karo|बंद करो", ["close", "dismiss", "closedialog"]),
        ("full ?screen", ["fullscreen", "enterfullscreen"]), ("mute(?: (?:it|this|the video))?", ["mute"]), ("unmute(?: (?:it|this|the video))?", ["unmute"]), ("play(?: (?:it|this|the video))?|chalao", ["play"]), ("pause(?: (?:it|this|the video))?|ruko", ["pause"]), ("back|go back|peeche", ["back", "goback"]), ("save(?: (?:it|this))?", ["save"]), ("share(?: (?:it|this))?", ["share"]), ("refresh|reload", ["refresh", "reload"])];
    static string Said(string said) { var s = Reflex.Tidy(said); return s == "" ? Regex.Replace(said.ToLowerInvariant(), @"^[^\p{L}\p{M}]+|[^\p{L}\p{M}]+$", "") : s; }
    static string Low(string said) { var s = Reflex.Tidy(said); return s == "" ? said.ToLowerInvariant() : s; }
    /// Is it one of those words? Then the screen has to be known before anything else is done with it.
    public static bool Single(string said) { var p = Said(said); return buttons.Any(b => Full("(" + b.Item1 + ")", p) != null); }
    /// "Close it" while a menu is open.
    public static bool Shut(string said) => Full("((?:close|hide|dismiss|remove)(?: (?:it|this|that|the|this menu|the menu|that menu|menu))?|(?:isko |menu |ye |yeh )?(?:band|bandh) (?:karo|kar do)|menu hatao|escape|बंद करो)", Low(said)) != null;
    static readonly Dictionary<string, string> names = new() { ["enter"] = "return", ["return"] = "return", ["escape"] = "escape", ["esc"] = "escape", ["tab"] = "tab", ["space"] = "space", ["spacebar"] = "space", ["up arrow"] = "up", ["down arrow"] = "down", ["left arrow"] = "left", ["right arrow"] = "right", ["arrow up"] = "up", ["arrow down"] = "down", ["page down"] = "pagedown", ["page up"] = "pageup" };
    /// "Press enter", "hit escape", "close this tab": keys said aloud. Enter alone counts too.
    public static string? Key(string said) {
        var p = Low(said); if (p is "enter" or "escape" or "enter dabao") return p.StartsWith("enter") ? "return" : "escape";
        return Full("(?:press|hit|push|tap)(?: on)?(?: the)? (.+?)(?: key| button)?", p) is { } k ? names.GetValueOrDefault(k) : null;
    }
    /// "Next slide", "pichla slide", and in a presentation simply "next": the key that moves by one.
    public static string? Slide(string said) {
        var p = Low(said);
        if (Full("((?:go to |show |go )?(?:the )?(?:next|forward)(?: slide| page| one)?|agl[aei](?: slide)?(?: pe jao| dikhao)?|next karo|aage(?: badho| jao| karo)?|slide aage(?: karo)?)", p) != null) return "pagedown";
        if (Full("((?:go to |show |go )?(?:the )?(?:previous|back)(?: slide| page| one)?|pichl[aei](?: slide)?(?: pe jao| dikhao)?|peeche(?: jao| karo)?|go back(?: one| a slide)?|slide peeche(?: karo)?)", p) != null) return "pageup"; return null;
    }
    /// Is a presentation in front? app: the name of its program, such as POWERPNT.
    public static bool Slides(string app, string place, string title, IReadOnlyList<Item>? items = null) {
        if (app.Has(@"^(powerpnt|pptview|powerpoint|keynote|simpress)(\.exe|\.bin)?$", true)) return true; var t = (place + " " + title).ToLowerInvariant();
        return t.Has("\\.pptx?\\b|powerpoint|google slides|\\.key\\b|pitch\\.com|/presentation/|/:p:/|powerpoint\\.officeapps") || items?.Any(i => string.Concat(Words(i.Name)) == "newslide") == true;
    }
    /// A name without what stands in brackets or after a comma: "Pause (k)" → pause.
    static string Plain(string s) => string.Concat(Words(s.Put("\\s*[(\\[].*[)\\]]\\s*$", "").Put(" keyboard shortcut.*$", "", true)));
    /// "Next" or "skip the ad", when exactly one button on the screen is called that.
    public static int? Button(string said, IReadOnlyList<Item> items) {
        var p = Said(said); var l = buttons.FirstOrDefault(b => Full("(" + b.Item1 + ")", p) != null).Item2; if (l == null) return null;
        foreach (var n in l) { var m = items.Where(i => i.Role is "button" or "link" or "menu item" or "option" or "menu button" && Plain(i.Name) == n).ToList(); if (m.Count > 0) return Only(m); }
        // "Navigate to next Reel", "Go to the previous photo": the same button in more words.
        if (l[0] is not ("next" or "previous")) return null; var way = l[0];
        return Only([.. items.Where(i => i.Role is "button" or "link" && Words(i.Name) is var w && w.Contains(way) && w.Length < 7 && w.All(x => x == way || around.Contains(x)))]);
    }
    static readonly HashSet<string> around = ["navigate", "go", "to", "the", "show", "view", "see", "move", "a", "reel", "video", "short", "story", "slide", "page", "photo", "picture", "image", "post", "item", "result", "card", "button", "arrow", "step", "month", "week", "day"];
    /// The items of a screen that is only text, for tests.
    public static List<Item> Read(string screen) => [.. Regex.Matches(screen, "^\\[(\\d+)\\] ([a-z ]+?) \"(.*?)\"(?: @(\\d+),(\\d+))?", RegexOptions.Multiline).Select((m, k) => {
        double x = m.Groups[4].Success ? double.Parse(m.Groups[4].Value) : 10, y = m.Groups[5].Success ? double.Parse(m.Groups[5].Value) : k * 3;
        return new Item(int.TryParse(m.Groups[1].Value, out var n) ? n : 0, m.Groups[3].Value, m.Groups[2].Value, x * 14, y * 9, 60, 20); })];
}
