// Helper: Blinky itself. It hears a request, answers it at once when it is clear, or hands it to Claude, carries out the steps that Claude asks for,
// and lets Guard decide about every one of them. A longer task stays open until the screen shows that it is finished.
// Everything here runs on the thread of the windows; reading and clicking happen in the background. Steps.cs carries out the single steps.
using System.IO; using System.Text; using System.Text.Json.Nodes; using System.Windows;
namespace Blinkline;

public static class On {
    public static T Ui<T>(Func<T> f) { var d = Application.Current?.Dispatcher; return d == null || d.CheckAccess() ? f() : d.Invoke(f); }
    public static Task<T> Back<T>(Func<T> f) => Task.Run(f);
    public static async void After(double s, Action f) { await Task.Delay(TimeSpan.FromSeconds(s)); Kit.Ui(f); }
}
public enum Stage { Off, Listening, Thinking, Acting, Asking, Done, Failed }

public sealed partial class Helper {
    static Helper? one; public static Helper Shared => one ??= new();
    public readonly Learn Learn; public readonly Memory Memory; Brain? brain; readonly Mandates mandates = new();
    public Stage State { get; private set; } = Stage.Off; public string Line { get; private set; } = ""; public string Facts { get; private set; } = ""; public string Heard { get; private set; } = ""; public Goal? Goal { get; private set; } public event Action? Changed;
    public record Turn(string Asked, string Did, string Said, DateTimeOffset At); readonly List<Turn> trail = []; public IReadOnlyList<Turn> Trail => trail;
    public static bool Enabled { get => Prefs.Bool("blinky", true); set => Prefs.Set("blinky", value); } static bool Speaks => Prefs.Bool("speaks", true); static string Model => Prefs.Str("helperModel", "sonnet"); public static bool Ready => Enabled && Paths.Claude != null;
    /// Set by a test: nothing is touched, and steps answer with what this says.
    public static Func<string, JsonObject, string>? Dry; public static Func<string, JsonObject, Guard.Say>? DryGuard;
    int turn, steps, coming, over = -1, idled, ended, sentIn = -1; const int Limit = 40; bool live, alone, away, declined, again, softly, waits, unsure, tracing, mending, talking; (int turn, nint h) posted = (-1, 0);
    string start = "", lastTyped = "", why = "", tip = "", yes = "Yes"; List<string> did = [], aside = [], pasted = []; readonly HashSet<string> gave = []; readonly List<IReadOnlyDictionary<string, string>> trace = []; readonly List<(string sign, int screen, int round)> tries = [];
    DateTimeOffset yesAt, askedAt, downAt, passedAt, dudAt; DateTimeOffset? asked; uint clipAt; Guard.Kind kind; TaskCompletionSource<bool>? answer; string dud = "", passed = "", cut = ""; (Quick q, DateTimeOffset at)? last; (string text, string app, string to)? okayed; (string heard, Goal goal)? loose; readonly HashSet<string> signs = []; string? sign;
    public bool Busy => State is Stage.Thinking or Stage.Acting or Stage.Asking; public bool Live => live; bool Risky => live && MediaNow.Playing; static DateTimeOffset Now => DateTimeOffset.Now; static Hands H => Hands.Shared;

    Helper() {
        Learn.On = Prefs.Bool("learns", true); Learn = new(Path.Combine(Paths.Share, "learn.json")); Memory = new(Path.Combine(Paths.Share, "tasks.json"), () => Prefs.Bool("learns", true), Now); Night.Mandated = w => Mandate.Of(w) != null;
    }
    public void Start() {
        var s = Senses.Shared; s.TalkKey = (int)Prefs.Num("talkKey", 165); s.Start(); s.TalkDown += () => Kit.Ui(Down); s.TalkUp += ok => Kit.Ui(() => Up(ok)); s.Escape += () => Kit.Ui(() => { Note("Escape"); Stop(); Listen(false); });
        var e = Ear.Shared; e.Note = Note; e.OnText = t => Kit.Ui(() => Hears(t)); e.OnDone = t => Kit.Ui(() => Said(t)); e.Patience = t => Phrases.Patience(t, asked is { } a && Now - a < TimeSpan.FromSeconds(40), x => Reflex.All(x) != null); e.Hint = Words; e.Held = () => talking;
        Bubble.Shared.Answer = n => { if (n == 2) YesToAll(); else Reply(n == 1); }; Watch.Shared.Note = Note; Watch.Shared.Over = (w, y) => Kit.Ui(() => Over(w, y)); H.OnMove = (x, y) => Kit.Ui(() => Finger.Shared.Move(x, y)); H.OnPress = () => Kit.Ui(Finger.Shared.Tap);
        AgendaDesk.Shared.Start(); if (Ready && Ear.Card) On.After(6, () => Task.Run(Ear.Shared.Prepare)); if (Ready) On.After(2, () => { NewBrain(); Task.Run(() => brain!.Warm(Model)); }); Memory.Changed += () => Changed?.Invoke();
    }
    /// Names that are likely to be said now, so the speech model writes them right.
    string Words() { var l = Hearing.Hints(Learn.Names, H.Names, Desk.Apps.Select(a => a.Name).Take(20), !Ear.Card); return string.Join(", ", l); }
    static readonly Lock pen = new();
    /// For finding out what went wrong. It never holds what was said, typed or read.
    public void Note(string s) { try { lock (pen) { var p = Path.Combine(Paths.Local, "blinky.log"); if (new FileInfo(p) is { Exists: true, Length: > 400_000 }) File.Move(p, p + ".old", true); File.AppendAllText(p, $"{DateTime.Now:MM-dd HH:mm:ss.fff} {Secret.Hide(s).ReplaceLineEndings(" ").Pre(200)}\n"); } } catch { } }

    // MARK: listening

