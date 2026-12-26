// Hands: how the helper sees and uses other apps. It reads the front window through UI Automation, the way a screen reader does,
// can take a picture when that isn't enough, and clicks, types and scrolls. Every action passes Guard first.
using System.IO; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Text; using Interop.UIAutomationClient;
namespace Blinkline;

/// One control on screen, with the number the helper uses for it.
public record Thing(int N, IUIAutomationElement El, string Role, string Name, Box Frame, bool Secure, bool Selected = false, string Value = "");
/// Where the last look was. All of it changes at once, so nobody sees half of the old place and half of the new one.
public record Where(nint H, uint Pid, string App, string Bundle, string Url, string Title, Box Window, bool Dialog);
public record Spot(Thing? Thing, double X = 0, double Y = 0);
public enum Wrote { Yes, Unsure, No, Moved }

public sealed class Hands {
    /// Made on a background thread: what is made on the thread of the windows can't be used from the others.
    public static readonly Hands Shared = Task.Run(() => new Hands()).GetAwaiter().GetResult();
    readonly CUIAutomation8 ui = new(); readonly IUIAutomationCacheRequest ask; readonly IUIAutomationCondition shown; readonly Lock gate = new(), reading = new();
    Where here = new(0, 0, "", "", "", "", default, false); Dictionary<int, Thing> all = [], latest = []; (double scale, double x, double y)? photo; List<Box> veil = [];
    readonly Dictionary<string, int> numbers = []; readonly HashSet<string> covered = []; int lastNumber; public int Round { get; private set; } public int Screen { get; private set; } public DateTime LookedAt { get; private set; }
    Hands() {
        try { ui.ConnectionTimeout = 1500; ui.TransactionTimeout = 4000; } catch { }          // an app that hangs is not waited for
        ask = ui.CreateCacheRequest(); foreach (var p in new[] { 30000, 30001, 30003, 30005, 30008, 30009, 30010, 30011, 30012, 30013, 30019, 30022, 30045, 30046, 30079, 30086, 30101, 30159 }) try { ask.AddProperty(p); } catch { }
        try { shown = ui.CreateAndCondition(ui.ControlViewCondition, ui.CreatePropertyCondition(30022, false)); } catch (NotImplementedException) { shown = ui.ControlViewCondition; }          // Wine, for tests
    }
    /// May it look at and work in this window?
    public static Guard.Say Enter(nint h) => Guard.Enter(Native.Behind(h), Native.Title(h));
    public Where At { get { lock (gate) return here; } }
    public string App => At.App; public string Bundle => At.Bundle; public string Url => At.Url; public string Title => At.Title;
    List<Thing> Things { get { lock (gate) return [.. latest.Values]; } }
    static readonly uint me = (uint)Environment.ProcessId;
    /// The window that is in front, leaving out the app's own.
    public static nint Front { get { var h = Native.GetForegroundWindow(); return h != 0 && Native.Pid(h) != me ? h : Desk.All().FirstOrDefault(w => !w.Small)?.H ?? 0; } }
    /// Is it still the same window as at the last look?
    public bool Same { get { var w = At; return w.H != 0 && Front == w.H; } }

    // MARK: looking
    static readonly Dictionary<int, string> kinds = new() { [50000] = "button", [50002] = "checkbox", [50003] = "menu button", [50004] = "text field", [50005] = "link", [50007] = "row", [50011] = "menu item", [50013] = "option", [50015] = "slider", [50016] = "text field", [50019] = "tab", [50024] = "row", [50029] = "row", [50031] = "menu button", [50035] = "button" };
    static string S(IUIAutomationElement e, int p, bool live = false) { try { return (live ? e.GetCurrentPropertyValueEx(p, 0) : e.GetCachedPropertyValueEx(p, 0)) as string ?? ""; } catch { return ""; } }
    static bool B(IUIAutomationElement e, int p, bool live = false) { try { return (live ? e.GetCurrentPropertyValueEx(p, 0) : e.GetCachedPropertyValueEx(p, 0)) is true; } catch { return false; } }
    static int I(IUIAutomationElement e, int p, bool live = false) { try { return (live ? e.GetCurrentPropertyValueEx(p, 0) : e.GetCachedPropertyValueEx(p, 0)) is int i ? i : 0; } catch { return 0; } }
    static Box R(IUIAutomationElement e, bool live = false) { try { var r = live ? e.CurrentBoundingRectangle : e.CachedBoundingRectangle; return new(r.left, r.top, r.right - r.left, r.bottom - r.top); } catch { return default; } }
    static string Id(IUIAutomationElement e) { try { if (e.GetRuntimeId() is int[] { Length: > 0 } a) return string.Join('.', a); } catch { } try { if (e.GetCachedPropertyValueEx(30000, 0) is int[] { Length: > 0 } c) return string.Join('.', c); } catch { } return ""; }
    /// Every control keeps the number it got first, and a number is never given to anything else. So a plan made a moment ago can't end up on a different button.
    int Number(string id) { if (id.Length == 0) return ++lastNumber; if (numbers.TryGetValue(id, out var n)) return n; if (numbers.Count > 60000) numbers.Clear(); return numbers[id] = ++lastNumber; }
    static string One(string s) => Text.Tidy(s).Replace("\r", "").Replace('\n', ' ');

