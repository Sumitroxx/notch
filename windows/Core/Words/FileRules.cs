// FileRules: which files may be found and touched, and what the search index is asked. Only names and paths here, the app does the rest.
// Files stay inside your own folders, hidden and private places are never touched.
using System.Globalization;
namespace Blinkline;

public static class FileRules {
    static readonly Dictionary<string, string> kinds = new() {
        ["image"] = "png jpg jpeg jpe jfif gif bmp webp heic heif tif tiff svg ico avif raw dng cr2 cr3 nef arw psd", ["pdf"] = "pdf", ["video"] = "mp4 mov m4v mkv avi wmv webm mpg mpeg mts m2ts 3gp flv", ["audio"] = "mp3 wav m4a aac flac ogg oga opus wma aiff aif mid midi amr",
        ["document"] = "doc docx docm dot dotx odt rtf txt md markdown pages pdf html htm tex log epub", ["spreadsheet"] = "xls xlsx xlsm xlsb ods csv tsv numbers", ["presentation"] = "ppt pptx pptm pps ppsx odp key" };
    public static readonly string[] Kinds = [.. kinds.Keys, "screenshot", "folder"];
    public static readonly IReadOnlyDictionary<string, int> Times = new Dictionary<string, int> { ["today"] = 0, ["yesterday"] = 1, ["week"] = 7, ["month"] = 31, ["year"] = 366 };
    static string[] Ends(string kind) => kinds.TryGetValue(kind == "screenshot" ? "image" : kind, out var e) ? e.Split(' ') : [];
    static string Base(string path) { int i = path.LastIndexOfAny(['\\', '/']); return path[(i + 1)..]; }
    /// The ending in small letters. Windows leaves dots and spaces at the end of a name away, so "a.exe. " is a.exe.
    static string End(string path) { var n = Base(path).TrimEnd('.', ' '); int i = n.LastIndexOf('.'); return i < 0 ? "" : n[(i + 1)..].ToLowerInvariant(); }
    /// The usual folder that is meant, or "home", or nil. Ask Windows where it is, because OneDrive may have moved it.
    public static string? Folder(string n) {
        var q = n.ToLowerInvariant().Bare(); if (q == "") return null; if (q.StartsWith("movie")) return "Videos";
        return ((string[])["Downloads", "Desktop", "Documents", "Pictures", "Videos", "Music"]).FirstOrDefault(f => f.ToLowerInvariant() is var l && (l.StartsWith(q) || q.StartsWith(l[..^1]))) ?? (q is "home" or "user folder" ? "home" : null);
    }

    // MARK: the search index

