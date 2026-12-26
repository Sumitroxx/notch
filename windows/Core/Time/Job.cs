// Job: the milestones of a longer task, and what counts as proof that one is reached. It knows where to go on after something broke.
// Claude writes the milestones and does the steps. This only believes the screen. It gives no rights: what may be sent or given away is up to Guard.
// Only calculations, no screen: the self test checks all of it.
namespace Blinkline;

/// Why a task goes on. came: what it waited for is there. late: it never came. closed: the window is gone. broke: the connection or an answer failed.
/// unfinished: it ended its turn too early. own: it asked you for something it can do or decide itself. aside: you asked for something else in between. asked: you said "go on".
/// back: Claude can answer again. hitch: something went wrong where it waits. peek: nothing moves there any more.
public enum Why { Came, Late, Closed, Broke, Unfinished, Own, Aside, Asked, Back, Hitch, Peek }

public sealed class Job {
    /// Signs: words that are on the screen once it is reached. Skipped: a later one is proven, but nobody saw this one.
    public sealed record Mark(string What, string[] Signs) { public bool Seen { get; internal set; } public bool Skipped { get; internal set; } }
    List<Mark> marks = []; public IReadOnlyList<Mark> Marks => marks;
    public string Thing { get; private set; } = "";          // how the result is called, such as the title of the video
    /// Ways: that led nowhere at this milestone. Doubts: how often the end couldn't be shown. Last: the button that finishes it, once pressed. Out: how many milestones lie behind what has gone out.
    public int Ways { get; private set; } public int Doubts { get; private set; } public string Last { get; private set; } = ""; public int Out { get; private set; }
    string spot = ""; HashSet<string> before = [], start = []; List<string> now = []; bool warned;
    /// The first one that isn't proven: that is where it goes on.
    public int? At { get { int i = marks.FindIndex(m => !m.Seen && !m.Skipped); return i < 0 ? null : i; } }
    public bool Done => marks.Count > 0 && marks[^1].Seen;
    public const int Most = 20;
    /// One of its own, that changes for itself.
    public Job Copy() { var j = (Job)MemberwiseClone(); j.marks = [.. marks.Select(m => m with { })]; return j; }

    // MARK: reading the screen

    static bool Hit(string p, string s) => Like.Hit(p, s);
    public static string Plain(string s) => Text.Plain(s);
    /// Whole words only, or "unpublished" would show that something is published.
    public static bool Has(string line, string words) { var w = Plain(words); return w != "" && (" " + Plain(line) + " ").Contains(" " + w + " "); }
    static readonly string[] rest = ["Open windows", "Changed by the last step", "Just happened by itself", "Dock:", "Taskbar:", "The user's pointer", "Selected text"];
    /// The front window without numbers and places. The other windows, the taskbar and pop-ups that are gone prove nothing.
    public static List<string> Lines(string screen) {
        var o = new List<string>();
        foreach (var l in screen.Split('\n')) { if (rest.Any(l.Starts)) break; var t = Like.Swap(l, @"^\s*\[\d+\] |\s@\d+,\d+", "").Trim(); if (t.Len() > 1) o.Add(t); }
        return o;
    }
    /// A button only offers something, and in a field are your own words. Neither shows that it happened.
    static bool Offers(string l) => Hit("^(button|menu|text|edit|combo|check|radio|switch|tab|slider)", l);
    const string Not = "\\b(not|no|isn.?t|can.?t|cannot|couldn.?t|wasn.?t|won.?t|hasn.?t|fail(ed|ure)?|error|unable|draft|pending|processing|uploading|will be|ready to|about to|save or|before you)\\b|नहीं";
    /// Is this sign on the screen, and wasn't it there before? end: the outcome of all of it, which has to be next to the name of the thing.
    bool Shown(string sign, HashSet<string> old, bool end) {
        if (end && !Here) return false; var name = string.Join(" ", Plain(Thing).Parts(' ').Take(6));
        for (int i = 0; i < now.Count; i++) {
            var l = now[i]; if (!Has(l, sign) || old.Contains(l) || end && Offers(l) || !Hit(Not, sign) && Hit(Not, Thing == "" ? l : l.Replace(Thing, "", StringComparison.OrdinalIgnoreCase))) continue; if (!end || Thing == "") return true;
            for (int k = Math.Max(0, i - 6); k < Math.Min(now.Count, i + 7); k++) if (!Offers(now[k]) && Has(now[k], name) && !now[Math.Min(i, k)..(Math.Max(i, k) + 1)].Any(x => Hit(Not, x) && !Has(x, name))) return true;
        }
        return false;
    }
    /// The site or the app, from the first lines of the screen.
    static string Place(List<string> l) {
        var p = l.Find(x => x.Starts("Page: ")); if (p == null) return l.Find(x => x.Starts("App in front: ")) ?? "";
        return string.Join(".", string.Concat(p[6..].Split("://")[^1].TakeWhile(c => !"/?# ".Contains(c))).Parts('.').TakeLast(2));
    }
    /// The outcome shows where the last button was pressed. A chat with another assistant may only say so.
    bool Here { get {
        var p = Place(now); if (spot != "") return p == spot;
        return !(Hit("\\b(publish|post|send|submit|upload|tweet)", marks.Count > 0 ? marks[^1].What : "") && Hit("\\b(claude|chatgpt|codex|cursor|copilot|gemini|perplexity|openai)\\b", p));
    } }

