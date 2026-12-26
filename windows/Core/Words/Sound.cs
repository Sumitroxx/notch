// Sound: from the microphone's own rate down to the 16 kHz that the speech model hears. Only numbers, no microphone: the checks cover it.
namespace Blinkline;

/// Tones above 8 kHz would come back as false low ones, so they are taken out on the way. Pieces of any length give the same as the whole in one go.
public sealed class Slower(double from, double to = 16000) {
    const int Wide = 12; readonly double step = from / to; readonly List<float> kept = []; double at;
    public float[] Take(ReadOnlySpan<float> s) {
        if (step == 1) return s.ToArray(); foreach (var x in s) kept.Add(x); double reach = Wide * Math.Max(1, step), cut = .92 / Math.Max(1, step); var o = new List<float>((int)(s.Length / step) + 1);
        for (; at + reach < kept.Count; at += step) {
            double sum = 0, all = 0; for (int i = Math.Max(0, (int)Math.Ceiling(at - reach)); i <= at + reach; i++) { double d = i - at, w = .5 + .5 * Math.Cos(Math.PI * d / reach), k = w * (Math.Abs(d) < 1e-9 ? cut : Math.Sin(Math.PI * d * cut) / (Math.PI * d)); sum += k * kept[i]; all += k; }
            o.Add((float)(sum / all));
        }
        int old = (int)(at - reach) - 1; if (old > 0) { kept.RemoveRange(0, old); at -= old; } return [.. o];
    }
}

/// Tells speech from the noise of a room, by how much louder it is than the quietest moments of the last seconds. Speech always has such moments, a fan has nothing else.
public sealed class Gate(int rate = 16000) {
    readonly Queue<double> past = new(); double low, was, smooth, since, own, heard; const double Soft = .25; public double Floor { get; private set; } = .002;
    /// s: a piece of up to a tenth of a second. talking: somebody is in the middle of a sentence, so soft endings count too.
    public bool Loud(ReadOnlySpan<float> s, bool talking) {
        if (s.Length == 0) return false; double e = 0; foreach (var x in s) { low = .96 * (low + x - was); was = x; e += low * low; }          // without the rumble below the voice
        double r = Math.Sqrt(e / s.Length); past.Enqueue(r); since += (double)s.Length / rate; while (past.Count > 1 && past.Count * ((double)s.Length / rate) > 4) past.Dequeue();
        heard += (double)s.Length / rate;
        if (since > .05) { since = 0; var l = past.Order().ToArray(); Floor = Math.Max(.0004, l[l.Length / 8]); if (heard < 1.5) Floor = Math.Min(Floor, .002); }          // you may speak at once, before it knows the room
        smooth = smooth * .4 + r * .6;
        // Somebody further away, or a video, is softer than the one who speaks here. Without this a sentence would never end while others talk on.
        if (!talking) own = 0; bool loud = smooth > Math.Max(.0028, Math.Max(Floor * (talking ? 1.7 : 2.3), own * Soft)); if (loud) own = own == 0 ? smooth : own * .93 + smooth * .07; return loud;
    }
}