    static DateTimeOffset Since(string since, DateTimeOffset now) => new DateTimeOffset(now.Date, now.Offset).AddDays(-Times[since]);
    /// The question for the Windows search index, newest first. Words have to be in the name, or with inside: true in the text. Nothing but letters, digits, "-", "_" and "." of them gets in.
    /// folder: the full path to look in.
    public static string Query(IEnumerable<string> words, string kind, string since, string folder, DateTimeOffset now, bool inside = false) {
        var p = new List<string> { $"SCOPE='file:{folder.Replace('\\', '/').Replace("'", "''")}'" };
        foreach (var w in words.Take(6)) { var s = string.Concat(w.Where(c => Letters.Part(c) || "-_.".Contains(c))); if (s == "") continue; var like = $"System.FileName LIKE '%{s.Replace("_", "[_]")}%'"; p.Add(inside ? $"(CONTAINS(System.Search.Contents, '\"{s}*\"') OR {like})" : like); }
        if (kind == "folder") p.Add("System.ItemType = 'Directory'"); else if (Ends(kind) is { Length: > 0 } e) p.Add("(" + string.Join(" OR ", e.Select(x => $"System.FileExtension = '.{x}'")) + ")");
        if (kind == "screenshot") p.Add("(System.FileName LIKE '%screen%' OR System.ItemFolderNameDisplay = 'Screenshots')"); string Day(DateTimeOffset d) => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        if (Times.ContainsKey(since)) { var d = Day(Since(since, now)); p.Add($"(System.DateModified >= '{d}' OR System.DateCreated >= '{d}')"); }
        if (p.Count == 1) p.Add($"System.ItemType <> 'Directory' AND System.DateModified >= '{Day(Since("week", now))}'");
        return "SELECT TOP 800 System.ItemPathDisplay FROM SystemIndex WHERE " + string.Join(" AND ", p) + " ORDER BY System.DateModified DESC";
    }
    /// The same question for a file that isn't in the index yet. when: the later of changed and created.
    public static bool Fits(string path, bool isFolder, DateTimeOffset when, IEnumerable<string> words, string kind, string since, DateTimeOffset now) =>
        words.All(w => Base(path).Contains(w, StringComparison.OrdinalIgnoreCase)) && Fits(path, isFolder, kind) && (!Times.ContainsKey(since) || when > Since(since, now));
    public static bool Fits(string path, bool isFolder, string kind) => kind switch {
        "folder" => isFolder, "screenshot" => !isFolder && Ends(kind).Contains(End(path)) && path.Contains("screen", StringComparison.OrdinalIgnoreCase), _ => !kinds.ContainsKey(kind) || !isFolder && Ends(kind).Contains(End(path)) };
    /// What to try, one after the other, until something is found: all words in the name, all in the text, and then only the longest word.
    public static IEnumerable<(string[] Words, bool Inside)> Tries(string words) { var w = words.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries); yield return (w, false); if (w.Length > 0) yield return (w, true); if (w.Length > 1) yield return ([w.MaxBy(Letters.Count)!], false); }
    /// "My latest video": the app's own search, with nothing of the model in it. Only the kind and the folder you said. ends: what the page takes.
    public static (string Kind, string? Folder)? Latest(ISet<string> ends, string said) {
        var k = ends.Contains("mp4") ? "video" : ends.Contains("png") ? "image" : ends.Count == 1 && ends.Contains("pdf") ? "pdf" : null; if (k == null) return null;
        return (k, ((string[])["desktop", "downloads", "documents", "movies", "videos", "pictures"]).FirstOrDefault(said.ToLowerInvariant().Contains) is { } f ? Folder(f) : null);
    }

    // MARK: what is yours