    // MARK: going through them

    /// Claude's list. Returns what is wrong with it, or null. What is proven stays proven when the list is written again.
    public string? Plan(IEnumerable<(string what, string sign)> l, string thing, string screen) {
        var made = l.Select(x => new Mark(x.what.Flat().Cut(90), [.. x.sign.Parts('|').Select(s => s.Trim().Cut(60)).Where(s => Plain(s).Len() > 1)])).ToList();
        if (made.Count is < 2 or > Most) return $"steps has to be 2 to {Most} milestones."; int i = made.FindIndex(m => m.What.Len() < 3 || m.Signs.Length == 0); if (i >= 0) return $"Milestone {i + 1} needs do, and sign: words that are on the screen once it is reached.";
        if (made[^1].Signs.Any(s => Hit("^(done|ok|okay|yes|success|finished|complete|publish|post|send|upload|submit|save)$", Plain(s)))) return "The sign of the last milestone has to show the result itself, such as Video published, not a button and not just Done.";
        var old = marks.Where(m => m.Seen).Select(m => m.What).ToHashSet(); marks = made; foreach (var m in marks.SkipLast(1)) if (old.Contains(m.What)) m.Seen = true;
        var s0 = Lines(screen); if (start.Count == 0) start = [.. s0]; now = s0; before = [.. s0]; Thing = thing.Cut(80); return null;
    }
    void Reach(int i) {
        if (At is int a && a < i) for (int k = a; k < i; k++) marks[k].Skipped = true; marks[i].Seen = true; marks[i].Skipped = false; Ways = 0; Doubts = 0; before = [.. now];
        if (Last != "" && !Last.Starts("upload|") && (!Last.EndsWith('|') || i >= marks.Count - 2)) Out = i + 1; if (i < marks.Count - 1) Last = "";
    }
    /// Every new look at the screen. Returns the milestones it proves.
    public int[] See(string screen) {
        var l = Lines(screen); if (l.Count == 0) return []; now = l; if (At is not int i) return []; bool end = i == marks.Count - 1; if (!marks[i].Signs.Any(s => Shown(s, end ? start : before, end))) return []; Reach(i); return [i];
    }
    /// Claude says that one is reached, and with which words. They have to be there. Returns why it isn't believed, or null.
    public string? Claim(int n, string words) {
        int i = n - 1; if (i < 0 || i >= marks.Count) return $"There is no milestone {n}."; bool end = i == marks.Count - 1; if (Plain(words).Len() < 2) return "seen has to be words that are on the screen now.";
        if (!Shown(words, end ? start : [], end)) return end ? $"“{words.Cut(60)}” doesn't show it: it has to be new on the screen, not a button or a field, and close to “{(Thing == "" ? "the result" : Thing)}”. Look at the place that lists the result." : $"“{words.Cut(60)}” isn't on the screen. Look again, or do the step first.";
        Reach(i); return null;
    }
    /// The page or the window was lost, and what was there has to be done again from here. What has gone out stays out, so it never goes back before that.
    public bool Back(int n) { if (n < 1 || n > marks.Count || n <= Out || Done || Last != "" && !Last.Starts("upload|")) return false; for (int i = n - 1; i < marks.Count; i++) { marks[i].Seen = false; marks[i].Skipped = false; } before = [.. now]; return true; }
    /// looked: Claude saw for itself that it isn't there. After a broken connection nobody knows, so the button stays pressed.
    public void Failed(bool looked) { Ways++; if (looked) Last = ""; }
    public void Missed() => Last = "";          // it wasn't pressed after all
    /// The last one surely went out, and now comes another: the chat has answered, or the next text is typed.
    public void Another() { if (Last != "" && !Last.Starts("upload|")) { Out = Math.Max(Out, At ?? 0); Last = ""; } }
    public void Answered() { if (Last.Starts("send|") || Keyed(Last)) Another(); }
    static bool Keyed(string k) => Hit("^[^|]*\\b(return|enter)\\|", k);