    /// Hold the talk key while you speak, or tap it to leave the microphone open until you tap it again.
    void Down() { downAt = Now; talking = true; if (!live) { _ = Open(); } else if (Voice.Speaking) Voice.Hush(); }
    void Up(bool alone) {
        if (!talking) return; talking = false; bool tap = (Now - downAt).TotalMilliseconds < 350;
        if (!alone) { if (!live) Ear.Shared.Stop(); Set(Busy ? State : Stage.Off); return; } if (live) { if (tap) Listen(false); return; } if (tap) { live = true; Line = "Listening"; Set(Busy ? State : Stage.Listening); Changed?.Invoke(); return; }
        Ear.Shared.Finish(); On.After(12, () => { if (!live && !talking) Ear.Shared.Stop(); });
    }
    public async void Listen(bool on) { if (on) { if (await Open()) { live = true; Set(Busy ? State : Stage.Listening); } } else { live = false; Ear.Shared.Stop(); if (!Busy) { Heard = ""; Set(Stage.Off); } } Changed?.Invoke(); }
    async Task<bool> Open() {
        if (!Ready) { Notch.Shared?.Open("Blinky", true); return false; } Voice.Hush(); Heard = ""; if (!Busy) { Line = "Listening"; Set(Stage.Listening); Peek(); } var bad = await Ear.Shared.Start(); if (bad == null) return true;
        live = false; talking = false; var n = Blinkline.Note.Parts(bad); if (!Busy) Set(Stage.Off); Bubble.Shared.Say(n.Line, n.Facts); if (!Ear.Ready) Notch.Shared?.Open("Blinky", true); return false;
    }
    /// The screen is read while you still speak, so nothing waits for it afterwards.
    Task<string>? peek; DateTime peeked; void Peek() { peeked = DateTime.Now; peek = On.Back(H.Look); }
    void Hears(string t) { if (State == Stage.Listening || State == Stage.Off) { Heard = t; Line = t.Length > 0 ? t : "Listening"; Notch.Shared?.Status(Line.Suf(60), Mood.Curious); Changed?.Invoke(); } else if (Busy && t.Length > 0) Notch.Shared?.Status(t.Suf(60), Mood.Curious); }
    void Said(string t) {
        if (!live && !talking) Ear.Shared.Stop(); t = Learn.Right(t).Trim(); if (t.Length == 0) { if (!Busy) Set(live ? Stage.Listening : Stage.Off); return; }
        if (answer != null) { Decide(t); return; } if (Phrases.Bye(t)) { if (Busy) Stop(); Listen(false); Voice.Chime(); return; } if (Phrases.Wants(t, Bubble.Shared.IsVisible) is { } w && !Busy) { Pc_.Wish(w); Set(live ? Stage.Listening : Stage.Off); return; }
        if (Busy) CutIn(t); else _ = Run(t);
    }

    // MARK: yes and no

    bool Permits(string t, bool about = false) { var whole = Joined(t); return !Risky && !Leave.Opposite(t) && !Rx.Hit(@"^(no|nope|nahi|stop it|cancel)\b(?! (need|more))", Phrases.Plain(t)) && (Leave.Given(whole) || about && Leave.Sounds(whole)); }
    /// "Yes" … "to all": the second half of an answer that was cut in two.
    string Joined(string t) => Now - yesAt < TimeSpan.FromSeconds(6) && !Leave.Given(t) ? "yes " + t : t;
    bool Always => kind is Guard.Kind.Pay or Guard.Kind.Lose || kind == Guard.Kind.Run && Shell.Grave(Shell.Eased(Facts, There));
    static bool There(string p) { try { var f = p.StartsWith('~') ? Paths.Home + p[1..] : p; return File.Exists(f) || Directory.Exists(f); } catch { return true; } }
    void YesToAll() { if (answer == null) return; Note("yes to all"); mandates.Permit(Now); declined = false; if (Always) { tip = "OK, I’ll stop asking. But this one can’t be undone or reaches others, so I still ask"; Set(Stage.Asking); Voice.Chime(); } else Reply(true); }
    public void Reply(bool y) { if (answer is not { } a) return; answer = null; if (y) { yesAt = Now; if (kind == Guard.Kind.Run && sign != null) signs.Add(sign); } sign = null; Bubble.Shared.Away(); Set(Stage.Acting); a.TrySetResult(y); }
    void Decide(string t) {
        bool fresh = Now - askedAt < TimeSpan.FromSeconds(90); if (fresh && Permits(t, true)) { YesToAll(); return; } if (Risky) { tip = "Something else is playing sound, so please press the button"; Set(Stage.Asking); return; }
        switch (Blinkline.Reply.Of(t, kind, live, new() { Apps = Desk.Apps })) {
            case Blinkline.Reply.Means.Yes when fresh && (!live || Blinkline.Reply.Enough(t, kind, Heard)): Reply(true); break; case Blinkline.Reply.Means.No: Reply(false); break;
            case Blinkline.Reply.Means.Change or Blinkline.Reply.Means.Other: Reply(false); CutIn(t); break; default: tip = $"I heard “{t.Pre(60)}”"; Set(Stage.Asking); Voice.Chime(); break;
        }
    }
    /// Asks you, and waits for the answer. Nobody there for a while means no.
    async Task<bool> Question(string q, Guard.Kind k) {
        var l = q.Split('\n', StringSplitOptions.RemoveEmptyEntries); Line = l.Length > 0 ? l[0] : q; var rest = string.Join("\n", l.Skip(1).Take(6)); Facts = rest.Pre(700) + (l.Length > 7 || rest.Length > 700 ? "\n… (more follows)" : ""); kind = k; askedAt = Now; tip = why; why = ""; away = false;
        yes = k switch { Guard.Kind.Send => "Send", Guard.Kind.Pay => "Pay", Guard.Kind.Lose => "Go ahead", Guard.Kind.Run => "Run it", _ => "Yes" }; var a = new TaskCompletionSource<bool>(); answer = a; Set(Stage.Asking); Voice.Chime(true); if (Speaks) Voice.Say(k switch { Guard.Kind.Send => "Send it?", Guard.Kind.Pay => "Shall I pay?", Guard.Kind.Lose => "Really?", _ => "Shall I?" });
        if (await Task.WhenAny(a.Task, Task.Delay(TimeSpan.FromSeconds(90))) != a.Task && answer == a) { Note("no answer to the question"); away = true; Reply(false); } return await a.Task;
    }
    /// What Claude hears after a no.
    string Refused() {
        if (away && mandates.Freed(alone)) { Goal?.Tell("Skipped, because it always needs the user's yes and nobody answered: " + Line); return "Nobody answered this one, so it was not done. Don't try it another way. Go on with everything that doesn't depend on it. At the end, name it as open."; }
        declined = true; if (!away) mandates.No(); bool task = Goal?.Phase == Goal.Step.Working; if (task) { Goal!.Phase = Goal.Step.Held; waits = false; NightDesk.Shared.Asks(Goal.Id, Line); Goal.Tell(away ? "It needed the user's yes, but nobody answered" : "The user said no to: " + Line); Keep(); }
        return away && task ? "Nobody answered, so nothing was done. Don't try it another way. End your turn: first line Needs your yes, second line for what, third line Say go on." : "The user said no. Don't try it another way. Ask what they'd like instead, or stop.";
    }

