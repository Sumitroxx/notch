// Listener: turns sound into sentences, on this PC. It finds where speech begins and ends, writes along while you talk, and hands over the finished sentence.
// No Windows in here, so it is also tested on Linux with recordings.
using System.Text; using Whisper.net;
namespace Blinkline;

public sealed class Listener : IDisposable {
    public const int Rate = 16000; readonly WhisperFactory factory; readonly Lock gate = new(); readonly List<float> sound = []; readonly SemaphoreSlim busy = new(1, 1);
    double floor = .004; int voiced, quiet, sinceRead, id; bool talking, open; string text = ""; float level; int early; CancellationTokenSource? cut;
    /// How long a pause may be before the sentence counts as over, by what was said so far.
    public Func<string, double> Patience = _ => 1.0;
    /// "auto", or one language such as "en" or "hi".
    public string Tongue = "auto"; public readonly bool Lean; public Func<string>? Hint;
    public Action<string>? OnText; public Action<string>? OnDone; public Action? OnVoice; public Action<Exception>? OnError; public float Level => level;
    public bool Talking => talking; public double Took { get; private set; }
    /// The real graphics card, by the number the engine gives it. The graphics inside the processor often come first in its list, and there the big model takes eight seconds for a sentence instead of half of one.
    static readonly Lazy<int?> card = new(() => { var l = new List<string>(); using var log = Whisper.net.Logger.LogProvider.AddLogger((_, m) => { if (m != null) lock (l) l.Add(m); }); WhisperFactory.GetRuntimeInfo(); lock (l) return Hearing.Card(l); });
    public static int? Card => card.Value;
    public Listener(string model) { Lean = Card == null; factory = WhisperFactory.FromPath(model, new WhisperFactoryOptions { UseGpu = true, GpuDevice = Card ?? 0, UseFlashAttention = true }); }
    /// The very first time a graphics card needs a while to get ready, about fifteen seconds. Better before you speak than while you wait.
    public async Task Warm() { await busy.WaitAsync(); try { await Words(new float[Rate]); } catch (Exception e) { OnError?.Invoke(e); } finally { busy.Release(); } }
    public void Open() { lock (gate) { Clear(); open = true; } }
    public void Shut() { lock (gate) { open = false; Clear(); } }
    void Clear() { sound.Clear(); voiced = quiet = sinceRead = early = 0; talking = false; text = ""; id++; cut?.Cancel(); cut = null; }
    /// Ends the sentence now, for a key that is let go.
    public void Finish() { lock (gate) { if (!open) return; if (talking) Over(); else if (OnDone is { } f) Task.Run(() => f("")); } }
    /// Takes sound at 16 kHz, one channel, in small pieces.
    public void Feed(ReadOnlySpan<float> s) {
        double e = 0; foreach (var x in s) e += x * x; var r = Math.Sqrt(e / Math.Max(1, s.Length)); level = (float)(level * .6 + Math.Min(1, r * 9) * .4);
        lock (gate) {
            if (!open) return; foreach (var x in s) sound.Add(x); bool loud = r > Math.Max(.0055, floor * 3.2);
            if (!loud) floor = Math.Clamp(floor * .97 + r * .03, .0006, .03); else if (talking) floor = Math.Min(.03, floor * 1.0015);          // steady noise becomes the new silence after a while
            if (!talking) {
                voiced = loud ? voiced + s.Length : Math.Max(0, voiced - s.Length / 2); if (sound.Count > Rate * 7 / 10 && voiced == 0) sound.RemoveRange(0, sound.Count - Rate / 2);          // half a second from before is kept, or the first sound would be missing
                if (voiced > Rate * 12 / 100) { talking = true; quiet = 0; sinceRead = 0; var v = OnVoice; if (v != null) Task.Run(v); } else if (sound.Count > Rate * 2) sound.RemoveRange(0, sound.Count - Rate / 2); return;
            }
            quiet = loud ? 0 : quiet + s.Length; sinceRead += s.Length; var pause = (double)quiet / Rate;
            if (sound.Count > Rate * 28) { Over(); return; }          // it hears thirty seconds at most in one go
            if (pause > .32 && early != sound.Count - quiet) { early = sound.Count - quiet; Read(false); }          // the words are read at the start of a pause, so they are there when it is over
            else if (sinceRead > Rate * 9 / 10 && busy.CurrentCount > 0 && pause < .32) Read(false);
            if (pause > Math.Max(.45, Patience(text))) Over();
        }
    }
    void Over() { Read(true); sound.Clear(); talking = false; voiced = quiet = sinceRead = early = 0; id++; text = ""; }
    void Read(bool final) {
        sinceRead = 0; var a = sound.ToArray(); int me = id; if (final) { cut?.Cancel(); cut = null; } var c = new CancellationTokenSource(); if (!final) cut = c;
        Task.Run(async () => {
            if (final) await busy.WaitAsync(); else if (!await busy.WaitAsync(0)) return;
            try {
                var t0 = Environment.TickCount64; var t = await Words(a, c.Token); Took = (Environment.TickCount64 - t0) / 1000.0;
                if (final) { if (t.Length > 0) OnDone?.Invoke(t); else OnText?.Invoke(""); } else { lock (gate) { if (me != id) return; text = t; } OnText?.Invoke(t); }
            } catch (OperationCanceledException) { if (final) OnDone?.Invoke(""); } catch (Exception e) { OnError?.Invoke(e); } finally { busy.Release(); }
        });
    }
    /// What Whisper writes when nobody said anything.
    static bool Ghost(string t, float none) => Rx.Hit(@"^\W*(thank(s| you)( (so|very) much)?( for watching)?[^\p{L}]*|please subscribe.*|subtitles? by.*|you|bye[ -]?bye|(\[|\(|\*).*(\]|\)|\*)|♪.*)\W*$", t) && none > .35 || Rx.Hit(@"^\W*(\[[^\]]*\]|\([^)]*\)|\*[^*]*\*|♪+)?\W*$", t) || Rx.Hit("subtitles by|amara.org|thanks for watching", t);
    public async Task<string> Words(float[] a, CancellationToken stop = default) {
        if (a.Length < Rate * 11 / 10) Array.Resize(ref a, Rate * 11 / 10); var b = factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 2, 8)).WithNoContext().WithSingleSegment().WithTemperature(0).WithProbabilities();
        if (Lean) b.WithAudioContextSize(Math.Clamp((a.Length / Rate + 3) * 50, 384, 1500));          // without a graphics card only the part with sound is worked through, not always thirty seconds
        if (Tongue == "auto") b.WithLanguageDetection(); else b.WithLanguage(Tongue); if (Hint?.Invoke() is { Length: > 0 } h) b.WithPrompt(h); await using var p = b.Build(); var o = new StringBuilder(); await foreach (var s in p.ProcessAsync(a, stop)) if (!Ghost(s.Text, s.NoSpeechProbability)) o.Append(s.Text); return Text.Tidy(o.ToString());
    }
    public void Dispose() { Shut(); factory.Dispose(); }
}