    // MARK: the button that finishes it

    /// Without the shortcut behind it: "Send (Ctrl+Enter)".
    static string Name(string l) => Plain(Like.Swap(l, @"\s*\([^)]*\)\s*$", ""));
    public static bool Ends(string label) => Hit("^(send|post|publish|submit|tweet|schedule|share( now)?|upload)$", Name(label));
    /// Before it is pressed. Pressed twice, the same thing goes out twice. Returns why not now, or null.
    /// text: what goes out with it, so the next message is another one.
    public string? Press(string label, string text = "") {
        if (At == null && marks.Count > 0) return null; var key = Name(label) + "|" + Plain(text);
        if (marks.Count == 0 && key.Starts("upload|")) return null; if (Last == key && now.Any(l => Hit("\\b(ready|sure).{0,24}\\b(publish|post|send)|\\bbefore (publishing|posting|sending)\\b", l))) return null;          // the page itself asks once more
        if (Last == key || Last != "" && !Last.Starts("upload|") && (Keyed(Last) || Keyed(key)) && Last.Closes("|" + Plain(text))) return $"“{label}” was already pressed for this, and whether it worked isn't clear yet. Don't press it again. Look where the result shows. If it surely isn't there, call goal with action failed, and then you may.";
        var open = Enumerable.Range(0, Math.Max(0, marks.Count - 2)).Where(i => !marks[i].Seen).ToList(); if (!warned && Ends(label) && At is int a && (a >= marks.Count - 2 || marks.Count < 3) && open.Count > 0) { warned = true; return "Not yet: " + string.Join("; ", open.Select(i => $"{i + 1}. {marks[i].What}")) + ". Nobody has seen that this is done. Check it, call goal with action reached for each, and then press it."; }
        return null;
    }
    public void Pressed(string label, string text = "") { var k = Name(label) + "|" + Plain(text); if (Last == "" || Last.Starts("upload|") || !k.Starts("upload|")) Last = k; if (At == marks.Count - 1) start = [.. now]; if (Ends(label)) spot = Place(now); }

    // MARK: the end

    public enum Proof { Yes, No, Unproven }
    /// Is it really finished? Saying it twice doesn't make it true. After three times without proof it ends, but not as a success.
    public (Proof proof, string say) End(string words, string screen) {
        now = Lines(screen); if (!Done) {
            var bad = marks.Count == 0 ? Plain(words).Len() > 1 && now.Any(l => Has(l, words) && !Hit("^(button|menu|tab)", l) && (Hit(Not, words) || !Hit(Not, l))) ? null : "Those words aren't on the screen now." : Claim(marks.Count, words);
            if (bad != null) { Doubts++; return Doubts > 2 ? (Proof.Unproven, "") : (Proof.No, bad + " If it really is finished, go to the place that shows the result and call this again with words that are there. If not, go on."); }
        }
        var open = marks.Where(m => !m.Seen).Select(m => m.What).ToList(); return (Proof.Yes, open.Count == 0 ? "" : "Nobody saw these, so say it in your answer: " + string.Join("; ", open) + ".");
    }

    // MARK: what Claude is told

