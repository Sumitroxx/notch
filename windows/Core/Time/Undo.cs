// Undo: what was moved, renamed or put in the Recycle Bin, so a whole tidy-up can be taken back, also after a restart. For seven days, in a file in your own profile.
// The files themselves are moved by what the app hands in, so the self test can use files of its own.
using System.Text.Json.Serialization;
using Files = Blinkline.Keep;
namespace Blinkline;

public sealed class Undo {
    public sealed record Move([property: JsonRequired] string From, [property: JsonRequired] string To, string Job, [property: JsonRequired] DateTimeOffset At);
    [JsonInclude] public List<Move> List { get; private set; } = []; public const double Days = 7; public const int Most = 500;
    /// Is there a file or a folder?
    [JsonIgnore] public Func<string, bool> There = p => File.Exists(p) || Directory.Exists(p);
    /// Puts it from here to there and never over another one. False: it didn't work.
    [JsonIgnore] public Func<string, string, bool> Put = (a, b) => { try { if (Directory.Exists(a)) Directory.Move(a, b); else File.Move(a, b, false); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; } };
    public Undo Copy() => new() { List = [.. List], There = There, Put = Put };
    public static Undo Load(string p, DateTimeOffset now) { var u = new Undo(); if (Files.Read(p) is { Data: { } d } && Files.Parse(d) is { ValueKind: System.Text.Json.JsonValueKind.Object } j && Files.Each<Move>(j, "list", out var l, out _)) u.List = [.. l.Where(m => (now - m.At).TotalDays <= Days)]; return u; }
    public bool Save(string p) => Files.Write(Files.Bytes(this), p);
    /// job: names the request it belongs to.
    public void Note(string from, string to, string job, DateTimeOffset now) { List.Add(new(from, to, job, now)); if (List.Count > Most) List.RemoveAt(0); }
    /// Within the same request only the last change. From a later request the whole job, last one first. Nothing is overwritten.
    public (bool ok, string say) Back(string job) {
        if (List.Count == 0) return (false, "There is nothing to undo."); var l = List[^1]; int n = 0; var stay = new List<Move>();
        static string name(string p) => p.TrimEnd('/', '\\').Split('/', '\\')[^1];
        int part = l.Job == job ? 1 : Enumerable.Reverse(List).TakeWhile(x => x.Job == l.Job).Count();
        foreach (var x in Enumerable.Reverse(List).Take(part).ToList()) if (!There(x.From) && Put(x.To, x.From)) n++; else stay.Add(x); List.RemoveRange(List.Count - part, part);
        var bad = string.Join(", ", stay.Take(5).Select(x => $"“{name(x.From)}”"));
        return (n > 0, n == 0 ? $"It couldn't be put back: {bad}" : (part == 1 ? $"“{name(l.From)}” is back where it was." : $"{n} of {part} files are back where they were.") + (stay.Count == 0 ? "" : $" Not {bad}."));
    }
}
