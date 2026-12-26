// Program: starts everything, once. A second start only opens the panel of the first one.
//   --self-test   runs every check of the logic and ends        --quit   ends the one that is running
using System.IO; using System.Windows; using System.Windows.Threading;
namespace Blinkline;

public static class Program {
    // A test runs next to the installed app and leaves it alone.
#if DEBUG
    static readonly string me = Environment.GetEnvironmentVariable("BLINKLINE_TEST") is { Length: > 0 } ? @"Local\Blinkline.test." : @"Local\Blinkline.";
#else
    const string me = @"Local\Blinkline.";
#endif
    static EventWaitHandle Signal(string n) => new(false, EventResetMode.AutoReset, me + n);
    [STAThread] public static int Main(string[] a) {
        if (a.Contains("--self-test")) { var l = new List<string>(); var (_, bad) = SelfTest.Run(l.Add); var t = string.Join("\n", l); Console.WriteLine(t); if (a.SkipWhile(x => x != "--self-test").Skip(1).FirstOrDefault() is { } f) File.WriteAllText(f, t); return bad == 0 ? 0 : 1; }
        using var only = new Mutex(true, me + "only", out var first); using var open = Signal("open"); using var quit = Signal("quit"); if (a.Contains("--quit")) { if (!first) quit.Set(); return 0; } if (!first) { open.Set(); return 0; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // One failing piece must not end everything. The log gets the kind of error and the place, never what was on the screen.
        app.DispatcherUnhandledException += (_, e) => { Log(e.Exception); e.Handled = true; }; AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject as Exception); TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception); e.SetObserved(); };
        app.Startup += (_, _) => Begin(app); new Thread(() => { var l = new WaitHandle[] { open, quit }; while (true) { if (WaitHandle.WaitAny(l) == 0) Kit.Ui(() => Notch.Shared?.Open("Home", true)); else { Kit.Ui(app.Shutdown); return; } } }) { IsBackground = true, Name = "signals" }.Start();
        app.Exit += (_, _) => { try { Helper.Shared.Stop(true); Ear.Shared.Stop(); Helper.Shared.Memory.Flush(); Helper.Shared.Close(); asks?.Close(); Prefs.Flush(); tray?.Dispose(); } catch { } }; return app.Run();
    }
    static Tray? tray;
    static void Begin(Application app) {
        Kit.SetAccent(Prefs.Str("accent", "Blue")); Prefs.Changed += k => { if (k == "accent") Kit.Ui(() => Kit.SetAccent(Prefs.Str("accent", "Blue"))); }; Notch.Pages.AddRange(PanelPages.All); Notch.Pages.Insert(1, new BlinkyPage()); PanelPages.Extra.Add("Blinky");
        MediaNow.Start(); ClipHistory.Sync(); ClaudePage.Ask = B; var n = new Notch { Level = () => Ear.Shared.Level }; n.Show(); tray = new Tray(() => n.Open("Home", true), app.Shutdown);
        app.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { try { Helper.Shared.Start(); Drive.Start(); } catch (Exception e) { Log(e); } if (!Prefs.Bool("welcomed")) { Prefs.Set("welcomed", true); n.Open("Blinky", true); } });
    }
    /// A question from the page Claude: a plain answer, no tools for the PC.
    static async Task<string> B(string q) { asks ??= new Brain("You answer inside a small panel on Windows. Be short and clear. Plain text.", [], (_, _) => Task.FromResult(Brain.Say("Not available")), _ => { }, Helper.Shared.Note); if (asks.Tired) asks.Close(); return (await asks.Ask(q, null, Prefs.Str("helperModel", "sonnet"))).text; }
    static Brain? asks;
    static void Log(Exception? e) { if (e == null) return; var x = e; while (x is AggregateException or TypeInitializationException or System.Reflection.TargetInvocationException && x.InnerException is { } i) x = i; Helper.Shared.Note($"error {x.GetType().Name} {string.Join(" < ", (x.StackTrace ?? "").Split('\n').Take(6).Select(l => l.Trim().Split('(')[0].Replace("at Blinkline.", "")))}"); }
}
