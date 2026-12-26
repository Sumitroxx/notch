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
    static Task<string?>? got; static Listener? ears;
    /// Plays a recording (16 kHz, one channel) to the speech model at the speed of real speech, and says what was understood and how long it took. No microphone.
    static async Task Hear(string f, Action<string> out_) {
        var t0 = DateTime.Now; if (ears == null) { ears = await Task.Run(() => new Listener(Ear.At(Ear.Fits))); out_($"  model loaded in {(DateTime.Now - t0).TotalSeconds:0.0} s, runs on {Whisper.net.LibraryLoader.RuntimeOptions.LoadedLibrary}, card {Listener.Card}"); }
        using var r = new NAudio.Wave.WaveFileReader(f); var s = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(r); var b = new float[Listener.Rate / 20]; var done = new TaskCompletionSource<string>(); DateTime end = default, first = default; ears.OnError = x => out_("  speech error: " + x.Message); ears.OnText = x => { if (x.Length > 0 && first == default) first = DateTime.Now; }; ears.OnDone = x => done.TrySetResult(x); ears.Open(); var begun = DateTime.Now; int n, k = 0;
        while ((n = s.Read(b, 0, b.Length)) > 0) { ears.Feed(b.AsSpan(0, n)); k++; var wait = begun.AddMilliseconds(50 * k) - DateTime.Now; if (wait > TimeSpan.Zero) await Task.Delay(wait); } end = DateTime.Now; Array.Clear(b);
        for (int i = 0; i < 160 && !done.Task.IsCompleted; i++) { ears.Feed(b); await Task.Delay(50); } out_($"  heard \"{(done.Task.IsCompleted ? done.Task.Result : "nothing")}\", {(DateTime.Now - end).TotalSeconds:0.0} s after the last sound, reading took {ears.Took:0.0} s, first words after {(first == default ? 0 : (first - begun).TotalSeconds):0.0} s"); ears.Shut();
    }
    static async Task Play(string f) {
        var log = f + ".log"; File.Delete(log); void Out(string s) => File.AppendAllText(log, s + "\n"); var h = Helper.Shared; await Task.Delay(1500);
        try { foreach (var l in File.ReadAllLines(f)) {
            var p = l.Split(' ', 2); var a = p.Length > 1 ? p[1] : ""; switch (p[0]) {
                case "ask": Out("> " + a); _ = h.Run(a); await Task.Delay(300); var at0 = DateTime.Now; while (h.State is Stage.Thinking or Stage.Acting && DateTime.Now - at0 < TimeSpan.FromSeconds(20)) await Task.Delay(30); break; case "say": Out("> (while busy) " + a); h.Test(a); break;
                case "until": { var t = DateTime.Now; while (h.State.ToString() != a && DateTime.Now - t < TimeSpan.FromSeconds(9)) await Task.Delay(20); Out($"  [{h.State}] {h.Line} | {h.Facts.ReplaceLineEndings(" / ")}{(h.State.ToString() != a ? "   <-- NOT " + a : "")}"); break; }
                case "yes": h.Reply(true); break; case "no": h.Reply(false); break; case "all": Bubble.Shared.Answer!(2); break; case "stop": h.Stop(); break; case "live": h.Test(a == "on"); break; case "bubble": Out($"  bubble {(Bubble.Shared.IsVisible && Bubble.Shared.Opacity > .1 ? "is up" : "is not up")}, state {h.State}, heard \"{h.Heard}\""); break; case "wait": await Task.Delay((int)(double.Parse(a, System.Globalization.CultureInfo.InvariantCulture) * 1000)); break; case "open": Notch.Shared!.Open(a, true); break; case "tuck": Notch.Shared!.Tuck(); break;
                case "run": System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(a) { UseShellExecute = true }); break; case "look": Out(await Task.Run(Hands.Shared.Look)); break; case "shot": File.WriteAllText(a, ""); await Task.Delay(900); break; case "quit": Application.Current.Shutdown(); return;
                case "state": Out(await Task.Run(async () => $"  volume {Pc.Volume:0.00} muted {Pc.Muted} on {Pc.Speaker}, mic muted {Pc.MicMuted} in use {Pc.MicInUse}, brightness {Pc.Brightness:0.00}, dark {Pc.DarkMode}, wifi {await Pc.Wifi()}, battery {Pc.Battery}, playing {MediaNow.Playing} has {MediaNow.Has}, card {Ear.Card}")); break;
                case "fetch": got = Ear.Fetch(); break; case "fetched": { var t = DateTime.Now; Out("  model: " + (got == null ? "no download was started" : await got ?? $"here, {Ear.Fits.File}") + $", waited {(DateTime.Now - t).TotalSeconds:0} s"); break; } case "hear": await Hear(a, Out); break;
                case "times": {          // how long it takes to read what is in front now. Only numbers are written down
                    for (int i = 0; i < 4; i++) { var w = System.Diagnostics.Stopwatch.StartNew(); var see = await Task.Run(Hands.Shared.Look); double t1 = w.Elapsed.TotalMilliseconds; w.Restart(); var rep = await Task.Run(Desk.Report); double t2 = w.Elapsed.TotalMilliseconds; w.Restart(); var pic = await Task.Run(() => Hands.Shared.Picture()); Out($"  {Hands.Shared.App}: look {t1:0} ms, {see.Length} letters, {Hands.Shared.Items.Count} controls; report {t2:0} ms, {rep.Length} letters; picture {w.Elapsed.TotalMilliseconds:0} ms, {(pic?.Length ?? 0) / 1024} KB, drawn {Hands.Drawn(Hands.Shared.Url)}, little {see.Contains("(Little can be read here")}"); await Task.Delay(300); } break; }
                case "speak": {          // like holding the talk key and speaking, but the sound comes from a file and the microphone stays closed
                    using var r = new NAudio.Wave.WaveFileReader(a); var s = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(r); var b = new float[Listener.Rate / 20]; int n, k = 0; var begun = DateTime.Now; var ready = Ear.Shared.Start(false); while ((n = s.Read(b, 0, b.Length)) > 0) { Ear.Shared.Give(b[..n]); var w = begun.AddMilliseconds(50 * ++k) - DateTime.Now; if (w > TimeSpan.Zero) await Task.Delay(w); }
                    Ear.Shared.Finish(); var end = DateTime.Now; var bad = await ready; var was = h.Heard; var st = h.State; while (h.Heard == was && (st == Stage.Asking ? h.State == st : !h.Busy) && DateTime.Now - end < TimeSpan.FromSeconds(20)) await Task.Delay(20); Out($"> spoken: \"{h.Heard}\", understood {(DateTime.Now - end).TotalSeconds:0.0} s after the last word{(bad == null ? "" : ", " + bad)}"); break; } }
        } } catch (Exception e) { Out("BROKE " + e); } Out("end");
    }
#endif
}