    // MARK: a request

    string Venue => Learn.Place(H.App, H.Url); static readonly HashSet<string> plainly = ["yes", "yeah", "yep", "ok", "okay", "sure", "no", "nope", "haan", "nahi", "yes please", "no thanks", "go ahead", "do it"];
    bool Answers(string t) => asked is { } a && Now - a < TimeSpan.FromSeconds(waits ? 300 : 40) && plainly.Contains(Phrases.Plain(t));
    string Recent { get { var l = trail.Where(t => Now - t.At < TimeSpan.FromMinutes(30)).TakeLast(6).Select(t => $"- {Math.Max(0, (int)(Now - t.At).TotalMinutes)} min ago they said: “{t.Asked}”.{(t.Did.Length == 0 ? "" : $" You: {t.Did}.")} You answered: “{t.Said}”.").ToList(); return l.Count == 0 ? "" : $"<recent>\nWhat you did together before this, oldest first:\n{string.Join("\n", l)}\n</recent>\n"; } }
    void Remember(string said) { trail.Add(new(Heard.Pre(300), string.Join(", ", did.Where(d => d.Length > 0).TakeLast(12)), said.Pre(300), Now)); did = []; if (trail.Count > 10) trail.RemoveAt(0); Changed?.Invoke(); }
    void Quickly(string l, string f, double stay = 3) { softly = true; Line = l; Facts = f; Set(Stage.Done); if (Speaks) Voice.Say(l); else Voice.Chime(); Rest(stay); }
    /// think: no shortcut this time. hint: something Claude should know about it.
    public async Task Run(string text, bool think = false, string hint = "", bool looked = false) {
        if (!Ready) { Notch.Shared?.Open("Blinky", true); return; } var mine = 0;
        if (!Busy && Memory.Asks(text) && (Goal != null ? new Kept(Goal.Keeps(), Now) : Memory.Book.Left(true, null, Now)) is { } j) { Heard = text; Quickly(Goal == null ? j.Recap.line : Goal.Phase == Goal.Step.Held ? "Needs you" : "Still on it", j.Recap.facts + (Goal?.Phase is Goal.Step.Working or Goal.Step.Waiting ? "" : "\nSay “go on with the task”"), 4); return; }
        bool answers = hint.Length == 0 && Answers(text); if (Goal == null && !answers && Goal.Word(text) == true && Memory.Book.Left(Memory.Names(text), trail.LastOrDefault()?.At, Now) is { } k && Goal.Back(k, true, Now) is { } old) { Heard = text; if (Busy) Stop(true); loose = null; gave.Clear(); pasted = []; Goal = old; Note("picks up a task from before"); CarryOn(Why.Asked); return; }
        if (Goal != null && Goal.Word(text) is { } w && (!w || Goal.Phase == Goal.Step.Held || Goal.Rest != null)) { Heard = text; if (Busy) Stop(true); if (w) CarryOn(Why.Asked); else EndGoal("Stopped the task"); return; }
        if (!answers && Leave.Only(text) && Permits(text)) { mandates.Resume(); mandates.Permit(Now); Heard = text; if (Busy) Stop(true); if (Goal?.Phase == Goal.Step.Held) { CarryOn(Why.Asked); return; } Quickly("OK, I won’t ask again", Leave.Promise, 4); return; }
        bool part = answers || asked is { } a && Now - a < TimeSpan.FromSeconds(waits ? 300 : 40); if (!looked) { asked = null; mandates.Hear(text, null, false, !Risky, Goal != null, part); } alone = false;
        if (Goal?.Phase == Goal.Step.Working) { Goal.Phase = Goal.Step.Held; CarryOn(Why.Aside); } else if (part && waits && Goal?.Phase == Goal.Step.Held) { coming++; Goal.Phase = Goal.Step.Working; NightDesk.Shared.GoesOn(Goal.Id); Goal.Tell("The user answered: " + text); }
        if (Busy) Stop(true); mine = ++turn; Heard = text; steps = 0; softly = false; Bubble.Shared.Away(); Marks.Clear(); why = tip = "";
        if (hint.Length == 0 && !think && !answers && !Risky && Dry == null && AgendaDesk.Shared.Hears(text) is { } r) { did = []; aside.Add(text); Finish(r.line + "\n" + r.facts, mine); return; }
        if (Phrases.Nudge(text)) { var t = trail.LastOrDefault(); Quickly("I'm here", t != null && Now - t.At < TimeSpan.FromMinutes(10) ? "Last: " + (t.Did.Length > 0 ? t.Did : t.Said).Pre(70) : "", 1.5); return; }
        if (!looked && !think && dud.Length > 0 && dud == Phrases.Plain(text) && Now - dudAt < TimeSpan.FromSeconds(20)) { dud = ""; think = true; hint = "(They said this a moment ago too. It was done with a general shortcut, and nothing on the screen changed. Look what it means here and do that. If there is nothing more to do, such as at the end of a page, say so.) "; }
        declined = false; okayed = null; tries.Clear(); trace.Clear(); tracing = !answers; lastTyped = ""; did = []; idled = 0; again = false; clipAt = Native.GetClipboardSequenceNumber(); if (Goal == null) { gave.Clear(); pasted = []; if (FileDesk.Given?.copy == 0) FileDesk.Given = null; }
        var fix = hint.Length == 0 && !answers ? Verdict(text) : ""; Line = "Looking"; hushed = live && !think && !answers && hint.Length == 0 && !Phrases.Named(text); Set(Stage.Thinking); if (hushed) On.After(3, () => { if (turn == mine && hushed && State == Stage.Thinking) { hushed = false; Set(Stage.Thinking); } }); var look = peek != null && DateTime.Now - peeked < TimeSpan.FromSeconds(20) && H.Same ? peek : On.Back(H.Look); peek = null; var see = Dry != null ? "" : await look; if (turn != mine) return; start = Venue; Seek();
        if (!think && !answers && !Risky && Dry == null) {
            var q = Quick.Find(text, new(Learn, new() { Apps = Desk.Apps, Strict = false, Playing = MediaNow.Playing, Music = MediaNow.Has }) { Items = H.Items, App = H.Bundle, Url = H.Url, Title = H.Title, Place = start, Steady = true, Menu = see.Contains("A menu is open"), Last = last is { } z && Now - z.at < TimeSpan.FromSeconds(40) ? z.q : null });
            if (q != null) { if (q is not Quick.Click) last = (q, Now); await AtOnce(q, text, mine); return; }
        }
        last = null; Line = "Thinking"; Set(Stage.Thinking); await Send(text, mine, see, fix + hint + (answers ? "(This answers your question.) " : ""), sure: answers || hint.Length > 0);
    }
    /// Which file you mean is looked up by the app itself, before anything is clicked.
    void Seek() { if (mandates.Now is not { Filed: true } m) return; var c = H.Bundle == "explorer" ? H.Chosen : []; Task.Run(() => { var n = m.Latest ? FileDesk.Newest(m.Ends, m.Ask) : []; Kit.Ui(() => { if (mandates.Now?.Begun == m.Begun) mandates.Look(c, null, n); }); }); }
    /// What is clear is done right away. If it turns out not to work, Claude takes over.
    async Task AtOnce(Quick q, string text, int mine) {
        softly = true; Note("at once"); string? bad = null; var said = "Done";
        if (q is Quick.Moves m) {
            aside.Add(text); foreach (var x in m.List) { Line = x.Say; Set(Stage.Acting); Watch.Shared.Mine(); var (ok, say) = await On.Back(() => Pc_.Do(x)); if (turn != mine) return; if (!ok) { bad = say; break; } said = say.Length > 0 ? say : x.Say; did.Add(x.Say); if (m.List.Count > 1) await Task.Delay(350); }
            if (bad == null && m.List[0].More) { await On.Back(() => { Hands.Settle(.9, 3); return 0; }); await Run(text, true, "(The search for this is already open or just opening, so don't search again. Start the best match now, no ad, and no playlist unless they asked for one. Then do whatever else is in the sentence.) ", true); return; }
            if (bad == null) { var l = m.List[^1]; if (m.List.Count == 1 && l.Shows) _ = WatchFor(text, mine); Line = said; Facts = ""; Remember(said); Set(Stage.Done); if (l.Answer && Speaks) Voice.Say(said); Rest(l.Answer ? 4 : 1.4); return; }
        } else {
            var l = q is Quick.Click c ? [new JsonObject { ["do"] = "click", ["n"] = c.N }] : ((Quick.Steps)q).List; said = q is Quick.Click d ? d.Name : "Done"; aside.Add(text); var r = await Plan(new() { ["steps"] = new JsonArray([.. l.Select(x => x.DeepClone())]), ["final"] = said }, mine); if (turn != mine) return; bad = r.StartsWith("Done") ? null : r;
        }
        if (bad == null) return; Note("at once didn't work"); if (aside.Count > 0) aside.RemoveAt(aside.Count - 1); Learn.Wrong(text, start); await Run(text, true, $"(I tried to do this at once in the quick way, but: {bad.Pre(200).ReplaceLineEndings(" ")}.) ", true);
    }
    /// Shortcuts such as "scroll down" are done blind. Whether anything happened is looked at right after.
    async Task WatchFor(string text, int mine) { int was = H.Screen; dud = ""; await On.Back(() => { Hands.Settle(.25, 1.6); H.Look(); return 0; }); if (H.Screen == was && turn == mine) { dud = Phrases.Plain(text); dudAt = Now; } }
    /// What you say next shows whether the last thing was right. That is how it learns.
    string Verdict(string text) {
        mending = false; if (trail.LastOrDefault() is not { } l || Now - l.At > TimeSpan.FromSeconds(60)) { Learn.Fine(); return ""; } var was = $"Before this they said “{l.Asked}” and you did: {(l.Did.Length == 0 ? $"nothing, you answered “{l.Said}”" : l.Did)}.";
        if (Learn.Corrects(text)) { mending = true; Memory.Wrong(Now); Learn.Wrong(l.Asked, start); Learn.Slipped("corrected", l.Asked, start, l.Did, text); return $"(They are probably correcting you. {was} Work out what they really meant, look closely at the screen and the picture, and put it right. Then call learn if that will help next time.) "; }
        var x = Aim.Words(Reflex.Tidy(text)); var y = Aim.Words(Reflex.Tidy(l.Asked)); if (Now - l.At < TimeSpan.FromSeconds(20) && x.Length > 2 && y.Length > 2 && Reflex.All(text) == null && x.Count(y.Contains) >= Math.Max(x.Length, y.Length) * .8) { mending = true; Learn.Wrong(l.Asked, start); Learn.Slipped("had to be said again", l.Asked, start, l.Did, text); return $"(They had to say this again, so it didn't work or it was the wrong thing. {was} Look closely and do it in another way.) "; }
        Learn.Fine(); return "";
    }

