// Watch: keeps an eye on windows for the helper: words that appear or go away, another assistant that answers, and what popped up by itself.
namespace Blinkline;

public sealed class Watch {
    public static readonly Watch Shared = new();
    /// Reply: another assistant is at work there, and it is over when that has answered. Otherwise some words have to appear or to go away.
    public sealed class Wait(nint h, string app, string say, DateTimeOffset until) { public nint H = h; public string App = app, Say = say, Then = ""; public DateTimeOffset Until = until; public readonly DateTimeOffset Begun = DateTimeOffset.Now; public Guid? Task; public Answered? Reply; public Stay? Words; public Where? Place; }
    readonly List<Wait> waits = []; readonly Lock gate = new(); bool on; readonly List<(DateTime at, string what)> events = []; HashSet<nint> known = []; DateTime mine;
    /// The wait is over, and why. A few words from the window go along.
    public Action<Wait, Why>? Over; public Action<string>? Note;
    public bool Any { get { lock (gate) return waits.Count > 0; } } public List<string> List { get { lock (gate) return [.. waits.Select(w => $"{w.App}: {w.Say}")]; } }
    public void Add(Wait w) { lock (gate) { waits.RemoveAll(x => x.H == w.H && x.Say == w.Say || w.Task != null && x.Task == w.Task); waits.Add(w); while (waits.Count > 6) waits.RemoveAt(0); } Start(); }
    public void Drop(Guid task) { lock (gate) waits.RemoveAll(w => w.Task == task); } public void Clear() { lock (gate) waits.Clear(); }
    /// The helper is doing something now, so what opens in the next moments is no surprise.
    public void Mine() => mine = DateTime.Now;
    public string News { get { lock (gate) { events.RemoveAll(e => DateTime.Now - e.at > TimeSpan.FromSeconds(60)); return events.Count == 0 ? "" : "\nJust happened by itself: " + string.Join("; ", events.Select(e => $"{e.what} ({(int)(DateTime.Now - e.at).TotalSeconds} s ago)")); } } }
    public void Start() { lock (gate) { if (on) return; on = true; } var t = new Thread(Run) { IsBackground = true, Name = "watch", Priority = ThreadPriority.BelowNormal }; t.Start(); }
    void Run() {
        int n = 0; while (true) {
            Thread.Sleep(1000); n++; try {
                var now = Desk.All(); var hs = now.Select(w => w.H).ToHashSet(); if (known.Count > 0 && DateTime.Now - mine > TimeSpan.FromSeconds(4) && !Senses.Shared.Yours) foreach (var w in now) if (!known.Contains(w.H) && Guard.Enter(w.Program, w.Title) == Guard.Say.Fine) lock (gate) { events.Add((DateTime.Now, $"a window opened: {w.App} “{Secret.Hide(w.Title).Pre(60)}”")); if (events.Count > 5) events.RemoveAt(0); } known = hs;
                List<Wait> l; lock (gate) l = [.. waits]; foreach (var w in l) if (n % (DateTimeOffset.Now - w.Begun > TimeSpan.FromMinutes(3) ? 5 : 2) == 0) Look(w);
            } catch (Exception e) { Note?.Invoke("watching: " + e.Message); }
        }
    }
    void End(Wait w, Why y) { lock (gate) if (!waits.Remove(w)) return; Over?.Invoke(w, y); }
    void Look(Wait w) {
        var now = DateTimeOffset.Now; if (!Native.IsWindow(w.H) || Hands.Enter(w.H) != Guard.Say.Fine) { End(w, Why.Closed); return; }
        if (now > w.Until) { if (w.Words is { } s && s.Moving(now, w.Until)) { } else { End(w, w.Words?.Ends(now) ?? Why.Late); return; } }
        var t = Native.IsIconic(w.H) ? null : Hands.Shared.Words(w.H, 24000); if (t is { Length: < 3 }) t = null; Why? y = w.Reply != null ? w.Reply.Look(t?.Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse().ToList(), now) : w.Words?.Look(t, now); if (y is { } r && (w.Task != null || r != Why.Peek)) End(w, r);
    }
}