    /// For a round that knows nothing of the ones before.
    public string Brief { get {
        var sent = Last == "" ? "" : $"The button that sends it ({Last.Parts('|').FirstOrDefault("")}) was pressed already. Look for the result first.\n"; if (marks.Count == 0) return sent; var a = At;
        return $"Milestones{(Thing == "" ? "" : $" for “{Thing}”")}:\n" + string.Join("\n", marks.Select((m, i) => $"{i + 1}. {m.What}: " + (m.Seen ? "proven" : m.Skipped ? "not checked" : i == a ? $"HERE, sign “{string.Join("” or “", m.Signs)}”" : "open"))) + "\n" + sent + "Go on at the first one that isn't proven. Don't do proven ones again. If the page lost them, call goal with action back and the number of the first one that is gone.\n";
    } }
    /// Another way each time, never the same step again.
    public string Other => Ways switch {
        0 => "",
        1 => "Look with picture: true at what is really there. Close what lies over it. Then use another control for the same thing.",
        _ => "Leave that control alone. Take another route: the menu bar, a shortcut, the direct address, the search of that site, or load the page again and go on from its draft."
    };

    // MARK: when a request is such a job

    static readonly HashSet<string> verbs = ["open", "go", "find", "search", "download", "upload", "copy", "paste", "attach", "write", "create", "make", "add", "rename", "move", "fill", "select", "choose", "pick", "send", "save", "export", "convert", "edit", "change", "put", "publish", "post", "submit", "book", "compare", "collect"], names = ["the", "a", "an", "my", "this", "that", "your", "its"];
    /// Told by the words alone: publishing something, several things to do, or all of many. One click or a question isn't one.
    public static bool Long(string ask) {
        var s = ask.ToLowerInvariant().Replace("’", "'"); var w = Plain(s).Parts(' ');
        if (w.Length < 3 || Hit("^\\W*(how|what|why|where|when|who|which|is|are|was|do you|does|did|click|press|scroll|type|kya|kaise|explain|tell me|show me|remind|stop|don't)\\b|^\\W*(क्या|कैसे)|\\b(don't|do not|without) (upload|publish|post|send)", s)) return false;
        if (Hit("\\b(upload|publish)\\b.{0,60}\\b(video|reel|short|film|clip|episode|podcast|app|photos?|pictures?|files?|folder|article|blog|post|page|site|slides|presentation)\\b|\\b(video|reel|photos?|files?|वीडियो|विडियो|फ़ाइल|फाइल)\\b.{0,30}(upload|publish|अपलोड|पब्लिश)|\\b(upload|publish|post)\\b.{0,60}\\b(on|to) (youtube|vimeo|instagram|linkedin|tiktok|facebook|the app store|the microsoft store|github|drive|onedrive|dropbox|wordpress|medium)\\b", s)) return true;
        if (!Hit("\\b(every|each|all (of )?(the|my|this|these)) (text|words?|lines?|windows?|tabs?|paragraphs?)\\b", s) && Hit("\\b(until|till) (it|that|this|they|everything|all)\\b.{0,40}\\b(done|finished|ready|works?|complete)\\b|\\bone by one\\b|\\b(each|every|all (of )?(the|my|these|those)) \\w+.{0,60}\\b(rename|move|add|fill|put|copy|convert|export|answer|reply|sort|update)\\w*\\b|\\b(rename|move|add|fill|put|copy|convert|export|answer|sort|update)\\b.{0,40}\\b(each|every|all (of )?(the|my|these|those))\\b", s)) return true;
        return w.Where((x, i) => verbs.Contains(x) && (i == 0 || !names.Contains(w[i - 1]))).Distinct().Count() >= 3;
    }
    /// They gave the whole thing away: "take the lead", "finish the whole process", "keep going until it's done".
    public static bool Leads(string ask) {
        var s = ask.ToLowerInvariant().Replace("’", "'");
        if (Like.Case("^\\W*(how|what|why|where|when|who|which|is|are|was|did|does|explain|tell me|stop|don't|do not)\\b|\\b(don't|do not|never) (take the lead|take over|keep going|finish)\\b", s)) return false;
        return Like.Case("\\b(take the lead|take over|take charge|see it through|don't stop (until|till)|keep (going|working|watching|at it)|(do|handle|finish|manage) everything|get (it|this|that|everything) done)\\b|\\b(do|finish|complete|handle|run|manage) (the |this |that |my )?(whole|entire|full|complete|rest of the) \\w+|\\b(until|till) (it|that|this|they|everything|all|the \\w+)\\b.{0,40}\\b(done|finished|ready|works?|complete)\\b|\\b(poora|pura|poori|puri|sab|sara) .{0,24}\\b(karo|kar do|kar dena|khatam|complete)\\b|(पूरा|सब).{0,24}(करो|कर दो|कर देना|खत्म)", s);
    }
}