    // MARK: Claude

    static string Read(string name) { using var s = typeof(Helper).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name); using var r = new StreamReader(s, Encoding.UTF8); return r.ReadToEnd(); }
    public static string Rules { get { var name = Environment.UserName; var own = Prefs.Str("helperRules").Trim(); return Read("prompt.txt").Replace("{NAME}", name) + (Shared.Learn.Text is { Length: > 0 } l ? "\n\n" + l : "") + (own.Length > 0 ? "\n\nThe user's own rules. They never loosen what the app asks a yes for:\n" + own.Pre(4000) : ""); } }
    public static JsonArray Tools { get { var t = JsonNode.Parse(Read("tools.json"))!.AsArray(); var a = Agenda.Tool(); t.Insert(9, a.Parent == null ? a : a.DeepClone()); return t; } }
    void NewBrain() { brain?.Close(); brain = new(Rules, Tools, Call, t => Kit.Ui(() => Write(t)), Note) { Part = l => { int mine = turn; Kit.Ui(() => Part(l, mine)); } }; }
#if DEBUG
    internal void Test(string t) => Said(t);
    /// As if the talk key had been tapped, but the microphone stays closed.
    internal void Test(bool on) { live = on; Set(on ? Stage.Listening : Stage.Off); }
#endif
    public void Close() => brain?.Close();
    /// Rules or the model changed: a new conversation begins with the next request.
    public void NewRules() { if (Busy) { On.After(1, NewRules); return; } NewBrain(); Task.Run(() => brain!.Warm(Model)); }
    Task<JsonArray> Call(string name, JsonObject a) { var d = new TaskCompletionSource<JsonArray>(TaskCreationOptions.RunContinuationsAsynchronously); int mine = turn; Kit.Ui(async () => { try { d.TrySetResult(await Act(name, a, mine)); } catch (Exception e) { Note("tool: " + e.GetType().Name); d.TrySetResult(Brain.Say("That didn't work: " + e.Message.Pre(120))); } }); return d.Task; }
    /// Shows an answer while it is still being written.
    void Write(string t) { if (State is not (Stage.Thinking or Stage.Acting) || answer != null || planning || t.Trim().Length < 3 || Phrases.Dots(t)) return; var n = Blinkline.Note.Parts(t); if (n.Line.Trim('-', '–', '—', '.', ' ').Length < 2) return; hushed = false; Bubble.Shared.Say(n.Line, n.Facts, true); }
    /// The microphone is open and nobody said its name, so this may be talk in the room. Nothing pops up until Claude has decided that it is meant.
    bool hushed;
    async Task Send(string text, int mine, string? see, string extra = "", bool same = false, bool sure = false) {
        if (brain == null || !brain.Running && !brain.Blank || brain.Tired) NewBrain(); var b = brain!; see ??= Dry != null ? "" : await On.Back(H.Look); if (turn != mine) return; byte[]? pic = null; var map = "";
        if (Dry == null && (extra.Contains("correcting you") || extra.Contains("say this again") || see.Contains("(Little can be read here") || Phrases.Visual(text) || !same && Hands.Drawn(H.Url))) { pic = await On.Back(() => H.Picture()); if (turn != mine) return; if (pic != null) map = $"\n(The picture shows the whole screen. Where the numbered controls are in it, as number:x,y: {H.Places()})"; }
        var rule = !same && Learn.Taught(text) is { } l ? $"(They taught you about “{l.Said}”: {l.Means}. If that fits what is in front of them now, do exactly that. If it is about another place, do what the words mean here.) " : "";
        var quick = aside.Count == 0 || b.Blank ? "" : $"(Since your last answer, these were done at once without you: {string.Join(", ", aside.TakeLast(6).Select(x => $"“{x.Pre(120)}”"))}.)\n"; var open = !alone && Goal != null && Goal.Phase != Goal.Step.Working ? Goal.Open : ""; aside = []; unsure = false;
        var shy = passed.Length > 0 && Now - passedAt < TimeSpan.FromSeconds(45) && Phrases.Same(text, passed) ? "(They said this twice, so it is almost certainly for you. Do it or answer it.) " : ""; var noise = Risky ? ", and something is playing sound right now, which it can hear" : "";
        var free = sure || !live ? "" : $"\n(Hands-free: the microphone stays open, so it also hears other people, calls and videos{noise}. Act only when this is clearly said to you: a request or a question for a PC helper that fits this screen or what you two are doing. If it is not for you, use no tools and answer only with a dash.)";
        var page = Dry != null ? "" : "\n\n<screen>\n" + see + Watch.Shared.News + "\n</screen>\n" + Desk.Report(); bool blank = b.Blank; var (said, ok) = await b.Ask((blank ? Recent : "") + AgendaDesk.Shared.Text + open + quick + rule + shy + extra + text + free + page + map, pic, Model); if (flow is { Whole: false } f && f.Turn == mine) f.Break("The plan broke off."); if (turn == mine) await End(said, ok, mine);
    }
    async Task End(string said, bool ok, int mine) {
        async Task more(string n, string l = "Thinking") { again = true; Line = l; Set(Stage.Thinking); await Send(n, ++turn, null, same: true, sure: true); }
        bool working = Goal?.Phase == Goal.Step.Working; if (ok && !again && Phrases.Dots(said)) { await more("(They stopped there. Do what they most likely want, or ask one short question. No dots now.)"); return; }
        if (ok && said.Trim('-', '–', '—', '.', '…', ' ', '\n', '\r').Length == 0) {
            if (cut.Length > 0) { var t = cut; cut = ""; Heard = t; steps = 0; await more($"(That wasn't meant for you. Carry on with your task from where you were, and finish it: “{t}”)", "Carrying on"); again = false; return; }
            if (working) { Moved(); CarryOn(Why.Unfinished, mine); return; } if (!alone) mandates.Unheard(); passed = Heard; passedAt = Now; Heard = ""; Set(live ? Stage.Listening : Stage.Off); return;
        }
        cut = ""; passed = ""; var claim = Phrases.Plain(Phrases.Split(said).Show).Split(' ')[0];
        if (ok && steps == 0 && !again && !Explains && !Was && !working && (claim is "done" or "typed" or "sent" or "opened" or "clicked" or "minimized" or "maximized" or "closed" or "scheduled" or "searched" or "deleted" or "saved" or "moved" or "scrolled" or "added")) { Note("claimed without doing"); await more($"(You answered “{said.Pre(80)}”, but you used no tool, so nothing happened. Do it now with your tools.)"); return; }
        if (ok && !again && !alone && !did.Any(d => d.StartsWith("agenda") || d.StartsWith("keeps an eye")) && (Agenda.Promises(said) || Agenda.Denies(said) && AgendaDesk.Shared.Agenda.Open.Count > 0)) { await more($"(You answered “{said.Pre(120)}”. Compare that with <agenda>: only what is on it will happen, and what is on it you do know. If the user asked for something at a time, add it now with the tool agenda. If it is there already, answer from the list. If neither fits, answer without promising anything.)"); return; }
        bool own = Goal.Own(said) || mandates.Needless(said, alone) || mandates.Freed(alone) && Leave.Begs(said);
        if (ok && !again && !declined && Goal == null && !Explains && own) { Note("hands a step back"); await more($"(You answered “{said.Pre(120)}”. That is something you can do or decide yourself. Do it now with your tools, and every step after it, until the whole request is done. If it has several parts or waiting in it, call goal with action start first.)", "Carrying on"); return; }
        again = false; Lengthy(); working = Goal?.Phase == Goal.Step.Working; Win? chat = null;
        if (ok && Dry == null && !Explains && !declined && over != mine && (Goal == null ? !alone && (posted.turn == mine || Blinkline.Job.Leads(Heard)) : working)) { var h = posted.turn == mine ? posted.h : H.At.H; bool sent = posted.turn == mine; chat = await On.Back(() => Desk.All().FirstOrDefault(w => w.H == h) is { } w && Goal.Assistant(w.App, H.At.H == h ? H.Url : "") && (sent || Answered.Busy(H.Words(h, 6000)?.Split('\n').Reverse().ToList() ?? [])) ? w : null); if (turn != mine) return; }
        if (!ok && working && Halt.Of(said, NightDesk.Online, Now) is { } halt) { if (Goal!.Hold(halt, Now) is { } r) { EndGoal("I stopped here", r); return; } Note("pauses: " + Goal.Rest!.Say); Line = Goal.Rest.Say; Facts = "I go on by myself" + (halt.What == Halt.Kind.Net ? " when it is back" : " at " + Goal.Rest.Until.ToLocalTime().ToString("HH:mm")); Set(Stage.Done); Rest(3); CarryOn(Why.Back); return; }
        if (!ok && BrainText.Plain(said) is { Final: true } p) { if (working) { Goal!.Phase = Goal.Step.Held; waits = false; NightDesk.Shared.Ended(Goal.Id, false, Blinkline.Note.Parts(p.Text).Line); Keep(); } Fail(p.Text + (working ? "\nSay “go on” after that" : ""), false); return; }
        if (working) {
            var g = Goal!; Moved(); if (ok) g.Pauses = 0; bool needs = Goal.AsksYou(said) || Goal.Needs(said);
            if (ok && !needs && (g.Job.Done && !g.Job.Marks.Any(m => m.Skipped) || chat == null && g.Auto && g.Job.Marks.Count == 0 && g.Idle > 0 && !Goal.Busy(said))) { DropGoal(g.Job.Done ? Blinkline.Over.Finished(true) : Blinkline.Over.Gone); Finish(said, mine); return; }
            if (ok && !Explains && (own || Goal.Taste(said)) && g.Pushed < 2) { g.Tell("You asked the user to do or decide what you can do yourself: " + said); CarryOn(Why.Own, mine); return; }
            if (ok && needs) { g.Phase = Goal.Step.Held; waits = true; g.Tell("You asked the user: " + said); NightDesk.Shared.Asks(g.Id, said); Keep(); } else if (chat != null) { Awaits(chat, said, mine); return; } else { if (ok) g.Tell("You said: " + said); CarryOn(ok ? Why.Unfinished : Why.Broke, mine); return; }
        }
        if (chat != null && Goal == null && !Goal.AsksYou(said) && !Goal.Needs(said)) { if (Blinkline.Job.Leads(Heard)) { Fresh("the whole job they gave is done, and the other chat has nothing left open"); Awaits(chat, said, mine); return; } Watch.Shared.Add(new(chat.H, chat.App, "the answer", Now.AddHours(2)) { Reply = new(Now) }); }
        if (ok) Finish(said, mine); else Fail(BrainText.Plain(said)?.Text ?? said);
    }
    void Moved() { if (H.Screen != ended && did.Any(d => d.Length > 0)) Goal?.Gained(); ended = H.Screen; }
    /// The app itself waits for the answer of the other assistant.
    void Awaits(Win c, string said, int mine) { var g = Goal!; g.Tell("You said: " + said); g.Wait(c.App, "the answer", Answered.Then); coming++; Watch.Shared.Add(new(c.H, c.App, "the answer", Now.AddHours(4)) { Task = g.Id, Reply = new(Now, g.Peeks) }); did.Add("keeps an eye on " + c.App); Keep(); Finish(said, mine); }
    void Finish(string said, int mine) {
        if (turn != mine) return; asked = !softly && said.Contains('?') ? Now : null; var n = Blinkline.Note.Parts(said.Length == 0 ? "Done" : said); var (a, _) = Phrases.Split(said);
        if (!softly && tracing && trace.Count > 0 && asked == null && n.Facts.Length == 0 && said.Split(' ').Length < 7 && !Secret.Closed(H.Title)) Learn.Went(Heard, start, trace); if (mending) { Learn.Solved(string.Join(", ", did)); mending = false; }
        if (loose is { } s) { loose = asked == null ? null : loose; Memory.Close(s.goal.Id, asked == null ? Blinkline.Over.Gone : Blinkline.Over.Stuck("It asked you: " + said, false), Now); }
        Remember(steps == 0 ? Phrases.Whole(said) : Phrases.Split(said).Show); Line = n.Line; Facts = n.Facts; Set(Stage.Done); if (a.Length == 0 || !Speaks || softly) Voice.Chime(); else Voice.Say(a); Rest(1.5); if (brain is { Tired: true }) On.After(2, () => { if (!Busy) NewRules(); });
    }
    void Fail(string t, bool learn = true) { if (loose is { } s) { loose = null; Memory.Close(s.goal.Id, Blinkline.Over.Stuck(t, false), Now); } if (learn) Learn.Slipped("it couldn't do it", Heard, start, string.Join(", ", did), t); var n = Blinkline.Note.Parts(t.Length == 0 ? "That didn't work" : t); Line = n.Line; Facts = n.Facts; Set(Stage.Failed); Rest(3); }
    void Rest(double s) { int me = turn; On.After(s, () => { if (turn == me && State is Stage.Done or Stage.Failed && turn == me) { Heard = ""; Set(live ? Stage.Listening : Stage.Off); } }); }
    void Set(Stage s) {
        if (s != State) Note($"{s} step {steps}"); State = s; if (s != Stage.Thinking) hushed = false; bool busy = Busy; Senses.Shared.OwnEscape = busy || live || talking; if (s is Stage.Off or Stage.Listening or Stage.Done or Stage.Failed) Finger.Shared.Hide(); var b = Bubble.Shared;
        if (s is Stage.Thinking or Stage.Acting) { int me = turn; var l = Line; if (s == Stage.Acting) b.Through(true); On.After(b.IsVisible ? 0 : .5, () => { if (turn == me && State is Stage.Thinking or Stage.Acting && answer == null && !hushed) b.Work(Line); }); }
        else if (s == Stage.Asking) { var say = live && !Risky ? $"Say “{(kind == Guard.Kind.Pay ? "yes, pay" : "yes")}”{(Always ? "" : ", “yes to all”")} or “no”" : ""; b.Ask(Line, string.Join("\n", new[] { Facts, tip, say }.Where(x => x.Length > 0)), yes, !Always && !mandates.Freed(alone)); } else if (s is Stage.Done or Stage.Failed) b.Say(Line, Facts); else if (!b.Asking) { }
        Notch.Shared?.Status(s switch { Stage.Off => Goal == null ? "" : Goal.Label.Upto(48), Stage.Listening => Heard.Length > 0 ? Heard.Suf(60) : "Listening", _ => hushed && Heard.Length > 0 ? Heard.Suf(60) : Line.Upto(48) }, s switch { Stage.Listening => Mood.Curious, Stage.Thinking or Stage.Acting => Mood.Focused, Stage.Asking => Mood.Alert, Stage.Done => Mood.Happy, Stage.Failed => Mood.Sleepy, _ => Mood.Idle }); Changed?.Invoke();
    }
    bool Explains => Rx.Hit(@"^(how|where|why|kaise)\b|^(show|teach|tell) me how\b|\bkaise\b|कैसे", Reflex.Tidy(Heard)); bool Was => Rx.Hit(@"^(did|has|have|is|are|was|were|does|what|which|who|when)\b|\b(gaya|gayi|hua|hui)( hai)?( kya)?$", Reflex.Tidy(Heard));

    /// Says something by itself, for example that a download has finished.
    public void Announce(string l, string f) { Note("announces"); if (answer == null) Bubble.Shared.Say(l, f); Voice.Chime(); if (Speaks && !talking) Voice.Say(l); }
    /// You said something while it was working.
    void CutIn(string t) {
        var s = Phrases.Plain(t); if (s is "go on" or "continue" or "carry on" or "keep going" or "ok" or "okay") return; if (Phrases.Nudge(t) || Phrases.Same(t, Heard)) { Bubble.Shared.Say("Still on it", Line == "Thinking" ? "" : Line, true); return; }
        if (Permits(t, Now - yesAt < TimeSpan.FromSeconds(6)) && Leave.Only(Joined(t))) { mandates.Permit(Now); declined = false; Bubble.Shared.Say("OK, I won’t ask again", Leave.Promise, true); return; }
        if (s is "stop" or "stop it" or "stop that" or "cancel" or "cancel it" or "never mind" or "nevermind" or "leave it" or "ruko" or "ruk jao" or "bas" or "bas karo" or "band karo" or "रुको" or "बस") { Stop(); return; }
        if (Risky) return; mandates.Hear(t, null, false, true, Goal != null, true); if (Goal?.Phase == Goal.Step.Held && waits) Goal.Phase = Goal.Step.Working; Goal?.Tell("The user said: " + t); cut = cut.Length > 0 ? cut : Heard; alone = false; declined = false; Drop(); steps = 0; softly = false; okayed = null; tries.Clear(); trace.Clear(); tracing = false; Heard = t; Line = "Thinking"; Set(Stage.Thinking);
        _ = Send(t, turn, null, "(The user cut in while you were on the last request, so its last steps may be half done. If this corrects or adds to it, carry on from here with that in mind. If it is something new, do that instead. If it isn't meant for you, use no tools and answer only with a dash: your task then goes on.) ", true);
    }
    void Drop() { turn++; if (answer is { } a) { answer = null; a.TrySetResult(false); } brain?.Interrupt(); }
    /// Escape, the Stop button, or turning it off. Nothing more is clicked after this. keep: a new request takes its place, so an open task stays open.
    public void Stop(bool keep = false) {
        alone = false; if (!keep) { mandates.Stop(); cut = ""; if (Goal != null) DropGoal(Blinkline.Over.Left); if (loose is { } s) { loose = null; Memory.Close(s.goal.Id, Blinkline.Over.Left, Now); } } if (Busy && steps > 0) Learn.Slipped("stopped by the user", Heard, start, string.Join(", ", did));
        bool was = Busy; Drop(); Voice.Hush(); asked = null; if (!keep && was) { Line = "Stopped"; Facts = ""; Remember("Stopped"); Set(Stage.Done); Rest(1); }
    }

    // MARK: a task that goes on by itself, see Goal

    void Keep() { if (Goal != null) Memory.Keep(Goal.Keeps(), Now); Changed?.Invoke(); }
    /// What a longer task is about. After a question of its own, "the second one" alone would say nothing.
    string Whole => trail.LastOrDefault() is { } l && l.Said.Contains('?') && Now - l.At < TimeSpan.FromMinutes(5) && Heard.Split(' ').Length < 12 ? $"{l.Asked} (asked “{l.Said.Pre(120)}”, they said: {Heard})" : Heard;
    string Spoken => Goal?.Old == true ? alone ? "" : Heard : Heard + "\n" + (Goal?.Ask ?? "");
    /// A new task, with what the last one like it left behind. The words are for Claude.
    string Fresh(string until) { mandates.Begin(); var g = new Goal(Whole, until); if (loose is { } s) { g.Log = s.goal.Log; Memory.Close(s.goal.Id, Blinkline.Over.Gone, Now); loose = null; } var (log, hint) = Memory.Start(g.Id, g.Ask, g.Log, Now); g.Log = log; Goal = g; Keep(); return (g.Log.Text.Length == 0 ? "" : "\n" + g.Log.Text) + hint; }
    /// A request that needs many steps is kept open until it is really finished, also when Claude didn't think of that.
    void Lengthy() { if (Goal != null || over == turn || alone || declined || Explains || planning && final || !(Blinkline.Job.Long(Heard) || Blinkline.Job.Leads(Heard) || did.Count(d => d.Length > 0) >= 10)) return; Fresh("what they asked for is done, and the screen shows it"); Goal!.Auto = true; Note("this is a longer job"); }
    void Noted(Action<Log> f) { if (Goal?.Phase == Goal.Step.Working) { f(Goal.Log); Keep(); return; } if (Goal != null || Dry != null) return; var g = loose is { } l && l.heard == Heard ? l.goal : new Goal(Whole, "what they asked for is done"); f(g.Log); loose = (Heard, g); if (g.Log.Steps.Count > 2 || g.Log.About.Length > 0) Memory.Keep(g.Keeps(), Now); }
    void DropGoal(Over how) {
        mandates.End(); coming++; over = turn; waits = false; if (Goal is not { } g) return; NightDesk.Shared.Ended(g.Id, how.What == Blinkline.Over.Kind.Finished, how.What == Blinkline.Over.Kind.Stuck ? how.Why : how.What == Blinkline.Over.Kind.Finished ? "" : "You stopped it", how.Sure); Goal = null; Memory.Close(g.Id, how, Now); Watch.Shared.Drop(g.Id); Changed?.Invoke();
    }
    public void EndGoal(string say, string w = "", bool limit = false) { if (Goal is not { } g) return; DropGoal(w.Length == 0 ? Blinkline.Over.Gone : Blinkline.Over.Stuck(w, limit)); mandates.Stop(); Drop(); alone = false; Line = say; Facts = string.Join("\n", new[] { w, g.Story.LastOrDefault() ?? "" }.Where(x => x.Length > 0).Select(x => x.Pre(120))); Remember(say + ". " + Facts); Set(w.Length == 0 ? Stage.Done : Stage.Failed); if (Speaks) Voice.Say(say); Rest(3); }
    public void Resume() { if (Goal?.Phase == Goal.Step.Held) CarryOn(Why.Asked); }
    /// A job at a set time begins. The words were theirs when they gave it, so nothing is allowed now that they don't name.
    public void Job(Night n) {
        if (Goal != null || Busy || !Ready) { NightDesk.Shared.Ended(n.Id, false, "Another task was open"); return; } var z = TimeZoneInfo.Local; var g = new Goal(n.Ask, "what they asked for is done, and the screen shows it", Now, n.Id) { Phone = n.Phone }; g.Wait("the clock", "the time they set", n.Then(z)); Goal = g; mandates.Forget(); mandates.Hear(n.Free(z), null, n.Phone); mandates.Begin();
        if (mandates.Now is { Latest: true } m) Task.Run(() => { var l = FileDesk.Newest(m.Ends, m.Ask); Kit.Ui(() => { if (Goal?.Id == n.Id) mandates.Look([], null, l); }); }); Keep(); CarryOn(Why.Came);
    }
    void Over(Watch.Wait w, Why y) { if (w.Task is { } id) { if (Goal?.Id == id && Goal.Phase == Goal.Step.Waiting) { Note("the wait is over: " + y); CarryOn(y); } return; } Announce(y == Why.Came ? w.Say == "the answer" ? "It answered" : w.Then.Length > 0 ? w.Then : "It's ready" : y == Why.Hitch ? "Something went wrong" : "It didn't come", w.App); }
    /// Goes on with the open task as soon as that is in nobody's way: not while you talk, type or use the mouse, and not on a locked PC. mine: it is still its own turn.
    async void CarryOn(Why y, int? mine = null) {
        if (Goal is not { } g) return; int me = ++coming; bool told = false; await Task.Delay(y == Why.Broke ? 4000 : y == Why.Aside ? 3000 : 200);
        while (true) {
            if (me != coming || Goal?.Id != g.Id) return; if (!Ready) { EndGoal("I stopped here", "Blinky is off or not ready"); return; } if (y != Why.Asked && g.Over(Now)) { EndGoal("I stopped here", $"It took over {(int)Goal.Hours} hours"); return; }
            if (y == Why.Back && g.Rest is { } r && (r.Until > Now || r.Net && !NightDesk.Online)) { await Task.Delay(5000); continue; } bool ours = mine != null && mine == turn, free = answer == null && !talking && (ours || !Busy && Heard.Length == 0 | State != Stage.Listening);
            if (free && (y == Why.Asked || Dry != null || AgendaDesk.Still > 4 && !AgendaDesk.Locked || ours && AgendaDesk.Still > 1)) break; if (free && !ours && y == Why.Came && !told && !AgendaDesk.Locked) { told = true; Announce("It's there", "I go on when you pause"); } await Task.Delay(700);
        }
        var n = g.Go(y, Now); Keep(); if (!n.Goes) { EndGoal("I stopped here", n.Text, true); return; }
        NightDesk.Shared.GoesOn(g.Id); Note($"goes on by itself: {y}, round {g.Rounds}"); turn++; Heard = g.Ask; steps = idled = 0; if (y is Why.Back or Why.Asked or Why.Aside) tries.Clear(); okayed = null; did = []; lastTyped = ""; trace.Clear(); tracing = softly = mending = again = waits = declined = false; asked = null; cut = ""; alone = true;
        Bubble.Shared.Away(); Line = "Carrying on"; Set(Stage.Thinking); await Send(n.Text, turn, null, same: true, sure: true);
    }
}
