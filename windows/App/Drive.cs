// Drive: plays a list of requests for a test, and writes down what happened. It exists only in debug builds, so no installed app can be driven by a file.
using System.IO; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging;
namespace Blinkline;

public static class Drive {
    [System.Diagnostics.Conditional("DEBUG")] public static void Start() {
#if DEBUG
        if (Environment.GetEnvironmentVariable("BLINKLINE_TEST") is { Length: > 0 } f && File.Exists(f)) _ = Play(f);
#endif
    }
#if DEBUG
    static async Task Play(string f) {
        var log = f + ".log"; File.Delete(log); void Out(string s) => File.AppendAllText(log, s + "\n"); var h = Helper.Shared; await Task.Delay(1500);
        try { foreach (var l in File.ReadAllLines(f)) {
            var p = l.Split(' ', 2); var a = p.Length > 1 ? p[1] : ""; switch (p[0]) {
                case "ask": Out("> " + a); _ = h.Run(a); await Task.Delay(300); var at0 = DateTime.Now; while (h.State is Stage.Thinking or Stage.Acting && DateTime.Now - at0 < TimeSpan.FromSeconds(20)) await Task.Delay(30); break; case "say": Out("> (while busy) " + a); h.Test(a); break;
                case "until": { var t = DateTime.Now; while (h.State.ToString() != a && DateTime.Now - t < TimeSpan.FromSeconds(9)) await Task.Delay(20); Out($"  [{h.State}] {h.Line} | {h.Facts.ReplaceLineEndings(" / ")}{(h.State.ToString() != a ? "   <-- NOT " + a : "")}"); break; }
                case "yes": h.Reply(true); break; case "no": h.Reply(false); break; case "all": Bubble.Shared.Answer!(2); break; case "stop": h.Stop(); break; case "wait": await Task.Delay((int)(double.Parse(a, System.Globalization.CultureInfo.InvariantCulture) * 1000)); break; case "open": Notch.Shared!.Open(a, true); break; case "tuck": Notch.Shared!.Tuck(); break;
                case "run": System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(a) { UseShellExecute = true }); break; case "look": Out(await Task.Run(Hands.Shared.Look)); break; case "shot": File.WriteAllText(a, ""); await Task.Delay(900); break; case "quit": Application.Current.Shutdown(); return; }
        } } catch (Exception e) { Out("BROKE " + e); } Out("end");
    }
#endif
}
