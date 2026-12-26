// Goal: a task that goes on by itself until it is finished, such as getting another chat to do a job.
// Claude does the steps. This decides when it goes on, when it has to stop, and what it may not say yes to while you aren't talking to it.
// Only calculations, no screen: the checks test all of it.
using System.Text;
namespace Blinkline;

public sealed class Goal {
    /// Working: it is busy with it. Waiting: it watches a window for something. Held: only you can go on, with an answer or with "go on".
    public enum Step { Working, Waiting, Held }
    /// Goes: this is what Claude is told. Otherwise it stops, and Text says why. For why it goes on see Why, next to Job.
    /// Came: what it waited for is there. Late: it never came. Closed: the window is gone. Broke: the connection or an answer failed.
    /// Unfinished: it ended its turn too early. Own: it asked you for something it can do or decide itself. Aside: you asked for something else in between. Asked: you said "go on".
    /// Back: Claude can answer again. Hitch: something went wrong where it waits. Peek: nothing moves there any more.
    public readonly record struct Then(bool Goes, string Text);
    public const int Tries = 3, Nudges = 3, Most = 60; public const double Hours = 6;          // failed tries, turns that ended early in a row, rounds, and how long in all

    public Guid Id { get; } public string Ask { get; } public string Until { get; } public DateTimeOffset Begun { get; private set; }
    Step phase = Step.Working; DateTimeOffset? paused;
    /// The time it waits for you isn't its own.
    public Step Phase { get => phase; set { var now = DateTimeOffset.UtcNow; if (value == Step.Held && phase != Step.Held) paused = now; else if (value != Step.Held && paused is { } p) { if (now > p) Begun += now - p; paused = null; } phase = value; } }
    /// Seconds.
    public double Age(DateTimeOffset? now = null) => ((paused ?? now ?? DateTimeOffset.UtcNow) - Begun).TotalSeconds;
    /// Phone: it came through the phone, also after a restart. Old: it comes out of the file, so no word of it is a yes any more. Log: see Memory.
    public bool Phone, Old; public Log Log = new();
    public int Fails, Idle, Rounds, Pushed, Gains;
    public string Place = "", Words = "", Next = "";                    // what it waits for, and what comes after that
    public Job Job = new(); public bool Auto, Hinted; public int Peeks;        // its milestones. Auto: the app saw by itself that this is a longer job
    /// No internet, or the plan limit. It rests until then, and that is no failed try.
    public sealed record Pause(DateTimeOffset Until, bool Net, string Say);
    public Pause? Rest { get; private set; } public int Pauses;
    List<string> story = []; public IReadOnlyList<string> Story => story;                    // what happened so far, for a connection that knows nothing of it
    public Goal(string ask, string until, DateTimeOffset? at = null, Guid? id = null) { Id = id ?? Guid.NewGuid(); Ask = ask.Cut(600); Until = until.Cut(300); Begun = at ?? DateTimeOffset.UtcNow; }
    public Goal Copy() { var g = (Goal)MemberwiseClone(); g.story = [.. story]; g.Job = Job.Copy(); g.Log = Log.Copy(); return g; }
    /// For the file of Memory, and back from it. It stands still until you say go on, and it brings no permission along: see Old.
    /// mine: you said it yourself, at the PC. Only that gives a task that reached a limit a new allowance.
    public Errand Keeps(DateTimeOffset? now = null) => new(Id, Ask, Until, Math.Max(0, Age(now)), Rounds, Phone, [.. story], Log, phase == Step.Waiting ? $"“{Words}” in {Place}" : "");
    public static Goal? Back(Kept k, bool mine, DateTimeOffset? now = null) {
        if (k.Back(mine) is not { } t) return null; var at = now ?? DateTimeOffset.UtcNow; var g = new Goal(t.Ask, t.Until, at.AddSeconds(-t.Age), t.Id) { Rounds = t.Rounds, Phone = t.Phone, Old = true, Log = t.Log }; foreach (var s in t.Story) g.Tell(s); g.phase = Step.Held; g.paused = at; return g;
    }