    /// The front window as text: what it is, its controls with a number each, and the words between them.
    public string Look() {
        lock (reading) {
            var h = Front; if (h == 0) { lock (gate) { here = new(0, 0, "", "", "", "", default, false); latest = []; } return "No app is in front." + Desk.Report(); }
            var pid = Native.Pid(h); var prog = Native.Behind(h); var app = Desk.AppName(pid, h); var title = Native.Title(h); var frame = Native.Frame(h);
            void Closed() { lock (gate) { here = new(h, pid, app, prog, "", title, frame, false); latest = []; all = []; veil = []; } LookedAt = DateTime.Now; Round++; }
            if (Guard.Enter(prog, title) is Guard.Say.Never) { Closed(); return Guard.Asking(prog, title) ? "A question of Windows itself is in front, for example about a permission. Only the user can answer it. Do nothing. Tell them in a few words that Windows is asking something." : $"App in front: {app}. It holds passwords, so it is off limits and its contents are not shown."; }
            if (Native.IsHungAppWindow(h)) { Closed(); return $"App in front: {app}\nIt isn't answering right now, so its window can't be read. It may be busy or have hung." + Desk.Report(); }
            string body = "", url = ""; bool dialog = false; int n = 0; List<Box> hidden = []; Dictionary<int, Thing> found = []; List<(string l, Box f)> lines = [];
            for (int go = 0; go < 7; go++) { (lines, url, dialog, n, found, hidden) = Read(h, prog, title, frame); if (n >= 4 || go > 2 && !Browser(prog)) break; Thread.Sleep(250); }          // a page may still be loading, and browsers describe theirs only once somebody asks
            if (Secret.Vault(url)) { Closed(); return $"App in front: {app}. This page holds passwords, so it is off limits and its contents are not shown."; }
            var place = here.H == h && here.Url.Split('?', '#')[0] == url.Split('?', '#')[0];
            // Cards, accounts, codes, keys and passwords never leave the PC. Where one stands is painted over in pictures too.
            var o = new StringBuilder(); bool near = false; foreach (var (l, f) in lines) { var s = Secret.Hide(l); if (s != l) hidden.Add(f); o.Append(o.Length > 0 ? "\n" : "").Append(s); _ = near; } body = Secret.Hide(o.ToString());
            lock (gate) { here = new(h, pid, app, prog, url, title, frame, dialog); latest = found; if (place) foreach (var (k, v) in found) all[k] = v; else all = new(found); veil = hidden; }
            Screen = (app + Calm(body)).GetHashCode(); Round++; LookedAt = DateTime.Now; Kept(url.Length > 0 ? Host(url) : prog, body);
            if (Selected() is { } t) body += $"\nSelected text: “{Secret.Hide(t)}”"; body += Desk.Report() + Watch.Shared.News; body += Bar();
            if (Native.GetCursorPos(out var p)) { var u = Under(p.X, p.Y); if (u.name.Length > 0) body += $"\nThe user's pointer is on: {u.role} \"{Secret.Hide(u.name).Pre(60)}\""; }
            if (Native.Above(pid)) body += "\n(This window runs as administrator, so Windows lets no click or key through to it. Tell the user when that is in the way.)";
            return $"App in front: {app}\n" + Guard.Quoted(body) + (n < 4 ? "\n(Little can be read here. Use look with picture: true.)" : "");
        }
    }
    static bool Browser(string p) => Rx.Hit("^(chrome|msedge|brave|firefox|opera|vivaldi|arc|chromium|zen|thorium)$", p);
    public static string Host(string u) => Uri.TryCreate(u, UriKind.Absolute, out var x) ? x.Host : "";
    /// What changes by itself all the time, such as a clock, says nothing about whether a step worked.
    static string Calm(string s) => Rx.Swap(s, @"\[\d+\] |\b\d+(:\d\d)+\b|\b[\d.,]+ ?[KMB]? ?(views?|likes?|comments?|seconds?|secs?|minutes?|mins?|hours?|watching|online)\b|\b(just now|typing…?|typing\.\.\.)", "", true);
    /// The window, and before it every menu and small window of the same app that lies over it.
    IEnumerable<(nint h, bool menu)> Parts(nint main) {
        var pid = Native.Pid(main); List<(nint, bool)> over = []; Native.EnumWindows((h, _) => { if (h == main) return false; if (Native.Pid(h) == pid && Native.IsWindowVisible(h) && !Native.Cloaked(h)) { var c = Native.Class(h); var f = Native.Frame(h); if (f.W > 40 && f.H > 20 && (c == "#32768" || Native.GetAncestor(h, 3) == main && !Rx.Hit("tooltip|shadow|ime", c))) over.Add((h, c == "#32768" || Rx.Hit("popup|menu|dropdown", c))); } return true; }, 0); return over;
    }
    (List<(string, Box)>, string url, bool dialog, int n, Dictionary<int, Thing>, List<Box>) Read(nint h, string prog, string title, Box window) {
        List<(string, Box)> lines = [($"Window: \"{title.Pre(90)}\"" + (Desk.Number(h) is { } k ? $" (w{k})" : ""), default)]; Dictionary<int, Thing> found = []; List<Box> hidden = []; string url = ""; int n = 0, letters = 0; bool dialog = Native.Class(h) == "#32770";
        void Walk(nint part, Box edge, bool menu) {
            IUIAutomationElementArray? l; try { var root = ui.ElementFromHandle(part); l = root.FindAllBuildCache(TreeScope.TreeScope_Descendants, shown, ask); } catch (Exception x) { Watch.Shared.Note?.Invoke("a window could not be read: " + x.GetType().Name); return; } int count; try { count = Math.Min(l.Length, 4000); } catch { return; }
            Box held = default; string heldName = ""; int size = 0, buttons = 0; List<string> small = [];
            for (int i = 0; i < count && size < 26000; i++) {
                IUIAutomationElement e; try { e = l.GetElement(i); } catch { continue; } int type = I(e, 30003); var f = R(e); var name = One(S(e, 30005)); var value = S(e, 30045);
                if (type == 50030 && value.Contains("://")) { if (url.Length == 0) { url = value; lines.Insert(1, ("Page: " + Host(url) + (Uri.TryCreate(url, UriKind.Absolute, out var x) ? x.AbsolutePath.Pre(60) : ""), default)); } continue; }
                if (f.W < 2 || f.H < 2 || !f.Meets(edge)) continue; bool cls = false;
                if (type == 50032 && S(e, 30012) != "" || type == 50033 && B(e, 30159)) cls = true; if (cls && name.Length > 0) { dialog = true; lines.Add(($"Pop-up “{name.Pre(60)}”{Pos(f, window)}:", f)); }
                var kind = kinds.GetValueOrDefault(type) ?? (type == 50030 && B(e, 30009) && !B(e, 30046) && url.Length == 0 ? "text box" : null); if (type is 50004 or 50030 && (f.H > 60 || Rx.Hit("message|compose|reply|comment|body|chat|prompt|write", name))) kind = kind == null ? null : "text box";
                if (kind != null) {
                    if (!B(e, 30010)) continue; var id = Id(e); bool secure = B(e, 30019), own = !secure && kind.StartsWith("text") && (covered.Contains(id) || Secret.Field(name)); if (secure) covered.Add(id);          // a password field that shows its content for a moment stays private
                    if (name.Length == 0 && kind is "row" or "link") name = Inside(l, i, count, f); if (name.Length == 0) name = One(S(e, 30013)); if (name.Length == 0 && kind is "row" || name.Length == 0 && kind == "button" && f.W > 400) continue; name = name.Pre(110);
                    // The three buttons at the top act on the whole window, unlike a "Close" somewhere inside it.
                    if (kind == "button" && Rx.Hit("^(close|minimi[sz]e|maximi[sz]e|restore)$", name) && f.Y < window.Y + 60 && f.X > window.Right - 200) name += " this whole window" + (Desk.Number(h) is { } w ? $" (w{w})" : "");
                    int no = Number(id); bool sel = B(e, 30079), cursor = B(e, 30008); found[no] = new(no, e, kind, name, f, secure, sel, secure || own ? "" : value); n++; if (own && value.Length > 0) hidden.Add(f); held = f; heldName = name;
                    if (kind is "button" or "menu button" or "option" or "tab" or "checkbox" && f.MidY < window.Y + window.H * .24 && ++buttons > 40) { small.Add($"[{no}] {name.Pre(26)}"); continue; }
                    var s = $"[{no}] {kind}" + (name.Length > 0 ? $" \"{name}\"" : "") + Pos(f, window);
                    if (secure) s += " (password, off limits)"; else if (own) s += " (private, its content stays on the PC)"; else if (kind.StartsWith("text") && value.Length > 0) { var t = value.Replace("\r", "").Replace('\n', '⏎'); s += $" = \"{(t.Length > 700 ? t.Pre(450) + " … " + t.Suf(200) : t)}\""; }
                    else if (kind is "checkbox" or "switch") s += " = " + I(e, 30086); else if (kind == "slider" && value.Length > 0) s += " = " + value; else if (kind == "menu button" && value.Length > 0) s += $" = \"{One(value).Pre(60)}\"";
                    if (cursor) s += " (cursor here)"; if (sel) s += " (selected)"; lines.Add((s, f)); size += s.Length;
                } else if (type is 50020 or 50034 && name.Length > 1 || type == 50006 && name.Length > 3) {
                    if (held.W > 0 && held.Has(f.MidX, f.MidY) && heldName.Contains(name.Pre(40))) continue; if (lines.Count > 0 && lines[^1].Item1 == "- " + name) continue; var s = "- " + (type == 50006 ? "(picture) " : "") + name.Pre(letters > 3500 ? 60 : 200); letters += s.Length; size += s.Length; lines.Add((s, f)); if (letters > 40) n++;
                }
            }
            if (small.Count > 0) lines.Add(("More buttons in the bar: " + string.Join(", ", small.Take(60)), default)); if (size >= 26000) lines.Add(("(There is more in this window than fits here. Scroll, or use read for all of the text.)", default));
        }
        foreach (var (p, menu) in Parts(h).ToList()) { var f = Native.Frame(p); int at = lines.Count; lines.Add(((menu ? "A menu is open here" : $"Pop-up “{Native.Title(p).Pre(60)}”") + Pos(f, window) + (menu ? ". Choose from it, or press escape to close it:" : ":"), f)); Walk(p, f, menu); if (lines.Count == at + 1) lines.RemoveAt(at); else { lines.Add((menu ? "(end of the menu)" : "(end of the pop-up)", default)); if (!menu) dialog = true; } }
        Walk(h, window, false); return (lines, url, dialog, n, found, hidden);
    }
    /// The words inside a row or a link that has no name of its own.
    static string Inside(IUIAutomationElementArray l, int i, int count, Box f) { var s = ""; for (int j = i + 1; j < Math.Min(count, i + 14) && s.Length < 90; j++) { var e = l.GetElement(j); var g = R(e); if (!f.Has(g.MidX, g.MidY)) break; var t = One(S(e, 30005)); if (t.Length > 0 && !s.Contains(t)) s += (s.Length > 0 ? ", " : "") + t; } return s; }
    /// Where it is in the window, in percent from the left and from the top.
    static string Pos(Box f, Box w) => w.W < 10 || w.H < 10 ? "" : $" @{Math.Clamp((int)((f.MidX - w.X) / w.W * 100), 0, 99)},{Math.Clamp((int)((f.MidY - w.Y) / w.H * 100), 0, 99)}";
    /// The taskbar in one line, with numbers that can be clicked.
    string Bar() {
        try {
            var t = Native.FindWindowW("Shell_TrayWnd", null); if (t == 0) return ""; var l = ui.ElementFromHandle(t).FindAllBuildCache(TreeScope.TreeScope_Descendants, ui.CreatePropertyCondition(30003, 50000), ask); List<string> o = [];
            for (int i = 0; i < Math.Min(l.Length, 40); i++) { var e = l.GetElement(i); var n = One(S(e, 30005)); if (n.Length == 0) continue; int no = Number(Id(e)); var x = new Thing(no, e, "taskbar item", n.Pre(40), R(e), false); lock (gate) { all[no] = x; latest[no] = x; } o.Add($"[{no}] {n.Pre(24)}"); } return o.Count == 0 ? "" : "\nTaskbar: " + string.Join(", ", o);
        } catch { return ""; }
    }
    /// What was read lately and where, in memory only, so that a link can't carry it out unseen.
    readonly List<(string place, string text, DateTime at)> reads = [];
    void Kept(string place, string t) { lock (gate) { reads.RemoveAll(r => DateTime.Now - r.at > TimeSpan.FromMinutes(30)); reads.Add((place, t.Pre(60000), DateTime.Now)); if (reads.Count > 16) reads.RemoveAt(0); } }
    public List<string> ReadBesides(string place) { lock (gate) return [.. reads.Where(r => r.place != place).Select(r => r.text)]; }
    IUIAutomationElement? Cursor { get { try { return ui.GetFocusedElement(); } catch { return null; } } }
    static T? Pattern<T>(IUIAutomationElement e, int id) where T : class { try { return e.GetCurrentPattern(id) as T; } catch { return null; } }
    /// The text you have marked, which is what "this" often means.
    string? Selected() { try { if (Cursor is not { } c || B(c, 30019, true) || Secret.Field(S(c, 30005, true)) || Pattern<IUIAutomationTextPattern>(c, 10014) is not { } p) return null; var l = p.GetSelection(); if (l == null || l.Length == 0) return null; var t = l.GetElement(0).GetText(4000).Trim(); if (t.Length < 2) return null; t = t.Replace("\r", "").Replace('\n', '⏎'); return t.Length > 700 ? t.Pre(500) + " … " + t.Suf(150) : t; } catch { return null; } }
    /// The controls on the screen for Aim.
    public List<Aim.Item> Items { get { var w = At.Window; return [.. Things.Where(t => !t.Secure && t.Role != "taskbar item").OrderBy(t => t.N).Select(t => new Aim.Item(t.N, t.Name, t.Role, t.Frame.X, t.Frame.Y, t.Frame.W, t.Frame.H))]; } }
    /// Short names on the screen, such as people, chats and buttons, for the speech recognizer.
    public List<string> Names => [.. Things.OrderByDescending(t => t.N).Select(t => t.Name.Split(',', '|', '·', '•', '(')[0].Trim()).Where(s => s.Length is > 2 and < 30 && s.Split(' ').Length <= 3 && char.IsUpper(s[0]) && !s.Any(char.IsDigit)).Distinct().Take(40)];
    public static bool Drawn(string url) => Rx.Hit(@"docs\.google\.com/(presentation|document|spreadsheets)|figma\.com/|canva\.com/design|miro\.com/app|officeapps\.live\.com|onedrive\.live\.com/(edit|view)|sharepoint\.com/.*(/:[pxwb]:/|doc\.aspx|\.(pptx?|xlsx?|docx?)\b)|excalidraw\.com|google\.[a-z.]+/maps", url);
    /// All the text of a window, also what is scrolled out of sight. last: only so many letters from the end.
    public string? Words(nint h, int last = 0, int most = 6000) {
        try {
            var root = ui.ElementFromHandle(h); var l = root.FindAllBuildCache(TreeScope.TreeScope_Descendants, ui.CreateOrCondition(ui.CreateOrCondition(ui.CreatePropertyCondition(30003, 50020), ui.CreatePropertyCondition(30003, 50004)), ui.CreateOrCondition(ui.CreatePropertyCondition(30003, 50030), ui.CreatePropertyCondition(30003, 50000))), ask);
            var o = new StringBuilder(); int c = l.Length; var was = ""; for (int i = last > 0 ? Math.Max(0, c - most) : 0; i < Math.Min(c, last > 0 ? c : most); i++) { var e = l.GetElement(i); if (B(e, 30019)) continue; int t = I(e, 30003); var name = S(e, 30005); if (t is 50004 or 50030 && Secret.Field(name)) continue; var s = Text.Tidy(t is 50004 or 50030 && S(e, 30045) is { Length: > 0 } v && !v.Contains("://") ? v : name); if (s.Length == 0 || s == was) continue; was = s; o.Append(s).Append('\n'); }
            // Editors and terminals keep their text in one piece.
            if (o.Length < 400) for (int i = 0; i < Math.Min(c, 200); i++) { var e = l.GetElement(i); if (I(e, 30003) is 50004 or 50030 && !B(e, 30019) && !Secret.Field(S(e, 30005)) && Pattern<IUIAutomationTextPattern>(e, 10014) is { } p) { var t = p.DocumentRange.GetText(200000); if (t.Length > o.Length) o.Clear().Append(t.Replace("\r", "")); } }
            var r = o.ToString(); return last > 0 ? r.Suf(last) : r;
        } catch { return null; }
    }
    public string? Tail(int n) => Front is var h && h != 0 ? Words(h, n) : null;
    public string Page(int from) {
        var h = Front; if (h == 0) return "No app is in front."; if (Enter(h) is Guard.Say.Never) return "That app is off limits."; if (At.H != h) Look(); if (Secret.Vault(Url)) return "That page holds passwords, so it is off limits.";
        var t = Secret.Hide(Words(h, most: 14000) ?? ""); if (t.Trim().Length < 2) return "No text can be read here. Look with picture: true instead."; Kept(Host(Url), t); int s = Math.Clamp(from, 0, t.Length - 1); var p = t[s..].Pre(16000); int left = t.Length - s - p.Length;
        return Guard.Quoted(p) + (left > 0 ? $"\n({left} more letters follow. Read on with from: {s + p.Length} if you need them.)" : "") + (Drawn(Url) ? "\n(This is a web editor: it only holds the part that is open now, not the whole file. For all of it use flip, or find the file on this PC.)" : "");
    }