/// The answer of another assistant. Nobody has to know which words will be on the screen, or how long it takes: it is there when the chat is no longer busy and has come to rest.
public sealed class Answered {
    public DateTimeOffset Moved { get; private set; } public bool Saw { get; private set; } public bool Changed { get; private set; } string? last; readonly double patience, still;
    /// looked: how often in a row it looked and nothing had happened. Then it takes longer until the next look.
    public Answered(DateTimeOffset at, int looked = 0) { Moved = at; var k = Math.Pow(2, Math.Min(looked, 6)); patience = Math.Min(3600, 600 * k); still = Math.Min(3600, 60 * k); }
    public Answered Copy() => (Answered)MemberwiseClone();
    static bool Hit(string p, string s) => s.Length < 400 && s.Len() < 200 && Like.Hit(p, s);
    /// These are names of buttons, so they have to be a whole line. The same words in a sentence say nothing.
    public static bool Busy(IEnumerable<string> l) => l.Any(x => Hit("^(stop|interrupt|(stop|cancel) (response|generating|streaming|answering|generation|message|claude|task)( button)?)$", x) || Hit("\\besc to (interrupt|cancel)\\b", x));
    /// It wants a permission. That is no answer, but it goes no further either.
    public static bool Asks(IEnumerable<string> l) => l.Any(x => Hit("^(allow once|always allow|allow always|allow for this (chat|session|task)|deny|don.t allow)( button)?$", x));
    /// This step sends something to a chat.
    public static bool Sends(string step, string label) {
        var l = label.ToLowerInvariant().Trim(); if (step == "key") return Like.Case("^((ctrl|control|cmd|command)\\+)?(return|enter)$", l.Replace(" ", ""));
        return step == "click" && Hit("^(send|submit)( (message|prompt|reply|now))?( button)?$", l);
    }
    public const string Then = "read the whole new answer. If it asks something, answer it from the task. If work is left, give the next step and send it. Go on like that until the whole job is done, then call goal with action finished";
    /// Times that run by themselves are no news.
    internal static string Calm(string t) => Like.Swap(t, @"\b\d+(:\d\d)+\b( ?[ap]m)?|\b(\d+ \w+ ago|just now)\b", "");
    /// lines: what is in the window, the end first. Null: it couldn't be read now.
    public Why? Look(IReadOnlyList<string>? lines, DateTimeOffset now) {
        if (lines == null) return (now - Moved).TotalSeconds > patience ? Why.Peek : null;
        var t = Calm(string.Join("\n", lines).Cut(4000));
        if (last != null) { if (last != t) { Changed = true; Moved = now; } } else Moved = now; last = t; var quiet = (now - Moved).TotalSeconds;
        if (Asks(lines)) return quiet >= 6 ? Why.Came : null;
        if (Busy(lines)) { Saw = true; return quiet > patience ? Why.Peek : null; }
        // With a Stop button it is clear when it is over. Without one, a pause has to be long enough to be no pause for thought.
        if (Saw || Changed) return quiet >= (Saw ? 6 : 40) ? Why.Came : null; return quiet > still ? Why.Peek : null;
    }
}