    /// Endings of keys, sign-ins and stores of passwords.
    static readonly HashSet<string> closed = [.. "kdbx kdb kdbx~ pem p12 pfx ppk pvk jks keystore bks gpg pgp asc ovpn rdp agilekeychain opvault 1pux psafe3 wallet dit".Split(' ')];
    static readonly HashSet<string> shut = ["appdata", "application data", "local settings", "cookies", "node_modules", "user data", "login data", "login data for account", "web data", "key3.db", "key4.db", "logins.json", "cookies.sqlite", "wallet.dat", "$recycle.bin", "system volume information", "windowsapps"];
    /// The parts of a full path. Nil for one that leads somewhere else than it says: "..", "file.txt:hidden", or short names like APPDAT~1.
    static string[]? Segments(string p) {
        var s = p.Replace('/', '\\'); if (s.StartsWith(@"\\?\") || s.StartsWith(@"\\.\")) return null; var l = s.Split('\\'); int first = s.StartsWith(@"\\") ? 2 : 1;
        return l.Skip(first).Any(x => x == "" || x.TrimEnd('.', ' ') != x || x.Contains(':') || x.Any(char.IsControl) || x.Has(@"~\d+(\.|$)")) ? null : l;
    }
    /// Your own files only. home: your user folder. clouds: folders of Google Drive, Dropbox and the like, when they are somewhere else.
    /// presentation: is a file that ends in .key really one? Keynote files and private keys both end like that. See Keynote.
    public static bool Mine(string path, string home, IEnumerable<string>? clouds = null, Func<string, bool>? presentation = null) {
        if (Segments(path) is not { } p) return false; string[]? r = null;
        foreach (var root in (clouds ?? []).Prepend(home)) { if (root.Trim('/', '\\', ' ') == "") continue; var h = root.Replace('/', '\\').TrimEnd('\\').Split('\\'); if (p.Length > h.Length && p.Take(h.Length).SequenceEqual(h, StringComparer.OrdinalIgnoreCase)) { r = p[h.Length..]; break; } }
        if (r == null) return false;
        for (int i = 0; i < r.Length; i++) { var l = r[i].ToLowerInvariant(); if (l.StartsWith('.') || l == "_netrc" || l.StartsWith("ntuser.") || shut.Contains(l) || closed.Contains(End(l)) || l.Has(@"^id_(rsa|dsa|ecdsa|ed25519)|(^|[^a-z])credentials?([^a-z]|$)") || i < r.Length - 1 && l.EndsWith(".key")) return false; }
        return End(path) != "key" || presentation?.Invoke(path) == true;
    }
    /// A Keynote file is a zip, so its first two letters tell it from a private key. start: the first bytes of the file.
    public static bool Keynote(ReadOnlySpan<byte> start) => start.StartsWith("PK"u8);

    // MARK: doing something with one

    public static readonly string[] Actions = ["open", "show", "copy", "move", "rename", "trash", "undo"];
    static readonly HashSet<string> programs = [.. ("exe com scr pif bat cmd ps1 psm1 psd1 ps1xml psc1 vbs vbe vb js jse ws wsf wsh wsc sct hta msi msp mst msix msixbundle appx appxbundle appinstaller application appref-ms gadget cpl msc dll ocx sys drv inf reg lnk url website scf shb shs job chm hlp jar jnlp py pyw pyz rb pl sh bash zsh command tool action workflow terminal "
        + "iso img vhd vhdx cab diagcab dmg pkg mpkg app scpt scptd applescript mobileconfig webloc inetloc rdp xll xlam ppam wll ade adp mde settingcontent-ms search-ms library-ms searchconnector-ms theme themepack deskthemepack vsix nupkg air bin run deb rpm ahk au3").Split(' ')];
    /// Files that run or install something. They are only opened after you said yes.
    public static bool Runs(string path) => programs.Contains(End(path));
    /// The question before such a file is opened, or nil.
    public static string? Asks(string what, string path) => what == "open" && Runs(path) ? $"Open “{Base(path)}”? It can run or install something." : null;
    /// The name a file gets when you rename it, with its ending. Nil when Windows can't have that name.
    public static string? NewName(string to, string old) {
        var t = string.Concat(to.Trim().Replace('/', '-').Replace('\\', '-').Replace(':', '-').Where(c => !"*?\"<>|".Contains(c) && !char.IsControl(c) && char.GetUnicodeCategory(c) != UnicodeCategory.Format)).TrimEnd('.', ' ').TrimStart(' '); if (t == "" || t.StartsWith('.')) return null;
        var e = End(old); if (e != "" && End(t) != e) { var b = Base(old).TrimEnd('.', ' '); t += b[b.LastIndexOf('.')..]; }
        return t.Length > 200 || t.Has(@"^(con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³])\s*(\.|$)", true) ? null : t;
    }

    // MARK: telling about them

    public readonly record struct Hit(string Path, bool IsFolder, long Size, DateTimeOffset When);
    /// The newest first.
    public static List<Hit> Newest(IEnumerable<Hit> l, int most = 12) => [.. l.Take(800).OrderByDescending(h => h.When).Take(most)];
    public const string None = "No file fits. Try fewer or other words, another kind, or a longer time.";
    /// The list for Claude. The first one gets the number from. all: how many were found.
    public static string Listing(IReadOnlyList<Hit> l, int all, int from, string home, DateTimeOffset now) => l.Count == 0 ? None : (all > l.Count ? $"The newest {l.Count} of {all}:\n" : "") + string.Join("\n", l.Select((h, i) => $"f{from + i} {Line(h, home, now)}"));
    public static string Line(Hit h, string home, DateTimeOffset now) {
        var t = h.When.ToString("h:mm tt", CultureInfo.InvariantCulture); int ago = (now.Date - h.When.Date).Days; var day = ago == 0 ? "today " + t : ago == 1 ? "yesterday " + t : h.When.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        var p = h.Path.Replace('/', '\\'); int i = p.LastIndexOf('\\'); var at = i < 0 ? "" : p[..i]; var root = home.Replace('/', '\\').TrimEnd('\\'); if (at.Equals(root, StringComparison.OrdinalIgnoreCase)) at = "home"; else if (at.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) at = at[(root.Length + 1)..];
        return $"“{Base(p)}”{(h.IsFolder ? ", folder" : "")}, in {at}, {day}{(!h.IsFolder && h.Size > 0 ? ", " + Size(h.Size) : "")}";
    }
    /// "532 KB", "1.2 MB"
    public static string Size(long b) => b < 1000 ? $"{b} bytes" : b < 999_500 ? $"{b / 1e3:0} KB" : b < 999_950_000 ? string.Create(CultureInfo.InvariantCulture, $"{b / 1e6:0.#} MB") : string.Create(CultureInfo.InvariantCulture, $"{b / 1e9:0.##} GB");
}
