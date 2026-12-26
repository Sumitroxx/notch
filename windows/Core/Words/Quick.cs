// Quick: what is so clear that Claude isn't needed. Puts together your rules, habits, the screen and the everyday commands.
using System.Text.Json.Nodes;
namespace Blinkline;

public abstract record Quick {
    /// One click on the control with this number.
    public sealed record Click(int N, string Name) : Quick;
    public sealed record Moves(IReadOnlyList<Move> List) : Quick;
    /// The same steps that Claude would send, such as {"do": "key", "keys": "escape"}.
    public sealed record Steps(IReadOnlyList<JsonObject> List) : Quick;

    /// What is known about this moment. Items is nil while the screen hasn't been read.
    public sealed record Scene(Learn Learn, Reflex.World World) {
        public IReadOnlyList<Aim.Item>? Items { get; init; }
        /// Program, address and title of what is in front. Place: see Learn.Place.
        public string App { get; init; } = ""; public string Url { get; init; } = ""; public string Title { get; init; } = ""; public string Place { get; init; } = "";
        /// Still the same page as at the last look, though it hasn't been read again. Menu: one is open. Cut: not everything on the screen was read.
        public bool Steady { get; init; } public bool Menu { get; init; } public bool Cut { get; init; }
        /// The last thing that was done at once, for "again". Only when that was less than 40 seconds ago.
        public Quick? Last { get; init; }
        public bool Deck => Aim.Slides(App, Url, Title, Items);
    }
    static Steps Key(string k) => new([new() { ["do"] = "key", ["keys"] = k }]);
    /// other: what the second recognizer heard, if that is something else. Then it is only clear when both lead to exactly the same.
    public static Quick? Find(string t, Scene s, string? other = null) {
        if (other != null && s.Items == null) return null; Quick? Sense(string x) => Learn.Corrects(x) ? null : Ruled(s.Learn.Right(x), s);
        var q = Sense(t); return other == null || q == null ? q : Sense(other) is { } y && Alike(q, y) ? q : null;
    }
    /// Do both lead to the same thing? "Searching Google" and "Done" don't say what for, so they don't count.
    public static bool Alike(Quick a, Quick b) => (a, b) switch {
        (Click x, Click y) => x.N == y.N,
        (Steps x, Steps y) => x.List.Count == y.List.Count && x.List.Zip(y.List).All(p => JsonNode.DeepEquals(p.First, p.Second)),
        (Moves x, Moves y) => x.List.Count == y.List.Count && x.List.Zip(y.List).All(p => p.First.Say == p.Second.Say && (p.First.Shows || p.First.Say.StartsWith("Opening ") || p.First.Say.EndsWith('%'))),
        _ => false
    };
    static Quick? Ruled(string t, Scene s) {
        // Your own rule comes before everything else. Once it has been carried out here, it is done at once. Until then Claude does it, who knows the rule.
        // And when what it means is itself something clear, such as "go to the next slide", it is done at once from the first time on.
        if (s.Learn.Taught(t, s.Deck) is not { } r) return Direct(t, s);
        if ((s.Items ?? (s.Steady ? [] : null)) is { } i && s.Learn.Known(t, s.Place, i) is { } h) return new Steps(h);
        if (!Learn.Plainly(r.Said).SequenceEqual(Learn.Plainly(t))) return null;          // the words are only a part of the sentence, as in "say good morning to Riya": Claude decides, and it knows the rule
        var m = Learn.Core(r.Means); return s.Learn.Careful(t, s.Place) || Phrases.Plain(m) == Phrases.Plain(t) ? null : Direct(m, s);
    }
    static readonly HashSet<string> again = ["again", "once more", "one more time", "do it again", "do that again", "repeat", "repeat that", "phir se", "ek baar aur"];
    static Quick? Direct(string t, Scene s) {
        var l = s.Items; Click To(int n) => new(n, Letters.First(Aim.Head(l!.FirstOrDefault(i => i.N == n)?.Name ?? ""), 40));
        if (s.Learn.Careful(t, s.Place)) return null;                  // it went wrong here before
        if (Aim.Slide(t) is { } k && (l != null || s.Steady) && s.Deck) return Key(k);          // before the browser's own Back button, which would leave the presentation
        if (l == null && Aim.Single(t)) return null;                         // "back" or "save" may be a button here, so the screen has to be known first
        if (l != null && s.Menu && Aim.Shut(t)) return Key("escape");
        if (l != null && (Aim.Button(t, l) ?? Aim.Named(t, l)) is { } n) return To(n);
        if (Aim.Key(t) is { } e) return Key(e);
        if (s.Last != null && again.Contains(Phrases.Plain(t))) return s.Last;
        if (l != null && Aim.Sure(t, l) is { } b) return To(b);          // the button Notes, not the app Notes
        if (Reflex.All(t, s.World) is { } m) {
            if (m.Any(x => x.Loose)) { if (l == null) return null; if (Aim.Pick(t, l, s.Cut) is { } p) return To(p); if (Aim.Maybe(t, l)) return null; }          // "open Atlas" with three Atlass on the screen isn't the app Atlas agile board
            return m[0].Say is "Top" or "Bottom" && s.Deck ? null : new Moves(m);          // in a list of slides those keys would move the slide itself
        }
        if (l == null) return null; if (s.Learn.Known(t, s.Place, l) is { } h) return new Steps(h); return Aim.Pick(t, l, s.Cut) is { } c ? To(c) : null;
    }
}
