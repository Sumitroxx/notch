// AgendaDesk and NightDesk: they keep the reminders and the jobs for later on this PC, and speak up or begin when it is time.
// Agenda and Night decide everything. This only asks them, saves what comes back and shows it.
using System.IO; using System.Runtime.InteropServices; using System.Text.Json.Nodes; using System.Windows.Threading;
namespace Blinkline;

public sealed class AgendaDesk {
    public static readonly AgendaDesk Shared = new(); readonly string file = Path.Combine(Paths.Share, "agenda.json"); DispatcherTimer? clock; bool shut, away; DateTimeOffset rang; int shown;
    public Agenda Agenda { get; private set; } = new(); public string Trouble { get; private set; } = ""; public event Action? Changed; static TimeZoneInfo Zone => TimeZoneInfo.Local;
    public bool Ringing => Agenda.Ringing.Count > 0 && DateTimeOffset.Now - rang < TimeSpan.FromMinutes(2); public string Text => Agenda.Text(DateTimeOffset.Now, Zone, Trouble);
    /// Seconds since a hand was on the mouse or the keyboard, and whether the PC is locked.
    [StructLayout(LayoutKind.Sequential)] struct LAST { public uint size, time; } [DllImport("user32")] static extern bool GetLastInputInfo(ref LAST l); public static bool Locked { get; private set; } public static double Still { get { var l = new LAST { size = 8 }; return GetLastInputInfo(ref l) ? (uint)(Environment.TickCount - (int)l.time) / 1000.0 : 99; } }
    public void Start() {
        switch (Files.Read(file)) { case { What: Files.Kind.Data, Data: { } d }: var (got, a) = Agenda.Load(d); if (got == Agenda.Got.Fine && a != null) { if (a.Lost > 0) { Aside(); a.Hurts(DateTimeOffset.Now); Agenda = a; Put(a); } else Agenda = a; } else if (got == Agenda.Got.Newer) { Trouble = "The list was written by a newer Blinkline"; shut = true; } else { Aside(); var n = new Agenda(); n.Hurts(DateTimeOffset.Now); Agenda = n; Put(n); } break; case { What: Files.Kind.None }: break; default: Trouble = "The list can't be opened"; shut = true; break; }
        clock = new() { Interval = TimeSpan.FromSeconds(5) }; clock.Tick += (_, _) => { Tick(); NightDesk.Shared.Tick(); }; clock.Start();
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) Locked = true; else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) { Locked = false; Kit.Ui(Returned); } };
        Microsoft.Win32.SystemEvents.TimeChanged += (_, _) => Kit.Ui(() => { TimeZoneInfo.ClearCachedData(); var a = Agenda.Copy(); a.Refit(DateTimeOffset.Now, Zone); Put(a); Tick(); }); Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) Kit.Ui(() => { NightDesk.Shared.Woke = DateTimeOffset.Now; Tick(); }); };
        var h = Bubble.Shared; h.Ring = later => { if (later) Later(shown); else Seen(shown); }; PanelHook(); 
    }
    void PanelHook() => HomePage.NextReminder = () => Agenda.Open.FirstOrDefault(e => !e.Job) is { } e ? $"{Moment.Short(e.At, DateTimeOffset.Now, Zone)}  {e.What}" : null;
    void Aside() { try { File.Copy(file, file + ".unreadable-" + DateTimeOffset.Now.ToUnixTimeSeconds()); } catch { } Helper.Shared.Announce("My list was damaged", "Some reminders may be missing. Tell me again"); }
    /// On the disk first, then it counts.
    public bool Put(Agenda a) { if (a.Same(Agenda) && Trouble.Length == 0 && a.Hurt == null) return true; if (shut || !Files.Write(a.Data, file)) return false; Agenda = a; Changed?.Invoke(); return true; }
    void Returned() { away = false; var a = Agenda.Copy(); a.Back(DateTimeOffset.Now); Put(a); Tick(); }
    public void Tick() {
        if (Still > 600 || Locked) away = true; else if (away && Still < 15) { Returned(); return; } if (Bubble.Shared.Asking) return; var a = Agenda.Copy(); var l = a.Tick(DateTimeOffset.Now, Zone, !Locked); if (a.Same(Agenda)) return; if (!Put(a)) Agenda = a;          // it rings, even if it can't be written down
        bool first = true; foreach (var c in l) { if (!c.Rings || !first || Helper.Shared.Busy) continue; first = false; var (line, facts) = Agenda.Ring(c.Entry, DateTimeOffset.Now, Zone); shown = c.Entry.N; rang = DateTimeOffset.Now; Bubble.Shared.Remind(line, facts + (l.Count > 1 ? $"\nand {l.Count - 1} more, on my page" : "")); Voice.Chime(true); if (Prefs.Bool("speaks", true)) Voice.Say(line); Helper.Shared.Note($"a reminder rings, time {c.Entry.Rings}"); }
    }
    public void Seen(int n) { var a = Agenda.Copy(); a.Seen(n, DateTimeOffset.Now); Put(a); } public void Later(int n, int m = 10) { var a = Agenda.Copy(); a.Later(n, DateTimeOffset.Now.AddMinutes(m)); Put(a); } public void Cancel(int n) { var j = Agenda[n]?.Night; var a = Agenda.Copy(); a.Cancel(n, DateTimeOffset.Now); if (Put(a) && j != null) NightDesk.Shared.Drop(j.Id); }
    public void Again(int n) { var o = Agenda.Run(new() { ["action"] = "now", ["id"] = n }, new(DateTimeOffset.Now, Zone) { Heard = [("now", false)], Trouble = Trouble }); if (o.Next != null) Put(o.Next); }
    public bool Knows(string t) => Agenda.Hear(t, DateTimeOffset.Now, Zone, Ringing) != null || Agenda.Asks(t) != null;
    /// Reminders and questions about them, answered at once. Null: Claude decides.
    public (string line, string facts)? Hears(string t) {
        var now = DateTimeOffset.Now; if (Agenda.Asks(t) is { } q) return Agenda.Answer(q, now, Zone, Trouble); if (Agenda.Hear(t, now, Zone, Ringing) is not { } h) return null; var e = Agenda.Ringing.FirstOrDefault(x => x.N == shown) ?? Agenda.Ringing.LastOrDefault();
        if (h.Seen) { if (e == null) return null; Seen(e.N); return ("OK", "Noted: " + e.What); } if (h.Later is { } m) { if (e == null) return null; Later(e.N, m); return (Moment.Short(now.AddMinutes(m), now, Zone), "Again: " + e.What); }
        if (h.What != null && h.Add is { } at) { var o = Agenda.Adding(h.What, at, t, new(now, Zone) { Trouble = Trouble }); if (o.Next != null && !Put(o.Next)) return ("I couldn't save it", "So it isn't set. Is the disk full?"); return (o.Line, o.Facts); } return null;
    }
    /// Claude's tool. ask puts a question to you first.
    public async Task<string> Act(JsonObject a, IReadOnlyList<(string, bool)> heard, bool alone, bool risky, Func<string, Task<bool>> ask) {
        Agenda.Around x() => new(DateTimeOffset.Now, Zone) { Heard = heard, Alone = alone, Risky = risky, Trouble = Trouble }; var o = Agenda.Run(a, x()); if (o.Next == null) return o.Say; var old = Agenda; if (o.Ask != null && !await ask(o.Ask)) return "The user said no, so nothing was put on the list.";
        if (!ReferenceEquals(old, Agenda)) o = Agenda.Run(a, x()); if (o.Next == null) return o.Say; var was = Agenda.Open; if (!Put(o.Next)) return "It could not be saved, so nothing has changed. Tell the user exactly that. The disk may be full."; foreach (var e in was) if (Agenda[e.N]?.Open != true && e.Night is { } j) NightDesk.Shared.Drop(j.Id);
        if ((string?)a["action"] == "add" && Agenda.Open.FirstOrDefault(e => e.N == Agenda.Last) is { Night: { } n } added) { var (_, line, facts) = NightDesk.Shared.Will(n.At, n.Due, n.Quiet(Zone) ? "" : "Sending or publishing"); return $"Saved as a{added.N}: “{added.What}”. {line}. {string.Join(". ", facts)}"; } return o.Say;
    }
}
public sealed class NightDesk {
    public static readonly NightDesk Shared = new(); public DateTimeOffset? Woke; readonly DateTimeOffset born = DateTimeOffset.Now; Guid? running; nint hold; bool held;
    static TimeZoneInfo Zone => TimeZoneInfo.Local; static List<Night> List => AgendaDesk.Shared.Agenda.Nights;
    [StructLayout(LayoutKind.Sequential)] struct REASON { public uint v, flags; public nint text; } [DllImport("kernel32")] static extern nint PowerCreateRequest(ref REASON r); [DllImport("kernel32")] static extern bool PowerSetRequest(nint h, int t); [DllImport("kernel32")] static extern bool PowerClearRequest(nint h, int t); [DllImport("wininet")] static extern bool InternetGetConnectedState(out int f, int r);
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, level, saver; public int life, full; } [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out POWER p);
    public static bool Online { get { try { return InternetGetConnectedState(out _, 0); } catch { return true; } } }
    /// Windows wants to restart for an update. It may do that by itself at night.
    static bool Restart { get { try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"); return k != null; } catch { return false; } } }
    static (bool plugged, int? level) Power { get { GetSystemPowerStatus(out var p); return (p.ac != 0, (p.flag & 128) != 0 || p.level > 100 ? null : p.level); } }
    Night.State Now(Night.Other o = Night.Other.None, Guid? id = null) { var (p, l) = Power; return new(DateTimeOffset.Now) { Able = Paths.Claude == null ? "Claude Code isn't installed" : "", Locked = AgendaDesk.Locked, Online = Online, Plugged = p, Level = l, Busy = AgendaDesk.Still < 90 || Helper.Shared.Busy, Other = o, Alive = id != null && running == id, Born = born, Woke = Woke }; }
    /// Can it do something at that time? The honest answer, with what you have to do for it.
    public (Night.Can can, string line, string[] facts) Will(DateTimeOffset at, DateTimeOffset? due, string asks) { var (p, l) = Power; return Night.Will(at, new() { Able = Paths.Claude == null ? "Claude Code isn't installed" : "", Plugged = p, Level = l, Laptop = l != null, Online = Online, Restart = Restart, Asks = asks }, DateTimeOffset.Now, Zone, due); }
    bool Save(List<Night> l) { var a = AgendaDesk.Shared.Agenda.Copy(); a.Keep(l, DateTimeOffset.Now, Zone); return AgendaDesk.Shared.Put(a); }
    bool Change(Guid id, Action<Night> f) { var l = List; var n = l.FirstOrDefault(x => x.Id == id); if (n == null) return false; f(n); return Save(l); }
    public void Tick() {
        bool stay = false; foreach (var n in List) {
            var s = Now(id: n.Id); stay |= n.Holds(s); var was = n.Copy(); var d = n.Step(s); if (d == Night.Do.Look) d = n.Step(s with { Other = Other(n) }, true);
            if (d == Night.Do.Start) { n.Starts(DateTimeOffset.Now); if (!Change(n.Id, x => { x.Step(s); x.Starts(DateTimeOffset.Now); })) return; running = n.Id; Helper.Shared.Note("a job for this time begins"); Helper.Shared.Job(n); return; }
            if (d == Night.Do.Stop && running == n.Id) { running = null; Helper.Shared.Stop(); } if (d == Night.Do.Tell && !AgendaDesk.Locked && AgendaDesk.Still < 30 && !Helper.Shared.Busy) { var (line, facts) = n.Report(Zone); n.Told = true; Bubble.Shared.Say(line, facts); } if (n != was) { var l = List; int i = l.FindIndex(x => x.Id == n.Id); if (i >= 0) { l[i] = n; Save(l); } }
        }
        if (stay != held) try { if (hold == 0) { var r = new REASON { flags = 1, text = Marshal.StringToHGlobalUni("Blinky has a job to do later") }; hold = PowerCreateRequest(ref r); } if (stay) PowerSetRequest(hold, 1); else PowerClearRequest(hold, 1); held = stay; } catch { held = stay; }          // only the PC stays awake, never its screen
    }
    static Night.Other Other(Night n) {
        if (n.App.Length > 0) { var w = Desk.Find(null, n.App); if (w == null) return Night.Other.Gone; var l = Hands.Shared.Words(w.H, 24000)?.Split('\n').Reverse().ToList(); if (l == null) return Night.Other.Idle; if (Answered.Asks(l)) return Night.Other.Asks; if (Answered.Busy(l)) return Night.Other.Working; if (n.File.Length == 0) return Night.Other.Ready; }
        var ends = n.File switch { "video" => "mp4 mov mkv webm avi", "image" => "png jpg jpeg webp", "audio" => "mp3 wav m4a flac", "pdf" => "pdf", _ => "" }; if (ends.Length == 0) return Night.Other.Ready;
        foreach (var d in new[] { "Downloads", "Videos", "Desktop", "Documents" }) try { if (new DirectoryInfo(Path.Combine(Paths.Home, d)).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }).Any(f => ends.Split(' ').Contains(f.Extension.TrimStart('.').ToLowerInvariant()) && f.LastWriteTime > n.Made && DateTime.Now - f.LastWriteTime > TimeSpan.FromSeconds(30) && f.Length > 1000)) return Night.Other.Ready; } catch { } return Night.Other.Idle;
    }
    public void Drop(Guid id) { if (running == id) { running = null; Helper.Shared.Stop(); } }
    /// Written down before a step that can't be taken back: after a crash nobody would know whether it happened.
    public bool Crosses(Guid id, string what) => running != id || Change(id, n => n.Crosses(what));
    public void Ended(Guid id, bool ok, string why, bool seen = true) { if (running != id) return; running = null; Change(id, n => n.Ends(ok, why, DateTimeOffset.Now, seen)); } public void Asks(Guid id, string q) { if (running == id) Change(id, n => n.Asks(q, DateTimeOffset.Now)); } public void GoesOn(Guid id) { if (running == id) Change(id, n => n.GoesOn()); }
}