    public void Tell(string s) { var t = s.Flat(); if (t.Len() < 2 || story.Count > 0 && story[^1] == t) return; story.Add(t.Cut(240)); if (story.Count > 8) story.RemoveAt(0); }
    public void Wait(string app, string w, string then) { Phase = Step.Waiting; Place = app; Words = w; Next = then.Cut(400); }
    /// One way didn't work. Null: it may try another. Otherwise why it stops.
    public string? Failed(string why, bool looked = false) { Fails++; Log.Failed(why); Job.Failed(looked); Tell($"Try {Fails} failed: " + why); return Fails >= Tries ? $"{Tries} tries failed" : null; }

    /// This round really changed something, so it isn't one more without progress. Not endlessly: clicking around changes the screen too.
    public void Gained() { if (Gains < 6) { Gains++; Idle = 0; } }
    /// What the screen shows now. A milestone that is proven is real progress.
    public int[] See(string screen) { var l = Job.See(screen); if (l.Length > 0) Proven(); return l; }
    public void Proven() { Idle = 0; Pushed = 0; Gains = 0; Peeks = 0; }
    public bool Over(DateTimeOffset now) => Age(now) > Hours * 3600;
    /// Claude can't answer now. Null: it waits until Rest. Otherwise why it can't.
    public string? Hold(Halt h, DateTimeOffset? when = null) {
        var now = when ?? DateTimeOffset.UtcNow; Pauses++; int i = Math.Min(Pauses, 5) - 1; double[] limit = [15, 30, 60, 60, 60], busy = [1, 3, 10, 20, 30];
        var (at, say) = h.What switch { Halt.Kind.Net => (now, "No internet"), Halt.Kind.Limit => (h.Until?.AddSeconds(60) ?? now.AddMinutes(limit[i]), "Your Claude limit is reached"), _ => (now.AddMinutes(busy[i]), "Claude isn't answering") };
        if (Pauses >= 10 || Over(at)) return say + ", for longer than a task may take"; Phase = Step.Waiting; Rest = new(at, h.What == Halt.Kind.Net, say); Tell(say + ", so it paused"); return null;
    }
    /// Goes on, or stops for good. The limits are here and not with Claude, so no page and no model can lift them.
    public Then Go(Why why, DateTimeOffset? when = null) {
        var now = when ?? DateTimeOffset.UtcNow; if (why == Why.Asked) { Fails = 0; Idle = 0; Pushed = 0; Gains = 0; }                          // you said so yourself
        if (why == Why.Came) { Proven(); Job.Answered(); } if (why == Why.Peek) Peeks++; Rest = null;
        string? bad = why switch { Why.Late => $"“{Words}” never came in {Place}", Why.Closed => $"the window of {Place} was closed", Why.Broke => "the connection broke off", _ => null };
        if (bad != null && Failed(bad) is { } s) return new(false, s);
        if (why == Why.Own) Pushed++; if (why == Why.Unfinished && ++Idle >= Nudges) return new(false, "It got no further");
        if (++Rounds > Most) return new(false, $"{Most} rounds were not enough");
        if (Over(now) && why != Why.Asked) return new(false, $"It took over {(int)Hours} hours");
        Phase = Step.Working;
        var gap = Old && ((Ask + Until).Contains('…') || (Ask + Until).Contains("an address")) ? "Where … or “an address” stands, the app left something out of its notes. Ask the user for that part in one short question when you need it. Never type it as it stands and never guess it.\n" : "";
        var what = why switch {
            Why.Back => "Claude couldn't answer for a while, and now it can. The last step may or may not have happened. Look how far it got, and don't do again what is already done.",
            Why.Hitch => $"While you waited, {Place} showed that something went wrong. Read what it says. If only the user can solve it, such as a sign-in, tell them. Otherwise put it right: its own Retry first, then another way.",
            Why.Peek => $"Nothing has moved in {Place} for a while, and “{Words}” isn't there. Look what is going on. If it is finished after all, go on. If it is still busy, call when again with words that fit better. If it is stuck, put it right.",
            Why.Came => $"What you waited for in {Place} has happened. Now: {Next}",
            Why.Late or Why.Closed => $"It didn't work out: {bad}. Look what is going on and take another way.",
            Why.Broke => "The connection broke off. Look how far it got, and don't do again what is already done.",
            Why.Unfinished => "You ended your turn, but the task is still open. If it is finished, call goal with action finished. If you wait for something, call when with then. If only the user can go on, ask one short question. Otherwise do the next step now.",
            Why.Own => "You asked the user for something you can do or decide yourself. They gave you the whole job and are not at the PC. Take the most sensible choice, do that step now with your tools, and go on with the ones after it. The app itself asks them before anything is sent, paid or deleted.",
            Why.Aside => "The user asked for something else in between, and that is over. Go on with the task.",
            _ => "The user said to go on. A yes to a question is still needed when the app asks for it." + (Old ? " You were interrupted, so the screen may be another one now. Look first how far it got, then go on from there." : "")
        };
        return new(true, $"(This is no new message from the user. You are going on by yourself with their task.)\nThe task, in their words: “{Ask}”\nFinished when: {Until}\n" + (story.Count == 0 ? "" : "So far:\n" + string.Join("\n", story.Select(x => "- " + x)) + "\n") + Job.Brief + gap + Log.Text + what + (Job.Ways > 0 && why is not (Why.Came or Why.Back) ? " " + Job.Other : ""));
    }
    /// The line on the Helper page.
    public string Label => Rest is { } r ? r.Say + ", goes on later: " + Ask.Cut(120) : phase switch { Step.Waiting => $"Waiting for “{Words}” in {Place}", Step.Held => "Needs you", _ => "Working on it" } + ": " + Ask.Cut(120);
    /// For a request of yours that comes in between.
    public string Open => $"(Another task of theirs is still open: “{Ask.Cut(200)}”. " + (phase == Step.Waiting ? $"It waits for “{Words}” in {Place} and goes on by itself. " : "It waits for the user. ") + "If this message belongs to it, call goal with action resume first. Otherwise leave it alone.) ";