/// Watches a window while something takes its time: an upload, a build, an answer.
public sealed class Stay {
    public readonly string[] Words; public readonly bool Gone, Chat; public readonly DateTimeOffset Begun; public DateTimeOffset Moved { get; private set; } int there; string raw = "", last = ""; HashSet<string>? first; readonly double patience;
    public Stay(string words, bool gone, DateTimeOffset at, int looked = 0, bool chat = false) { Chat = chat; Words = Parts(words); Gone = gone; Begun = at; Moved = at; patience = Math.Min(3600, 600 * Math.Pow(2, looked)); }
    public Stay Copy() => (Stay)MemberwiseClone();
    /// "Upload complete | Checks complete": any of them will do, as nobody knows the exact words before.
    public static string[] Parts(string w) => [.. w.ToLowerInvariant().Parts('|').Select(x => x.Trim()).Where(x => x.Len() > 1).Take(4)];
    const string Bad = "(upload|download|export|build|processing|connection|payment|saving|request) (has )?(failed|stopped|was interrupted|error)|\\b(something went wrong|couldn.?t (upload|save|connect|finish|be uploaded)|network error|no internet|try again|session (has )?expired|(you.?ve been |you are )?signed out|sign in to continue|verify (it.?s you|your identity)|not enough (space|storage)|limit reached|processing abandoned)\\b";
    /// text: everything in the window. Null: another tab is in front or it didn't answer, so nothing can be said.
    /// came: it is there. hitch: something went wrong. peek: nothing has moved for long, so it is worth a look.
    /// whole: it could be read to its end. Only then something can be missing in it.
    public Why? Look(string? text, DateTimeOffset now, bool whole = true) {
        Why? Rest() => (now - Moved).TotalSeconds > patience ? Why.Peek : null;
        if (text == null) { there = 0; return Rest(); } var t = text.ToLowerInvariant();
        bool has = Words.Any(t.Contains); if (has != Gone && (has || whole)) { there++; if (there >= (Gone ? 2 : 1)) return Why.Came; } else there = 0;
        if (t == raw) return Rest(); raw = t;          // most of the time nothing is new
        HashSet<string> bad = Chat ? [] : [.. Like.Of(Bad).Matches(t).Select(m => m.Value)]; if (first == null) first = bad; else if (bad.Any(b => !first.Contains(b))) return Why.Hitch;
        var calm = Answered.Calm(t); if (calm != last) { last = calm; Moved = now; } return Rest();
    }
    /// The time is up, but it still moves, as with a big file on a slow line. Then it gets the same time once more.
    public bool Moving(DateTimeOffset now, DateTimeOffset until) => (now - Moved).TotalSeconds < 120 && now < until + (until - Begun);
    /// The time is up. While something still moves, it wasn't a way that failed, only worth a look.
    public Why Ends(DateTimeOffset now) => (now - Moved).TotalSeconds < 120 ? Why.Peek : Why.Late;
}

/// Why Claude couldn't answer. Nothing of this is a way that failed, so it waits and doesn't use up a try. A sign-out isn't in here: that needs you.
public readonly record struct Halt(Halt.Kind What, DateTimeOffset? Until = null) {
    public enum Kind { Net, Busy, Limit }
    public static readonly Halt Net = new(Kind.Net), Busy = new(Kind.Busy); public static Halt Limit(DateTimeOffset? until) => new(Kind.Limit, until);
    public static Halt? Of(string said, bool up, DateTimeOffset now, TimeZoneInfo? zone = null) {
        bool hit(string p) => Like.Hit(p, said);
        if (!up || hit("^no internet")) return Net; if (hit("/login|invalid api key|not logged in|expired|credit balance")) return null;
        if (hit("hit your .{0,24}limit|limit reached|out of (extra usage|usage credits)|rate.?limit")) return Limit(Reset(said, now, zone));
        return hit("isn.?t answering|overloaded|\\b(429|500|502|503|504|529)\\b|timed? ?out|connection (error|reset|refused)|econn|fetch failed|temporarily") ? Busy : null;
    }
    /// "…limit reached|1766700000" or "resets 3pm". Null when it doesn't say, or says it with a date.
    public static DateTimeOffset? Reset(string s, DateTimeOffset now, TimeZoneInfo? zone = null) {
        if (Like.First(s, @"\|\d{10}") is string r) { var d = DateTimeOffset.FromUnixTimeSeconds(long.Parse(r[1..])); return d > now && d < now.AddDays(8) ? d : null; }
        if (Like.First(s, @"resets? (at )?\d{1,2}(:\d\d)? ?(am|pm)", true)?.ToLowerInvariant() is not string t) return null; var n = Like.Of("[0-9]+").Matches(t).Select(m => int.Parse(m.Value)).ToList(); if (n.Count == 0 || n[0] is < 1 or > 12) return null;
        return Moment.Coming(n[0] % 12 + (t.Closes("pm") ? 12 : 0), n.Count > 1 ? n[1] : 0, now, zone ?? TimeZoneInfo.Local);
    }
}