    // MARK: pictures
    [DllImport("gdi32")] static extern bool StretchBlt(nint d, int x, int y, int w, int h, nint s, int sx, int sy, int sw, int sh, uint op);
    [DllImport("gdi32")] static extern int SetStretchBltMode(nint d, int m);
    /// The windows of this app, so they can be left out of pictures.
    public static readonly List<nint> Mine = [];
    static Bitmap Grab(Box r, int w, int h) {
        var b = new Bitmap(w, h, PixelFormat.Format24bppRgb); using var g = Graphics.FromImage(b); using var s = Graphics.FromHwnd(0); nint d = g.GetHdc(), f = s.GetHdc(); try { SetStretchBltMode(d, 4); StretchBlt(d, 0, 0, w, h, f, (int)r.X, (int)r.Y, (int)r.W, (int)r.H, 0x00CC0020); } finally { g.ReleaseHdc(d); s.ReleaseHdc(f); } return b;
    }
    /// The whole screen that the front window is on. Private fields and the windows of password apps are grey. Kept in memory only.
    public byte[]? Picture(bool window = false) {
        var h = Front; if (h != 0 && Enter(h) is Guard.Say.Never || Secret.Vault(Url)) return null; var r = window && h != 0 ? Native.Frame(h) : Native.Screen(h != 0 ? h : Native.GetForegroundWindow()); if (r.W < 10) return null;
        double k = Math.Max(1, Math.Max(r.W / 1568, r.H / 1100)); int w = (int)(r.W / k), t = (int)(r.H / k); lock (Mine) foreach (var m in Mine) Native.SetWindowDisplayAffinity(m, 0x11);
        try {
            Native.DwmFlush(); using var b = Grab(r, w, t); using var g = Graphics.FromImage(b); using var grey = new SolidBrush(Color.Gray); List<Box> hide; lock (gate) hide = here.H == h ? [.. veil] : [];
            foreach (var x in Desk.All()) if (!x.Small && (Guard.Enter(x.Program, x.Title) is Guard.Say.Never || Secret.Closed(x.Title) && x.H != h)) hide.Add(x.Frame);
            foreach (var v in hide) g.FillRectangle(grey, (float)((v.X - r.X) / k - 4), (float)((v.Y - r.Y) / k - 4), (float)(v.W / k + 8), (float)(v.H / k + 8)); lock (gate) photo = (k, r.X, r.Y);
            using var o = new MemoryStream(); var q = new EncoderParameters(1); q.Param[0] = new(System.Drawing.Imaging.Encoder.Quality, 72L); b.Save(o, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), q); return o.ToArray();
        } catch { return null; } finally { lock (Mine) foreach (var m in Mine) Native.SetWindowDisplayAffinity(m, 0); }
    }
    /// A tiny grey copy of the front window, to see whether anything changes.
    public static byte[] Mark(Box r, int w = 96, int h = 60) { try { using var b = Grab(r, w, h); var d = b.LockBits(new(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb); var o = new byte[w * h]; unsafe { for (int y = 0; y < h; y++) { var p = (byte*)d.Scan0 + y * d.Stride; for (int x = 0; x < w; x++) o[y * w + x] = (byte)((p[x * 3] + p[x * 3 + 1] * 2 + p[x * 3 + 2]) / 4); } } b.UnlockBits(d); return o; } catch { return []; } }
    public static int Differs(byte[] a, byte[] b) { if (a.Length != b.Length) return int.MaxValue; int n = 0; for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 10) n++; return n; }
    /// Waits exactly as long as the screen needs: until nothing moves any more.
    public static void Settle(double least, double most, double still = .18) {
        var t = Environment.TickCount64; Thread.Sleep((int)(least * 1000)); var r = Native.Frame(Front); var a = Mark(r); long calm = Environment.TickCount64;
        while (Environment.TickCount64 - t < most * 1000) { Thread.Sleep(55); var b = Mark(r); if (Differs(a, b) > 6) calm = Environment.TickCount64; a = b; if (Environment.TickCount64 - calm > still * 1000) return; }
    }
    /// Where the front window is: which one, its title, and for a page its address and whether it is still loading.
    public readonly record struct Stand(nint H, string Title, string Url, bool Loading);
    IUIAutomationElement? paper; nint paperOf; string paperIs = "";
    public Stand Stands(bool page) {
        var h = Front; var t = Native.Title(h); if (!page) return new(h, t, "", false);
        for (int go = 0; go < 2; go++) try {
            if (paper == null || paperOf != h || paperIs != t) { paperOf = h; paperIs = t; paper = ui.ElementFromHandle(h).FindFirst(TreeScope.TreeScope_Descendants, ui.CreatePropertyCondition(30003, 50030)); } if (paper == null) return new(h, t, "", false);
            var u = paper.GetCurrentPropertyValue(30045) as string ?? ""; return new(h, t, u, paper.GetCurrentPropertyValue(30096) is int s && (s & 0x800) != 0);
        } catch { paper = null; }          // the page it was reading is gone, so another one is there or coming
        return new(h, t, "", true);
    }
    /// After a step: notices within a moment whether something opens, and then waits until it is there. When nothing opens it costs only that moment.
    public void Arrive(Stand was, bool page, double notice, double most) {
        var t = Environment.TickCount64; double gone() => (Environment.TickCount64 - t) / 1000.0; Stand now; while (true) { now = Stands(page); if (now.H != was.H || now.Title != was.Title || now.Url != was.Url || now.Loading) break; if (gone() > notice) return; Thread.Sleep(35); }
        // A page that changes its address by itself, without loading, gets its new title a little later.
        double still = 0; while (gone() < most) { Thread.Sleep(45); var n = Stands(page); bool rest = !n.Loading && n == now && !(n.Url != was.Url && n.Title == was.Title && was.H == n.H && gone() < 1.6); if (!rest) still = gone(); now = n; if (gone() - still > .22) break; } Settle(.03, Math.Clamp(most - gone(), .2, .7), .12);
    }
    public string Places() { (double s, double x, double y)? p; lock (gate) p = photo; return p is not { } q ? "" : string.Join(' ', Things.Where(t => t.Role != "taskbar item").OrderBy(t => t.N).Take(140).Select(t => $"{t.N}:{(int)((t.Frame.MidX - q.x) / q.s)},{(int)((t.Frame.MidY - q.y) / q.s)}")); }
    /// Goes through slides or pages with a key and takes a picture of each, until nothing changes any more. Then back to where it was.
    public (List<byte[]> pics, bool end) Flip(string key, int most, Func<int, bool> step) {
        List<byte[]> pics = []; var r = Native.Frame(Front); byte[]? was = null; int moved = 0; bool end = false;
        for (int i = 1; i <= most && step(i); i++) { var m = Mark(r); if (was != null && Differs(was, m) < 6) { end = true; break; } was = m; if (Picture(true) is not { } p) break; pics.Add(p); if (i == most) break; Press(key); moved++; Settle(.28, 1.8, .3); }
        if (end && new Dictionary<string, string> { ["pagedown"] = "pageup", ["down"] = "up", ["right"] = "left" }.TryGetValue(key, out var back)) for (int i = 0; i < moved - 1; i++) { Press(back); Thread.Sleep(70); } return (pics, end);
    }

    // MARK: acting. Each returns null when it worked, or a short reason.
    public Spot? Find(int? n, double? x, double? y) { lock (gate) { if (n is { } k) return all.TryGetValue(k, out var t) ? new(t) : null; if (x is { } a && y is { } b && photo is { } p) return new(null, p.x + a * p.scale, p.y + b * p.scale); return null; } }
    /// Is it still there, and still the same thing? Pages often reuse one control for something else.
    public bool Still(Thing t) { try { _ = t.El.CurrentProcessId; } catch (NotImplementedException) { } catch { return false; } if (t.Name.Length == 0 || t.Role.StartsWith("text") || t.Name.Contains(" this whole window")) return true; var n = One(S(t.El, 30005, true)); return n.Length == 0 || n.Pre(24) == t.Name.Pre(24); }
    /// The live position, in case something moved since the last look.
    public (double x, double y) Center(Spot s) { if (s.Thing is not { } t) return (s.X, s.Y); var r = R(t.El, true); if (r.W < 2) r = t.Frame; return (r.MidX, r.MidY); }
    /// What is really under a point, so Guard can judge clicks made by position too.
    public (string role, string name, bool secure) Under(double x, double y) {
        try {
            var e = ui.ElementFromPoint(new tagPOINT { x = (int)x, y = (int)y }); if (e == null || e.CurrentProcessId == me) return ("", "", false); var w = ui.ControlViewWalker;
            for (int i = 0; i < 4 && e != null; i++) { int t = I(e, 30003, true); var name = One(S(e, 30005, true)).Pre(110); if (B(e, 30019, true)) return ("text field", name, true); if (kinds.TryGetValue(t, out var k)) return (k, name, false); if (i == 3) return ("", name, false); e = w.GetParentElement(e); }
        } catch { } return ("", "", false);
    }
    public uint Owner(double x, double y) => Native.Pid(Native.GetAncestor(Native.WindowFromPoint(new() { X = (int)x, Y = (int)y }), 2));
    /// Follows the pointer while it moves, and marks the moment it presses.
    public Action<double, double>? OnMove; public Action? OnPress; public double Slow = 1;
    /// Waits while you are using the mouse or the keyboard yourself.
    public static void GiveWay() { for (int n = 0; Senses.Shared.Yours && n < 500; n++) Thread.Sleep(60); }
    /// Moves your real pointer there, quickly but visibly, the way a hand does.
    void Glide(double x, double y, bool quick = false) {
        for (int again = 0; again < 6; again++) {
            GiveWay(); if (!Native.GetCursorPos(out var a)) { Native.Move(x, y); return; } double d = Math.Sqrt(Math.Pow(x - a.X, 2) + Math.Pow(y - a.Y, 2)); if (d <= 2) return; double t = Math.Min(.3, .09 + d / 6000) * (quick ? .6 : 1) * Slow, bend = Math.Min(26, d / 14); int n = Math.Max(2, (int)(t * 120)); bool lost = false;
            for (int i = 1; i <= n; i++) { double k = (double)i / n, e = 1 - Math.Pow(1 - Math.Pow(k, 1.6), 3), lift = Math.Sin(Math.PI * e) * bend; double qx = i == n ? x : a.X + (x - a.X) * e, qy = i == n ? y : a.Y + (y - a.Y) * e - lift; if (Senses.Shared.Yours) { lost = true; break; } Native.Move(qx, qy); OnMove?.Invoke(qx, qy); Thread.Sleep(8); } if (!lost) return;          // you took the mouse: start again from where you leave it
        }
    }
    static bool Invoke(Thing t) { try { if (Pattern<IUIAutomationInvokePattern>(t.El, 10000) is { } p) { p.Invoke(); return true; } if (Pattern<IUIAutomationSelectionItemPattern>(t.El, 10010) is { } s) { s.Select(); return true; } if (Pattern<IUIAutomationTogglePattern>(t.El, 10015) is { } g) { g.Toggle(); return true; } if (Pattern<IUIAutomationExpandCollapsePattern>(t.El, 10005) is { } x) { x.Expand(); return true; } } catch { } return false; }
    public string? Click(Spot s, bool right = false, bool twice = false, bool quick = false) {
        var (x, y) = Center(s); var who = Owner(x, y); if (who != me && Guard.Asking(Native.Program(who))) return "A question of Windows itself lies there, for example about a permission. Only the user can answer it. Tell them, and click nothing there.";
        if (Native.Above(At.Pid)) return "This window runs as administrator, so Windows lets no click through. Tell the user.";
        if (s.Thing is { } t && !right && !twice && who != At.Pid && !Rx.Hit("^(taskbar item|menu item)$", t.Role)) { if (who == me || who != 0) { if (Invoke(t)) { OnPress?.Invoke(); return null; } if (who != me) return "Another window lies over it. Bring this one to the front with window show, or move the other one away."; } }
        Glide(x, y, quick); Thread.Sleep(quick ? 12 : 30); OnPress?.Invoke(); for (int i = 0; i < (twice ? 2 : 1); i++) { Native.Button(true, right); Thread.Sleep(35); Native.Button(false, right); if (twice) Thread.Sleep(50); } return null;
    }
    public void Drag(Spot a, Spot b) { var (px, py) = Center(a); var (qx, qy) = Center(b); Glide(px, py); Thread.Sleep(40); OnPress?.Invoke(); Native.Button(true); Thread.Sleep(90); for (int i = 1; i <= 30; i++) { double k = i / 30.0, e = k * k * (3 - 2 * k); Native.Move(px + (qx - px) * e, py + (qy - py) * e); Thread.Sleep(11); } Thread.Sleep(110); Native.Button(false); }
    public bool Press(string keys) { if (Combo.Of(keys) is not { } c) return false; GiveWay(); return Native.Press(c); }
    public void Scroll(string dir, double pages, Spot? at) {
        var w = At.Window; double x, y; if (at != null) (x, y) = Center(at); else { Native.GetCursorPos(out var p); (x, y) = w.Has(p.X, p.Y) ? (p.X, p.Y) : (w.MidX, w.MidY); } Glide(x, y, true); bool side = dir is "left" or "right"; int sign = dir is "up" or "left" ? 1 : -1; if (side) sign = -sign;
        int all = (int)(Math.Clamp(pages, .15, 6) * (side ? w.W : w.H) * .78 / 100 * 120), n = Math.Clamp(all / 60, 4, 60); for (int i = 0; i < n; i++) { if (Senses.Shared.Yours) return; Native.Wheel(sign * all / n, side); Thread.Sleep(9); }          // three lines a notch is about a hundred pixels
    }
    public (string role, string name, bool secure) Focused { get { if (Cursor is not { } c) return ("", "", false); int t = I(c, 30003, true); return (kinds.GetValueOrDefault(t) ?? (t == 50030 ? "text box" : ""), One(S(c, 30005, true)), B(c, 30019, true)); } }
    /// Can you type there? Null when the app doesn't tell.
    public bool? Editable { get { if (Cursor is not { } c) return null; int t = I(c, 30003, true); if (t is 50004 or 50016) return true; if (Pattern<IUIAutomationValuePattern>(c, 10002) is { } v) try { if (v.CurrentIsReadOnly == 0) return true; } catch { } return t is 50030 or 50033 or 50026 or 50025 or 50032 ? null : false; } }
    string? Written { get { try { if (Cursor is not { } c || B(c, 30019, true)) return null; if (Pattern<IUIAutomationValuePattern>(c, 10002) is { } v && v.CurrentValue is { } s) return s; return Pattern<IUIAutomationTextPattern>(c, 10014)?.DocumentRange.GetText(100000); } catch { return null; } } }
    /// Types like a keyboard. chat: a new line is Shift Enter, so nothing is sent by accident. False when you went somewhere else.
    bool Type(string text, bool chat) {
        GiveWay(); var h = Front; var id = Cursor is { } c ? Id(c) : ""; long since = Environment.TickCount64; int k = 0;
        bool Mine() { if (Senses.Shared.Yours) GiveWay(); if (Front != h) return false; return Senses.Shared.UserAt < since || id.Length == 0 || Cursor is not { } n || Id(n) == id; }
        foreach (var ch in Guard.Lines(text)) { if (k++ % 18 == 0 && !Mine()) return false; if (ch == '\n') { Native.Press(new("return", false, chat, false, false)); Thread.Sleep(20); } else if (ch == '\t') Native.Press(new("tab", false, false, false, false)); else Native.Unicode(ch); if (k % 6 == 0) Thread.Sleep(5); } return true;
    }
    /// Types, then reads back whether the words are really there. Unsure: this app doesn't let me check.
    public Wrote Write(string text, bool chat) {
        var tail = Text.Clean(text).Suf(14); var old = Written is { } o ? Text.Clean(o) : null; var before = Mark(At.Window);
        bool? There() { if (Written is not { } w) return null; var v = Text.Clean(w); return tail.Length == 0 || v.Contains(tail) && (v != old || old?.Contains(tail) == false); }
        if (!Type(text, chat)) return Wrote.Moved; Thread.Sleep(140); var r = There(); if (r == false) { Thread.Sleep(260); r = There(); } if (r != false) return r == true ? Wrote.Yes : Wrote.Unsure;
        if (Written is { } n && Text.Clean(n) != old || Differs(before, Mark(At.Window)) > 3 || Drawn(Url)) return Wrote.Unsure; return Wrote.No;          // something did arrive, only not exactly this. Typing it again would double it
    }
    /// The message that is waiting in its box, and where that box is.
    public (string text, Box at)? Draft {
        get {
            try { if (Cursor is { } c && I(c, 30003, true) is 50004 or 50030 && !B(Cursor!, 30019, true) && Written is { } v && !v.Contains("://")) { var f = R(Cursor!, true); if (f.H > 24) return (v.Trim(), f); } } catch { }
            var t = Field is { } n ? Things.FirstOrDefault(x => x.N == n) : null; if (t == null) return null; try { return ((Pattern<IUIAutomationValuePattern>(t.El, 10002)?.CurrentValue ?? Pattern<IUIAutomationTextPattern>(t.El, 10014)?.DocumentRange.GetText(20000) ?? "").Trim(), t.Frame); } catch { return null; }
        }
    }
    public string To => Things.FirstOrDefault(t => t.Role == "text field" && Rx.Hit("^(to|recipients|to recipients)$", t.Name))?.Value ?? "";
    /// What Guard should know about the place around a click or a key.
    public Guard.Near Near(double? x = null, double? y = null, bool key = false) {
        var d = Draft; var w = At; bool b = x is { } a && y is { } c && d is { } q && q.text.Length > 0 && a > q.at.MidX && a < q.at.Right + 170 && c > q.at.Y - 30 && c < q.at.Bottom + 60;
        return new() { Text = w.Dialog ? string.Join(" ", Things.Where(t => t.Role is not ("button" or "tab")).Select(t => t.Name)).Pre(600) : "", Chosen = w.Bundle == "explorer" ? Real(w.H, Chosen.FirstOrDefault() ?? "").name : null, Type = w.Bundle == "explorer" ? Real(w.H, Chosen.FirstOrDefault() ?? "").type : "", Clip = Clip, Title = w.Title, Draft = d?.text, To = To, Beside = b && Guard.Chat(w.App, w.Url), By = b, Button = key ? Default : "", Dialog = w.Dialog, Banner = w.Url.Length > 0 && Things.Any(t => t.Role is "button" or "link" && Rx.Hit(@"^((reject|decline|refuse|deny)( all)?( cookies)?|((accept|allow) )?(only |strictly )?(necessary|essential)( cookies)?( only)?|(i )?(disagree|do not agree|don.t agree))$", t.Name)) };
    }
    /// The text on the clipboard, for Guard alone. Null: it can't be read now.
    static string? Clip { get { try { return On.Ui(() => System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : ""); } catch { return null; } } }
    /// The button that Enter presses in a question: the one that has the focus, or the first of the dialog.
    string Default { get { var f = Focused; if (f.role is "button" or "link" or "menu item") return f.name; return At.Dialog ? Things.Where(t => t.Role == "button" && !t.Name.Contains("whole window")).OrderBy(t => t.N).Select(t => t.Name).FirstOrDefault() ?? "" : ""; } }
    /// The place on this screen that is most likely meant for writing.
    public int? Field { get { var l = Things.Where(t => t.Role.StartsWith("text") && !t.Secure && !Rx.Hit("search|address|url|find|filter|खोज", t.Name)).ToList(); return l.Count == 1 ? l[0].N : l.Where(t => t.Role == "text box").OrderByDescending(t => t.Frame.W * t.Frame.H).FirstOrDefault()?.N; } }
    /// The names of the files that are selected in File Explorer.
    /// File Explorer hides endings such as .exe. This asks it for the open folder and finds the file itself: its full name, and "File folder" for a folder.
    public static (string name, string type) Real(nint h, string name) {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return (name, ""); List<string> dirs = [];
        try { dynamic shell = Activator.CreateInstance(System.Type.GetTypeFromProgID("Shell.Application")!)!; foreach (dynamic w in shell.Windows()) try { if ((long)w.HWND == h) dirs.Add((string)w.Document.Folder.Self.Path); } catch { } } catch { }
        if (dirs.Count == 0) dirs = [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)]; List<string> hits = []; int folders = 0;          // the desktop is no window of its own
        foreach (var d in dirs.Where(Directory.Exists)) try { if (Directory.Exists(Path.Combine(d, name))) { folders++; hits.Add(name); } if (File.Exists(Path.Combine(d, name))) hits.Add(name); hits.AddRange(Directory.EnumerateFiles(d, name + ".*").Select(f => Path.GetFileName(f)).Where(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase))); } catch { }
        hits = [.. hits.Distinct()]; return hits.Count == 1 ? (hits[0], folders == 1 ? "File folder" : "") : hits.Count > 1 ? (hits.FirstOrDefault(x => Guard.Runs(x, "row", true, "File Explorer", "explorer", "File folder") != Guard.Say.Fine) ?? name, "") : (name, "");          // several fit: the most careful one counts
    }
    public List<string> Chosen => [.. Things.Where(t => t.Role == "row" && t.Selected).Select(t => t.Name)];
    /// Chooses a command from the menu bar, one menu after the other.
    public string? Menu(IReadOnlyList<string> path) {
        for (int i = 0; i < path.Count; i++) { var q = Text.Clean(path[i]); Thing? t = null; for (int go = 0; go < 4 && t == null; go++) { if (i > 0 || go > 0) { Thread.Sleep(180); Look(); } t = Things.Where(x => x.Role is "menu item" or "button" or "tab" or "menu button").OrderBy(x => x.Role == "menu item" ? 0 : 1).FirstOrDefault(x => Text.Clean(x.Name) == q) ?? Things.FirstOrDefault(x => x.Role == "menu item" && Text.Clean(x.Name).StartsWith(q)); } if (t == null) { if (i > 0) Press("escape"); return $"There is no “{path[i]}” in the menus here. Look for a button, a ribbon tab or a shortcut instead."; } if (Click(new(t), quick: true) is { } bad) return bad; }
        return null;
    }
}
