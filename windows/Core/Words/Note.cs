// Note: what the helper says, cut down to what fits. It is shown in one place only, the notch.
using System.Text;
namespace Blinkline;

public static class Note {
    /// Five lines at most, facts first: a long afterthought is left out.
    public static string Trim(string t) => string.Join("\n", t.Parts('\n').Take(5).Select(l => l.Trim(' ', '-', '•', '*')).Where((l, i) => i < 2 || l.Parts().Length < 10));
    /// The first line, and the facts under it.
    public static (string Line, string Facts) Parts(string t) { var l = t.Split('\n').Select(x => x.Bare()).Where(x => x != "").ToList(); return (l.FirstOrDefault() ?? "", Trim(string.Join("\n", l.Skip(1)))); }
    static readonly (string, string)[] asking = [("pay|buy|cost|order", "💳"), ("delete|trash|recycle|erase|undoable|replace", "🗑️"), ("send|post|publish|reply|mail", "✉️"), ("run|install|program|command", "⚙️"), ("allow|permission|agree", "🔐")], working = [("click|press|choos", "👆"), ("typ|writ|answering", "✍️"), ("open|start", "🚀"), ("search|find|web", "🔎"), ("read|look|check|page", "👀"), ("scroll", "📜"), ("wait", "⏳"), ("mov|copy|renam|file|drag", "📂"), ("still|carrying|trying", "💪")], telling = [("rain(?! chance)|drizzle|showers", "🌧️"), ("snow", "❄️"), ("thunder", "⛈️"), ("sunny|clear sky|°c|°f", "🌤️"), ("train", "🚆"), ("flight", "✈️"), ("timer|alarm|break", "⏱️"), ("meeting|calendar", "📅"), ("playing|song|music|muted|volume", "🎵"), ("mail|message|sent\\b", "✉️"), ("got it|learned|remember", "🧠"), ("voice", "🔊")];
    /// One small picture in front of the first line. It isn't part of the text, so it is never spoken, copied or sent.
    public static string Face(string line, string facts = "", bool asks = false, bool works = false) {
        if (line != "" && Rune.TryGetRuneAt(line, 0, out var c) && Picture(c.Value)) return ""; string l = line.ToLowerInvariant(), t = l + "\n" + facts.ToLowerInvariant();
        static bool Hit(string p, string s) => s.Has("\\b(" + p + ")"); static string? First((string, string)[] r, string s) { foreach (var (p, f) in r) if (Hit(p, s)) return f; return null; }
        if (asks) return First(asking, l) ?? "🤔";
        if (works) return First(working, l) ?? "💭";
        if (Hit("(can.t|couldn.t|cannot|didn.t|failed|not possible|stopped here|went wrong|no answer)\\b", l)) return "⚠️"; if (Hit("needs? your|needs you", l)) return "👋";
        return First(telling, t) ?? (Hit("(done|typed|opened|clicked|closed|saved|moved|scheduled|added|deleted|finished|copied|uploaded|on it|all set)\\b", l) || l.Contains("कर दिया") ? "✅" : l.EndsWith('?') ? "🤔" : "💡");
    }
    static readonly (int, int)[] pictures = [(0x231A, 0x231B), (0x23E9, 0x23EC), (0x23F0, 0x23F0), (0x23F3, 0x23F3), (0x25FD, 0x25FE), (0x2614, 0x2615), (0x2648, 0x2653), (0x267F, 0x267F), (0x2693, 0x2693), (0x26A1, 0x26A1), (0x26AA, 0x26AB), (0x26BD, 0x26BE), (0x26C4, 0x26C5), (0x26CE, 0x26CE), (0x26D4, 0x26D4), (0x26EA, 0x26EA), (0x26F2, 0x26F3), (0x26F5, 0x26F5), (0x26FA, 0x26FA), (0x26FD, 0x26FD), (0x2705, 0x2705), (0x270A, 0x270B), (0x2728, 0x2728), (0x274C, 0x274C), (0x274E, 0x274E), (0x2753, 0x2755), (0x2757, 0x2757), (0x2795, 0x2797), (0x27B0, 0x27B0), (0x27BF, 0x27BF), (0x2B1B, 0x2B1C), (0x2B50, 0x2B50), (0x2B55, 0x2B55), (0x1F004, 0x1F004), (0x1F0CF, 0x1F0CF), (0x1F18E, 0x1F18E), (0x1F191, 0x1F19A), (0x1F1E6, 0x1F1FF), (0x1F201, 0x1F251), (0x1F300, 0x1FAFF)];
    /// Is that a picture already?
    static bool Picture(int c) => pictures.Any(p => c >= p.Item1 && c <= p.Item2);
    /// How long it stays: long enough to read, then it goes away by itself.
    public static double Stay(string t) => Math.Min(11, Math.Max(2.4, 1.6 + Letters.Count(t) / 14.0));
}
