// Ear and voice: the microphone, the speech model on this PC, and speaking short answers. No sound ever leaves the PC and none is stored.
using System.IO; using System.Net.Http; using System.Security.Cryptography; using NAudio.CoreAudioApi; using NAudio.Wave;
namespace Blinkline;

public sealed class Ear {
    public static readonly Ear Shared = new(); volatile Listener? l; readonly List<float> early = []; bool loading, ended; WasapiCapture? mic; readonly SemaphoreSlim gate = new(1, 1); long deaf; (int from, Slower by)? slower; readonly List<float> piece = [];
    public Action<string>? OnText, OnDone, Note; public Action? OnVoice; public Func<string, double> Patience = _ => 1; public Func<string>? Hint; public Func<bool> Held = () => false; public bool Open { get; private set; } public float Level => l?.Level ?? 0; public bool Talking => l?.Talking ?? false; public string Engine { get; private set; } = "";
    /// The models, with their size and fingerprint. A download that isn't exactly this is thrown away.
    public record Model(string File, long Size, string Sum, string About);
    public static readonly Model Big = new("ggml-large-v3-turbo-q5_0.bin", 574041195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "best, for PCs with a graphics card (574 MB)");
    public static readonly Model Small = new("ggml-small-q5_1.bin", 190085487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb", "smaller, for PCs without one (190 MB)");
    static string Folder => Path.Combine(Paths.Local, "models"); public static string At(Model m) => Path.Combine(Folder, m.File); static bool Here(Model m) => new FileInfo(At(m)) is { Exists: true } f && f.Length == m.Size;
    /// A real graphics card, not the one inside the processor.
    public static bool Card { get { try { using var s = new System.Management.ManagementObjectSearcher("select Name from Win32_VideoController"); foreach (var o in s.Get()) if (Rx.Hit(@"nvidia|geforce|radeon rx|\barc\b.*\d", o["Name"]?.ToString() ?? "")) return true; } catch { } return false; } }
    public static Model Fits => Prefs.Str("earModel", "") switch { "big" => Big, "small" => Small, _ => Card ? Big : Small };
    public static bool Ready => Here(Fits); public static double Progress { get; private set; } = -1;
    /// Gets the model once, after you pressed the button for it.
    public static async Task<string?> Fetch(Action<double>? step = null) {
        var m = Fits; if (Here(m)) return null; if (Progress >= 0) return "It is already downloading."; Directory.CreateDirectory(Folder); var part = At(m) + ".part"; Progress = 0;
        try {
            using var h = new HttpClient { Timeout = TimeSpan.FromMinutes(60) }; using var r = await h.GetAsync("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/" + m.File, HttpCompletionOption.ResponseHeadersRead); if (!r.IsSuccessStatusCode) return $"The download was refused ({(int)r.StatusCode}). Try again later.";
            using (var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)) { await using (var s = await r.Content.ReadAsStreamAsync()) await using (var f = File.Create(part)) { var b = new byte[1 << 17]; long got = 0; int n; while ((n = await s.ReadAsync(b)) > 0) { got += n; if (got > m.Size) return "The download is not the expected file, so it was thrown away."; sum.AppendData(b, 0, n); await f.WriteAsync(b.AsMemory(0, n)); Progress = (double)got / m.Size; step?.Invoke(Progress); } } if (Convert.ToHexStringLower(sum.GetHashAndReset()) != m.Sum) return "The download is not the expected file, so it was thrown away."; }
            File.Move(part, At(m), true); _ = Shared.Prepare(); return null;
        } catch (Exception e) { return "The download stopped: " + e.Message; } finally { Progress = -1; try { File.Delete(part); } catch { } }
    }
    /// Loads the model right after the download, so the slow first time is over before you speak.
    public async Task Prepare() { await gate.WaitAsync(); try { if (l == null && Ready) { await Load(); await l!.Warm(); Note?.Invoke("speech is ready"); } } catch (Exception e) { Note?.Invoke("speech model: " + e.Message); } finally { gate.Release(); } }
    async Task Load() { var m = Fits; var x = await Task.Run(() => new Listener(At(m))); Engine = Whisper.net.LibraryLoader.RuntimeOptions.LoadedLibrary?.ToString() ?? ""; x.OnError = e => Note?.Invoke("speech: " + e.Message); x.OnMeasured = s => Note?.Invoke(s); Note?.Invoke($"speech runs on {Engine}, {(Listener.Card is { } c ? "graphics card " + c : "no graphics card")}, with {m.File}"); l = x; }
    /// Opens the microphone. Returns null when it listens, or what is missing. sound: false in a test, which gives the sound itself.
    public async Task<string?> Start(bool sound = true) {
        await gate.WaitAsync(); try {
            if (Open) return null; if (!Ready) return "The speech model isn't here yet\nOpen Settings, Blinky, and press Get it"; Open = true; lock (early) { early.Clear(); loading = true; ended = false; }
            try {
                if (sound && mic == null) { using var e = new MMDeviceEnumerator(); var d = e.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); mic = new WasapiCapture(d, true, 50); mic.DataAvailable += Take; mic.RecordingStopped += (_, x) => { if (x.Exception != null) { Note?.Invoke("microphone: " + x.Exception.Message); var was = Open; Drop(); if (was) { Open = false; _ = Task.Run(async () => { await Task.Delay(700); await Start(); }); } } }; }          // another microphone was plugged in
                if (sound) mic!.StartRecording();
            } catch (Exception e) { Open = false; Drop(); Note?.Invoke("microphone: " + e.Message); return e is UnauthorizedAccessException || e.HResult == unchecked((int)0x80070005) ? "Windows blocks the microphone\nSettings, Privacy, Microphone, desktop apps: On" : "No microphone was found"; }
            // The microphone is open first. What you say while the model still loads is kept and read then.
            if (l == null) try { await Load(); } catch (Exception e) { Stop(); Note?.Invoke("speech model: " + e.Message); return "The speech model can't be loaded\n" + e.Message.Pre(80); }
            var x = l!; x.OnText = t => { if (Open) OnText?.Invoke(t); }; x.OnDone = t => { if (Open || t.Length > 0) OnDone?.Invoke(t); }; x.OnVoice = () => OnVoice?.Invoke(); x.Patience = t => Patience(t); x.Hint = () => Hint?.Invoke() ?? ""; x.Tongue = Prefs.Str("tongue", "auto"); x.Likely = Likely; x.Held = () => Held();
            lock (early) { loading = false; if (!Open) return null; x.Open(); var a = early.ToArray(); for (int i = 0; i < a.Length; i += Listener.Rate / 20) x.Feed(a.AsSpan(i, Math.Min(Listener.Rate / 20, a.Length - i))); early.Clear(); if (ended) x.Finish(); } return null;
        } finally { gate.Release(); }
    }
    /// The languages set in Windows, then English and Hindi, which Blinky's own commands know.
    static string[] Likely { get { var l = new List<string>(); try { l.AddRange(Windows.System.UserProfile.GlobalizationPreferences.Languages.Select(x => x.Split('-')[0].ToLowerInvariant())); } catch { } return [.. l.Append("en").Append("hi").Where(x => x.Length == 2).Distinct()]; } }
    void Drop() { var m = mic; mic = null; try { m?.Dispose(); } catch { } }
    public void Stop() { Open = false; lock (early) early.Clear(); l?.Shut(); try { mic?.StopRecording(); } catch { } }
    public void Finish() { lock (early) { if (loading) ended = true; else l?.Finish(); } }
    internal void Give(float[] s) { lock (early) { if (!loading) l?.Feed(s); else if (early.Count < Listener.Rate * 28) early.AddRange(s); } }
    /// While it speaks itself, it doesn't listen to its own voice.
    public void Deaf(double s) { Interlocked.Exchange(ref deaf, Math.Max(Interlocked.Read(ref deaf), Environment.TickCount64 + (long)(s * 1000))); }
    void Take(object? o, WaveInEventArgs a) {
        if (!Open || mic is not { } m || Environment.TickCount64 < Interlocked.Read(ref deaf)) return; var f = m.WaveFormat; int size = f.BlockAlign, n = a.BytesRecorded / size, ch = f.Channels, bits = f.BitsPerSample; var b = a.Buffer; piece.Clear();
        float One(int i) { float s = 0; for (int c = 0; c < ch; c++) { int p = i * size + c * bits / 8; s += bits == 32 ? BitConverter.ToSingle(b, p) : bits == 16 ? BitConverter.ToInt16(b, p) / 32768f : 0; } return s / ch; }
        for (int i = 0; i < n; i++) piece.Add(One(i)); if (slower is not { } r || r.from != f.SampleRate) { slower = (f.SampleRate, new(f.SampleRate)); Note?.Invoke($"microphone gives {f.SampleRate} Hz, {ch} channels, {bits} bits"); } var o16 = slower!.Value.by.Take(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(piece)); if (o16.Length > 0) Give(o16);
    }
}
/// Speaks the first line of an answer with the voices that Windows has.
public static class Voice {
    static Windows.Media.SpeechSynthesis.SpeechSynthesizer? s; static WaveOutEvent? player; static readonly SemaphoreSlim one = new(1, 1); static int turn;
    public static bool Speaking => player?.PlaybackState == PlaybackState.Playing;
    public static async void Say(string t) {
        if (string.IsNullOrWhiteSpace(t)) return; int me = ++turn; Hush(); await one.WaitAsync(); try {
            if (me != turn) return; s ??= new(); bool hindi = t.Any(c => c is >= '\u0900' and <= '\u097F'); var want = Prefs.Str("voice", ""); var all = Windows.Media.SpeechSynthesis.SpeechSynthesizer.AllVoices; s.Voice = (hindi ? all.FirstOrDefault(v => v.Language.StartsWith("hi")) : null) ?? all.FirstOrDefault(v => v.DisplayName == want) ?? all.FirstOrDefault(v => v.Language == "en-IN") ?? Windows.Media.SpeechSynthesis.SpeechSynthesizer.DefaultVoice; s.Options.SpeakingRate = 1.12; s.Options.AppendedSilence = Windows.Media.SpeechSynthesis.SpeechAppendedSilence.Min;
            using var st = await s.SynthesizeTextToStreamAsync(t.Pre(300)); var mem = new MemoryStream(); await st.AsStreamForRead().CopyToAsync(mem); mem.Position = 0; if (me != turn) return; var r = new WaveFileReader(mem); player = new WaveOutEvent { DesiredLatency = 120 }; player.Init(r); Ear.Shared.Deaf(r.TotalTime.TotalSeconds + .35); player.Play();
        } catch { try { using var old = new System.Speech.Synthesis.SpeechSynthesizer(); old.SetOutputToDefaultAudioDevice(); Ear.Shared.Deaf(1.5); await Task.Run(() => old.Speak(t.Pre(300))); } catch { } } finally { one.Release(); }
    }
    public static void Hush() { try { player?.Stop(); } catch { } }
    /// A small sound that Windows already has.
    public static void Chime(bool question = false) { try { (question ? System.Media.SystemSounds.Exclamation : System.Media.SystemSounds.Asterisk).Play(); } catch { } }
}