    // MARK: what you say about it

    /// True: go on. False: it is over. Null: this isn't about the task.
    public static bool? Word(string t) {
        var p = string.Join(' ', Sure.Words(t)); bool hit(string r) => Sure.Hit($"^(please |ok |okay |hey |now )*({r})( please| now)*$", p);
        if (hit("stop|(stop|cancel|end|forget|leave|drop)( doing)? (it|that|this|(the|that|this|my) (task|job)|everything)|stop (watching|waiting|working)( .{1,30})?|never ?mind|ruko|ruk jao|bas|bas karo|रुको|रुक जाओ|बस|बस करो")) return false;
        return hit("go on|continue|carry on|keep going|resume|(continue|resume|go on with|carry on with|finish) (it|that|(the|that|my) (task|job))|aage badho|jaari rakho") ? true : null;
    }

    // MARK: what it doesn't agree to by itself

    static bool Hit(string p, string s) => Like.Hit(p, s);
    /// Words about what can't be taken back, reaches others, costs something or needs you. Whoever says one of them is asking for a reason.
    const string Grave = "\\b(password|passcode|pin|otp|codes?|captcha|touch id|face id|sign(ing)? ?in|log(ging)? ?in|sign ?up|account\\w*|permi\\w*|allow\\w*|approv\\w*|authori\\w*|agree\\w*|accept\\w*|terms|settings|pay\\w*|paid|buy\\w*|purchas\\w*|order\\w*|cost\\w*|price\\w*|charg\\w*|credit\\w*|money|budget\\w*|card|bank|transfer\\w*|donat\\w*|book|booking\\w*|upgrad\\w*|subscri\\w*|unsubscri\\w*|membership\\w*|trial|plan|campaign\\w*|launch\\w*|live|livestream\\w*|stream\\w*|send\\w*|sent|post(s|ed|ing)?|tweet\\w*|publi\\w*|unpublish\\w*|visib\\w*|everyone|anyone|submit\\w*|shar(e|es|ed|ing)|invit\\w*|e-?mail\\w*|messag\\w*|call|contact\\w*|delet\\w*|eras\\w*|remov\\w*|trash|bin|empty|replac\\w*|overwrit\\w*|discard\\w*|cancel\\w*|deactivat\\w*|disabl\\w*|terminat\\w*|truncat\\w*|format|wip(e|es|ed|ing)|clear\\w*|clean\\w*|reset\\w*|revert\\w*|undo\\w*|leave|install\\w*|uninstall\\w*|merg\\w*|push\\w*|commit\\w*|deploy\\w*|releas\\w*|migrat\\w*|production|access|token\\w*|secret\\w*|credential\\w*|sudo|rm|command\\w*|script\\w*|terminal|force\\w*|permanent\\w*|irreversibl\\w*|quit|restart\\w*|shut)\\b|[₹$€£]|\\b(bhej|hata|mita|uda d|paise|paisa|kharid|khareed|bhugtan|nikal d|band kar)|हटा|मिटा|भेज|भुगतान|पैसे|खरीद|डिलीट|डिलिट|पब्लिश|पोस्ट|शेयर|पासवर्ड|ईमेल|मैसेज|रद्द|कैंसल|इंस्टॉल|अनुमति|बंद कर" + "|\\b(windows hello|recycle|registry|powershell|admin\\w*|uac|elevat\\w*|del|execut\\w*)\\b";
    const string Hand = "(click|press|tap|open|close (the|that|this)|go (on|ahead)|continue|proceed|carry on|keep (going|watching)|upload|attach|add|place|put|drop|drag|copy|paste|type|fill|scroll|download|save|wait|check|look|read|find|search|start|finish|try|switch|do (it|that|this|the))";
    const string Mine = $"({Hand}|(answer|reply to) (the |that |its )?(other )?(chat|claude|assistant|question)s?)", Yours = $"({Hand}|select|choose|pick|move|answer (the|that) (other )?chat)";
    /// It hands a step back that it can do itself, such as "Shall I click Upload?" or "Please drag the file in". What only you can do or decide is not in here.
    public static bool Own(string said) {
        var s = said.Replace('’', '\''); if (Hit(Grave, s)) return false;
        // Which one, what to write, this or that: only you know.
        if (Hit("\\b(which|what|whats|where|when|who|whom|whose|why|how (many|much|long)|kaun|kaunsa|kaunsi|kya likh|kahan|kab|kitn\\w+)\\b|कौन|कहाँ|कहां|कब|कितन", s) && !Sure.Hit("\\b(let me know|tell me) when you\\b", s)) return false;
        if (s.Contains('?') && Hit("\\b(or|ya)\\b|(^| )या( |$)", s) || Hit("\\btell me (if|whether)\\b", s)) return false;
        return Sure.Hit($"\\b(shall|should|can|may|could) (i|we)( now| also| just| then)? {Mine}\\b", s) || Sure.Hit($"\\b(want|like|need) me to( now| also| just| then)? {Mine}\\b", s)
            || Sure.Hit($"(^|[.!?\\n] *)((now|then|next),? )*(please |just ){Yours}\\b", s) || Sure.Hit($"(^|[.!?\\n] *)(now|next),? {Yours}\\b", s) || Sure.Hit($"\\b(can|could|would|will) you( please| now| just)* {Yours}\\b", s) || Sure.Hit($"\\byou can (now|then) {Yours}\\b", s)
            || Sure.Hit($"\\b(you('ll)? (need|have) to|you (must|should)|waiting for you to|(let me know|tell me) (when|once) you)( now| just| then|'ve| have)* {Yours}", s) || Sure.Hit("\\bsay (go on|continue|yes|next)\\b", s)
            || Sure.Hit("\\b(main?|mai|hum)\\b.*\\b(upload|attach|click|open|continue|start|copy|paste|aage|shuru|jaari|khol)\\w*\\b.*\\b(doon|dun|du|karoon|karun|karu|karoo|badhun|badhoon|badhu|rakhun|rakhoon)\\b", s) || Sure.Hit("\\b(aage|shuru) (badhun|badhoon|karun|karoon)\\b", s)
            || Sure.Hit("\\b(dabaiye|dabaiyega|dabaye|dabayein|daba (do|dijiye|dein)|kholiye|khol (do|dijiye)|daal (do|dijiye|dein)|(click|upload|attach|open|drag|copy|paste) (karo|kijiye|karein|karen|kar (do|dijiye|dein)))\\b", s)
            || Sure.Hit("(मैं|हम).*(अपलोड|अटैच|क्लिक|ओपन|खोल|आगे|शुरू|जारी|कॉपी).*(दूँ|दूं|करूँ|करूं|बढ़ूँ|बढ़ूं|बढ़ूँ|रखूँ|रखूं)|(दबाइए|दबाइये|दबाएँ|दबाएं|दबा दीजिए|खोलिए|खोलें|डाल दीजिए|डालें|(क्लिक|अपलोड|अटैच|ओपन|कॉपी) (करें|कीजिए|कर दीजिए))", s);
    }
    const string Work = "\\b(scenes?|captions?|subtitles?|render\\w*|frames?|video|clips?|audio|music|voice ?over|animation|shots?|cuts?|timeline|part|step|section|chapter|slides?|page|draft|design|colou?rs?|fonts?|text|title|layout|images?|pictures?|photos?|files?|found|ready|done|finished|next|test|preview|seconds|minutes)\\b";
    /// A matter of taste that they left open, such as a title or a thumbnail. In a job it takes a sensible one itself.
    public static bool Taste(string said) {
        var s = said.Replace('’', '\''); if (!s.Contains('?') || Hit(Grave, s) || Hit("\\b(who|whom|which (video|file|account|channel|person|one of)|your|photos?|pictures?|pics?|selfies?|screenshots?|phone|number|address|birthday|private|public|unlisted|audience|sponsor\\w*|declar\\w*|disclos\\w*|altered|synthetic|kids|children|age|copyright|licen[cs]e|rights|paid promotion|legal|date|time|amount|name of the)\\b", s)) return false;
        return Sure.Hit("\\b(titles?|thumbnails?|cover|description|caption|hash ?tags?|tags|categor(y|ies)|playlist|headline|font|layout|file ?name|wording)\\b", s);
    }
    /// It ends with a question that has to be answered. "Anything else?" is none.
    public static bool AsksYou(string said) => Like.Swap(said, "(?i)[^.!?\\n]*\\b(anything else|what('|’)?s next|something else|help with anything)\\b[^.!?\\n]*\\?", "").Contains('?');
    /// It says itself that something is still going on.
    public static bool Busy(string said) => Hit("\\b(still|uploading|downloading|exporting|processing|waiting|in progress|not (yet|done|finished)|\\d+ ?(%|percent))", said);
    /// It can't go on without you, and says so without a question: a sign-in, a code, a permission.
    public static bool Needs(string said) => Hit("\\b(needs?|wants|requires?|waiting for|asks?( you)? (for|to)|asking( you)? (for|to)|please|you (have|need) to|only you can)\\b.{0,50}\\b(sign(ing)?[ -]?in|log(ging)?[ -]?in|password|passcode|(verification|security|sms|one.?time|\\d.digit|2fa|login) code|code (from|sent|on|in) .{0,24}(phone|e-?mail|sms|app)|captcha|permission|touch id|verify (your|it.?s)|your yes)\\b|macos is asking", said) || Hit("\\bwindows (itself )?is asking|\\b(needs?|wants|requires?|waiting for|asks?( you)? (for|to)|asking( you)? (for|to)|please|you (have|need) to|only you can)\\b.{0,50}\\b(windows hello|administrator|admin rights|user account control|uac)\\b", said);
    /// What a plain yes may be said to while you aren't there: only whether it should go on, asked at the very end, with nothing grave anywhere near. Everything else is yours, also what isn't understood.
    /// talk: the end of what is in the window. Null: it couldn't be read, so it is not harmless.
    public static bool Harmless(string? talk, string job = "") {
        if (talk?.Replace('’', '\'') is not { } t || t.LastIndexOf('?') is var q && q < 0 || t.Length - q >= 240) return false; string near = t[..q].Suf(1200) + t[q..];
        if (Hit(Grave, near) || Hit("\\b(above|earlier|as (discussed|described|agreed|planned)|step \\w+|phase|option)\\b", near)) return false;
        // Code, paths, amounts and other languages aren't understood here, so they are yours.
        if (Hit("[|`~\\\\{}]|&&|://|\\d{5,}|\\b(curl|wget|ssh|chmod|chown|kill\\w*|drop\\w*|nuk\\w*|wire[ds]?|funds?|prod|database|db|git|npm|pip|brew|keys?|world.readable|hand (it|them|the .{1,20}) over|void|rename\\w*|mov(e|ing) (all|every\\w*))\\b", near) || near.EnumerateRunes().Any(r => r.Value > 127 && r.Value is not (>= 0x900 and <= 0x97F) && Rune.IsLetter(r))) return false;
        // The sentence before the question has to be about the job, when there is one.
        var said = Like.Swap(t[..q].Suf(1200), "[.!?।](?=\\s)", "\n").Split('\n').Select(x => x.Trim()).Where(x => x.Len() > 3).ToArray(); var mine = Sure.Words(job).Where(x => x.Len() > 3).ToHashSet();
        if (said.Length > 1 && said[^2] is var b && !Sure.Hit(Work, b) && !Sure.Words(b).Any(mine.Contains)) return false;
        var last = t[..q].Split('.', '!', '?', '\n', '।')[^1].Trim();
        return Sure.Hit("^(so |ok |okay |then |now )?,? ?((shall|should|can|may) (i|we)|(do|would) you (want|like) me to) (just |now )?(go on|continue|carry on|keep going|proceed|go ahead|start)( now| here| like this| this way| with (it|this|that|the (next |remaining |other )?(one|part|scene|page|section|file|clip|caption)s?|the rest))?$", last)
            || Sure.Hit("^(is|are) (that|this|it|these|those) (the )?(right|correct) (one|file|folder|video|image|picture|page)s?$", last) || Sure.Hit("^(kya )?(main )?(aage badhun|aage badhoon|jaari rakhun|jaari rakhoon)$|^(क्या )?(मैं )?(आगे बढ़ूँ|आगे बढ़ूं|आगे बढ़ूँ|जारी रखूँ|जारी रखूं)$", last);
    }
    static readonly HashSet<string> dull = ["copy", "final", "file", "files", "video", "image", "photo", "document", "with", "from", "this", "that", "your"];
    static readonly (string ends, string said)[] kinds = [("mp4 mov m4v avi mkv webm", "video|reel|film|movie|clip|recording|वीडियो|विडियो"), ("png jpg jpeg heic gif webp tiff svg", "photo|picture|image|screenshot|logo|thumbnail|poster|फोटो|तस्वीर"), ("mp3 wav m4a aac aiff", "audio|song|music|voice ?over|sound|गाना"), ("ppt pptx key", "presentation|slides|deck"), ("srt vtt", "subtitle|caption")];
    /// Did they speak of this file, by its name or by what kind it is? What they didn't speak of isn't given away without a question.
    public static bool Named(string file, string ask) {
        string e = Sure.End(file), a = ask.ToLowerInvariant(), stem = Sure.Stem(file); var w = Sure.Words(stem.Replace('_', ' ')).Concat(Sure.Words(stem)).Where(x => x.Len() > 3 && !dull.Contains(x) && !x.All(char.IsDigit));
        // What nobody means by "the photo" or "the pdf". The very word has to be in the request: "send the bank statement" is no yes for a passport.
        const string own = "passport|aadhaa?r|\\bpan card|\\bvisa\\b|licen[cs]e|salary|payslip|\\bbank|statement|\\btax|\\bitr\\b|contract|\\bnda\\b|medical|prescription|passwords?|\\blogins?\\b|secret|recovery|private|confidential" + "|\\bcredential|\\bwallet\\b|\\.kdbx?$";
        if (Like.Of(own, true).Matches((stem.Replace('_', ' ') + (e is "kdbx" or "kdb" ? "." + e : "")).ToLowerInvariant()).Any(m => !a.Contains(m.Value))) return false;
        if (w.Any(x => Starts(a, x))) return true;
        return kinds.Any(k => k.ends.Split(' ').Contains(e) && Sure.Hit(k.said, a));
    }
    /// Does a word of a begin with x?
    static bool Starts(string a, string x) { for (int i = a.IndexOf(x, StringComparison.Ordinal); i >= 0; i = a.IndexOf(x, i + 1, StringComparison.Ordinal)) if (i == 0 || !char.IsLetterOrDigit(a[i - 1])) return true; return false; }
    /// Only yes and nothing more, so everything depends on what was asked.
    public static bool BareYes(string t) => Sure.Hit("^(yes|yeah|yep|yup|ok|okay|sure|go ahead|proceed|haan|हाँ|हां|जी|absolutely|definitely|of course|certainly|please do|sounds good|that works( for me)?|perfect|👍|✅|👌)( please| continue| go on| go ahead| proceed)?[ ,.!]*( ?(please|continue|go on|go ahead|proceed)[.!]*)?$", t.Trim().Replace(", ", " "));
    /// "1" to "Two columns or one column?": the number stands for the words behind it, so those are judged. A yes in disguise, or anything grave near it, isn't one.
    public static bool Picks(string d, string? talk) {
        if (talk == null || !Sure.Hit("^[0-9]$", d)) return false; var near = talk.Suf(1200); if (!near.Contains('?') || Hit(Grave, near) || Hit("\\b(above|earlier|as (discussed|described|agreed|planned))\\b", near)) return false;
        var l = near.Split('\n').Select(x => Like.Of($"^\\W*{d}[.):] +").Match(x) is { Success: true } m ? x[m.Length..] : null).OfType<string>().ToArray();
        return l.Length == 1 && l[0].Parts(' ').Length > 1 && !Agrees(l[0]) && !Hit("^(yes|no|ok|sure|continue|proceed|go)\\b", l[0]);
    }
    /// Other assistants do things when they are told yes. So a yes there counts like the thing itself.
    public static bool Assistant(string app, string url) {
        var h = Sure.Web(url)?.Host ?? ""; return Hit("\\b(claude|chatgpt|codex|cursor|copilot|gemini|perplexity)\\b", app) || new[] { "claude.ai", "chatgpt.com", "chat.openai.com", "gemini.google.com", "copilot.microsoft.com", "perplexity.ai" }.Any(x => h == x || h.Closes("." + x));
    }
    /// Does this answer agree to something, or order something that can't be taken back?
    public static bool Agrees(string t) {
        var s = t.Trim();
        return Hit("^(👍|✅|👌)|^(absolutely|definitely|of course|certainly|please do|sounds good|(that )?works for me|that works|perfect|both|all of them|ja|oui|si)\\b.{0,24}$", s) || Hit("^(y|yes|yeah|yep|yup|ok|okay|sure|fine|approved?|agreed?|go( ahead)?|proceed|confirm(ed)?|do it|lgtm|haan|ha|theek hai|\\d{1,2}|option \\w+)\\b|^(हाँ|हां|जी|ठीक है)", s)
            || Hit("\\b(go ahead|go live|you (can|may)|approved?|allow(ed)?|permission|publish|push|merge|deploy|release|make .{0,24}public|delete|erase|wipe|overwrite|rm -|reset --hard|rewrite (the )?history|send (it|the|this|that|them|him|her)|e-?mail (it|them|him|her)|submit|pay|buy|purchase|order|subscribe|install|sudo)\\b|हटा|भेज|भुगतान", s) || Hit("\\b(remove-item|del |format |reg (add|delete)|run as admin\\w*|elevate)\\b", s);
    }
    /// While it goes on by itself, this is what needs your yes on top of everything Guard asks for. It can only add questions, never take one away.
    /// step: click, key or menu. label: the button or the keys. draft: the text that is waiting to be sent. talk: what it answers, see Harmless.
    public static string? Asks(string step, string label, string draft, string app, string url, string? talk = null, string job = "") {
        bool ai = Assistant(app, url); string d = draft.Flat(), l = label.Trim().ToLowerInvariant(), few = d.Len() > 150 ? d.Cut(100) + " … " + d.Suf(40) : d;
        if (step == "key") {
            if (!ai) return null; var k = l.Replace(" ", "").Parts('+'); var last = k.LastOrDefault() ?? "";
            if (last is "return" or "enter" && (k.Length == 1 || !k.Contains("shift") || k.Any(x => x is "cmd" or "command" or "ctrl" or "control")) || last is "m" or "j" && k.Length == 2 && k[0] is "ctrl" or "control") return d == "" ? $"Press {label} in {app}?" : Agrees(d) && !(BareYes(d) && Harmless(talk, job)) && !Picks(d, talk) ? $"Answer this in {app}?\n“{few}”" : null;
            return k.Length <= 2 && (k.Length == 1 || k[0] is "alt" or "option") && last.Length == 1 && (last == "y" || char.IsDigit(last[0])) ? $"Press {label} in {app}?" : null;          // the short way to answer a question there
        }
        if (step is not ("click" or "menu")) return null;
        return Hit("^(yes\\b.*|confirm\\b.*|proceed\\b.*)$", l) || ai && Hit("^(\\d{1,2}[.):]? .*|approve.*|accept.*|allow.*|always.*|run.*|push.*|publish.*|deploy.*|merge.*|commit.*|create (pr|pull request|repo).*|submit.*|ok|okay|delete.*|discard.*)$", l) ? $"Click “{label.Cut(60)}” in {app}?" : null;
    }
}
