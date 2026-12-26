// Desk: the open windows, and showing, closing, minimizing and placing exactly one of them. Also starts apps.
using System.IO; using System.Diagnostics; using System.Runtime.InteropServices; using System.Text;
namespace Blinkline;

public record Win(nint H, int N, string App, string Program, uint Pid, string Title, Box Frame, bool Small);
public static class Desk {
    static readonly Dictionary<nint, (int n, DateTime at)> numbers = []; static int last;
    static readonly HashSet<string> skip = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "TopLevelWindowForOverflowXamlIsland"];
    static readonly uint me = (uint)Environment.ProcessId;
    /// A name for people: from the program's own description, such as "Google Chrome" for chrome.exe.
    static readonly Dictionary<string, string> nice = [];
    public static string AppName(uint pid, nint h = 0) {
        var p = Native.Program(pid); if (p is "applicationframehost" && h != 0) { var t = Native.Title(h); return t.Length > 0 ? t.Split(" - ")[^1] : "App"; } lock (nice) if (nice.TryGetValue(p, out var n)) return n;
        string d = ""; try { using var q = Process.GetProcessById((int)pid); d = q.MainModule?.FileVersionInfo.FileDescription ?? ""; } catch { } d = Text.Tidy(d); if (d.Length is 0 or > 48) d = p.Length > 0 ? char.ToUpperInvariant(p[0]) + p[1..] : "App"; if (p == "explorer") d = "File Explorer"; lock (nice) nice[p] = d; return d;
    }
    /// All real windows, the front one first.
    public static List<Win> All() {
        List<Win> l = []; Native.EnumWindows((h, _) => {
            if (!Native.IsWindowVisible(h) || Native.Cloaked(h)) return true; var ex = Native.GetLong(h, -20); if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true; var owner = Native.GetWindow(h, 4); if (owner != 0 && (ex & 0x40000) == 0 && Native.IsWindowVisible(owner) && Native.Title(h).Length == 0) return true;
            var pid = Native.Pid(h); if (pid == me) return true; if (skip.Contains(Native.Class(h))) return true; var t = Native.Title(h); var f = Native.Frame(h); var icon = Native.IsIconic(h); if (t.Length == 0 || !icon && (f.W < 40 || f.H < 30)) return true;
            int n; lock (numbers) { if (!numbers.TryGetValue(h, out var x)) numbers[h] = x = (++last, DateTime.Now); n = x.n; } l.Add(new(h, n, AppName(pid, h), Native.Program(pid), pid, t, f, icon)); return true;
        }, 0);
        lock (numbers) foreach (var h in numbers.Keys.Where(h => !Native.IsWindow(h)).ToList()) numbers.Remove(h); return l;
    }
    public static int? Number(nint h) { lock (numbers) return numbers.TryGetValue(h, out var x) ? x.n : null; }
    /// The list that goes to Claude with every look.
    public static string Report() {
        var l = All(); if (l.Count == 0) return "\nOpen windows: none"; var front = Native.GetForegroundWindow(); var o = new StringBuilder("\nOpen windows, the front one first:");
        foreach (var w in l.Take(24)) { bool shut = Guard.Enter(w.Program, w.Title) != Guard.Say.Fine, fresh; lock (numbers) fresh = numbers.TryGetValue(w.H, out var x) && DateTime.Now - x.at < TimeSpan.FromSeconds(12) && x.n > 1; var s = Native.Screen(w.H); o.Append($"\nw{w.N} {w.App}: \"{(shut ? "(private)" : Secret.Hide(w.Title).Pre(70))}\"" + (w.Small ? " minimized" : $" {(int)w.Frame.W}x{(int)w.Frame.H} at {(int)((w.Frame.MidX - s.X) / Math.Max(1, s.W) * 100)},{(int)((w.Frame.MidY - s.Y) / Math.Max(1, s.H) * 100)}") + (w.H == front ? " (in front)" : "") + (fresh ? " (just opened)" : "")); } return o.ToString();
    }
    public static readonly string[] Actions = ["show", "close", "minimize", "maximize", "restore", "left half", "right half", "top half", "bottom half", "center"];
    public static Win? Find(int? n, string app) { var l = All(); if (n != null) return l.FirstOrDefault(w => w.N == n); if (app.Length == 0) { var f = Native.GetForegroundWindow(); return l.FirstOrDefault(w => w.H == f) ?? l.FirstOrDefault(w => !w.Small); } var q = Text.Clean(app); return l.FirstOrDefault(w => Text.Clean(w.App) == q || w.Program == q) ?? l.FirstOrDefault(w => Text.Clean(w.App).Contains(q)) ?? l.FirstOrDefault(w => Text.Clean(w.Title).Contains(q)); }
    /// Does one thing to one window, then checks that it really happened.
    public static (bool ok, string say) Act(string what, string app, int? n) {
        what = what.ToLowerInvariant(); if (!Actions.Contains(what)) return (false, "action is " + string.Join(", ", Actions)); if (Find(n, app) is not { } w) return (false, "There is no such window." + Report());
        if (Guard.Enter(w.Program, w.Title) is Guard.Say.Never no) return (false, no.Why); var name = $"{w.App} “{Secret.Hide(w.Title).Pre(50)}”"; bool ok;
        switch (what) {
            case "show": ok = Native.Front(w.H); return ok ? (true, name + " is in front") : (false, name + " did not come to the front. Another program holds it, or it runs as administrator.");
            case "close": {
                Native.PostMessageW(w.H, 0x112, 0xF060, 0); for (int i = 0; i < 20; i++) { Thread.Sleep(80); if (!Native.IsWindow(w.H) || !Native.IsWindowVisible(w.H)) return (true, name + " is closed." + Left(w)); }
                return (false, name + " is still open. It may be asking whether to save something."); }
            case "minimize": Native.ShowWindow(w.H, 6); Thread.Sleep(250); ok = Native.IsIconic(w.H); return (ok, ok ? name + " is minimized" : name + " could not be minimized");
            case "maximize": Native.Front(w.H); Native.ShowWindow(w.H, 3); Thread.Sleep(250); ok = Native.IsZoomed(w.H); return (ok, ok ? name + " fills the screen" : name + " could not be maximized");
            case "restore": Native.ShowWindow(w.H, 9); Native.Front(w.H); return (true, name + " is back to its size");
            default:
                Native.ShowWindow(w.H, 9); Native.Front(w.H); var a = Native.Work(w.H); double x = a.X, y = a.Y, W = a.W, H = a.H; if (what == "left half") W /= 2; else if (what == "right half") { W /= 2; x += W; } else if (what == "top half") H /= 2; else if (what == "bottom half") { H /= 2; y += H; } else { W *= .7; H *= .8; x += a.W * .15; y += a.H * .1; }
                Native.SetWindowPos(w.H, 0, (int)x - 7, (int)y, (int)W + 14, (int)H + 7, 0x14); Thread.Sleep(200); return (true, name + " is at the " + what);
        }
    }
    static string Left(Win w) { var l = All().Where(x => x.Pid == w.Pid).ToList(); return l.Count == 0 ? "" : $" {w.App} still has {l.Count} open."; }
    /// Ctrl+W is blind: it closes whatever is in front.
    public static string? Blind() { var h = Native.GetForegroundWindow(); var p = Native.Program(Native.Pid(h)); return Rx.Hit("^(chrome|msedge|brave|firefox|opera|vivaldi|arc|code|cursor|windowsterminal|explorer|notepad)$", p) ? null : All().Count(w => w.Pid == Native.Pid(h)) > 1 ? "Several windows of this app are open, and ctrl+w closes whatever is in front. Use window close with the right w." + Report() : null; }

    // MARK: apps
    /// Everything in the Start menu: desktop programs and apps from the Store. Read once, then again when it is old.
    static List<(string Name, string Target)> apps = []; static DateTime read; static readonly Lock gate = new();
    public static List<(string Name, string Target)> Apps { get { lock (gate) { if (apps.Count == 0) Renew(); else if (DateTime.Now - read > TimeSpan.FromMinutes(5)) { read = DateTime.Now; Task.Run(() => { lock (gate) Renew(); }); } return apps; } } }
    static void Renew() {
        List<(string, string)> l = []; HashSet<string> seen = [];
        try {          // the same list that the Start menu shows
            var t = Type.GetTypeFromProgID("Shell.Application"); if (t != null) { dynamic sh = Activator.CreateInstance(t)!; dynamic f = sh.NameSpace("shell:AppsFolder"); if (f != null) foreach (dynamic i in f.Items()) { string n = Text.Tidy((string)i.Name), p = (string)i.Path; if (n.Length > 0 && !Rx.Hit(@"\b(uninstall|readme|help|website|documentation)\b", n) && seen.Add(n)) l.Add((n, "shell:AppsFolder\\" + p)); } }
        } catch { }
        foreach (var d in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }) try { foreach (var f in Directory.EnumerateFiles(Environment.GetFolderPath(d), "*.lnk", SearchOption.AllDirectories)) { var n = Path.GetFileNameWithoutExtension(f); if (!Rx.Hit(@"\b(uninstall|readme|help|website|documentation)\b", n) && seen.Add(n)) l.Add((n, f)); } } catch { }
        foreach (var (n, t) in new[] { ("File Explorer", "explorer.exe"), ("Settings", "ms-settings:"), ("Notepad", "notepad.exe"), ("Calculator", "calc.exe"), ("Task Manager", "taskmgr.exe"), ("Command Prompt", "cmd.exe"), ("Windows PowerShell", "powershell.exe") }) if (seen.Add(n)) l.Add((n, t));
        apps = l; read = DateTime.Now;
    }
    /// Starts something the way a double click does. Only targets from the app list, web addresses and folders come here.
    public static string? Start(string target) { try { using var p = target.StartsWith("shell:") ? Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = true }) : Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return null; } catch (Exception e) { return e.Message; } }
    /// Opens an app, or brings it back when it is running already. Nil when it worked.
    public static string? Open(string name, string target) {
        var q = Text.Clean(name); var w = All().FirstOrDefault(w => Text.Clean(w.App) == q || w.Program == q); if (w != null) return Native.Front(w.H) ? null : name + " is open but did not come to the front.";
        var was = All().Select(x => x.H).ToHashSet(); if (Start(target) is { } bad) return bad; for (int i = 0; i < 60; i++) { Thread.Sleep(100); var n = All().FirstOrDefault(x => !was.Contains(x.H)); if (n != null) { Thread.Sleep(150); Native.Front(n.H); return null; } if (i > 12 && All().FirstOrDefault(x => Text.Clean(x.App) == q) is { } o) { Native.Front(o.H); return null; } } return null;
    }
}
