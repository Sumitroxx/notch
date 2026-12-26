// Eyes: the two eyes that live in the notch. They follow the pointer, blink, and show how things are going.
using System.Windows; using System.Windows.Media; using System.Windows.Threading;
namespace Blinkline;

public enum Mood { Idle, Curious, Happy, Alert, Sleepy, Focused, Groove, Wink }
public sealed class Eyes : FrameworkElement {
    Mood mood; double k = 1; readonly DispatcherTimer blink = new(); readonly Random rnd = new(); readonly double[] now = new double[12], goal = new double[12]; bool shut, live; Brush ink = Kit.White(.96);
    public Eyes(double size = 1) { k = size; Width = 40 * k; Height = 22 * k; IsHitTestVisible = false; Set(Mood.Idle); goal.CopyTo(now, 0); blink.Tick += (_, _) => Blink(); IsVisibleChanged += (_, _) => { if (IsVisible) { blink.Interval = TimeSpan.FromSeconds(3); blink.Start(); } else blink.Stop(); }; }
    public Mood Mood { get => mood; set { if (value != mood) { Set(value); Go(); } } }
    // for each eye: width, height, lid from above, lid from below, tilt. Then where it looks.
    void Set(Mood m) {
        mood = m; double[] l = m switch { Mood.Curious => [9, 14.5, 0, 0, 0], Mood.Happy => [13, 13, 0, .56, 0], Mood.Alert => [12.5, 16, 0, 0, 0], Mood.Sleepy => [11, 9, .62, 0, 0], Mood.Focused => [10, 13, .34, 0, .42], Mood.Groove => [12, 11.5, 0, .54, 0], Mood.Wink => [12, 1.8, 0, 0, 0], _ => [8.5, 13, 0, 0, 0] };
        l.CopyTo(goal, 0); l.CopyTo(goal, 5); goal[9] = -goal[4]; if (m == Mood.Curious) goal[6] = 12; if (m == Mood.Wink) { goal[5] = 10; goal[6] = 14; }
    }
    public void Aim(double dx, double dy) { double d = Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), f = Math.Min(1, d / 180); bool still = mood is Mood.Happy or Mood.Groove or Mood.Sleepy; double x = Math.Round(dx / d * f * 4 * (still ? .4 : 1), 1), y = still ? 0 : Math.Round(dy / d * f * 3, 1); if (x == goal[10] && y == goal[11]) return; goal[10] = x; goal[11] = y; Go(); }
    void Blink() { blink.Interval = TimeSpan.FromSeconds(2.5 + rnd.NextDouble() * 4); if (Kit.Calm || mood is Mood.Happy or Mood.Groove or Mood.Sleepy) return; shut = true; InvalidateVisual(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) }; t.Tick += (_, _) => { t.Stop(); shut = false; InvalidateVisual(); }; t.Start(); }
    void Go() { if (Kit.Calm) { goal.CopyTo(now, 0); InvalidateVisual(); return; } if (live) return; live = true; CompositionTarget.Rendering += Step; }
    void Step(object? s, EventArgs e) { double far = 0; for (int i = 0; i < 12; i++) { var d = goal[i] - now[i]; far = Math.Max(far, Math.Abs(d)); now[i] += d * .3; } if (far < .03 || !IsVisible) { goal.CopyTo(now, 0); CompositionTarget.Rendering -= Step; live = false; } InvalidateVisual(); }
    protected override void OnRender(DrawingContext c) {
        for (int i = 0; i < 2; i++) {
            int o = i * 5; double w = (shut ? 11 : now[o]) * k, h = Math.Max(1.2, shut ? 1.6 : now[o + 1]) * k, x = (10 + i * 20 + now[10]) * k, y = (11 + now[11]) * k; var b = new Rect(x - w / 2, y - h / 2, w, h); var r = Math.Min(w, h) / 2; Geometry g = new RectangleGeometry(b, r, r);
            if (!shut && now[o + 3] > .02) g = Geometry.Combine(g, new EllipseGeometry(new Point(x, b.Bottom - h * now[o + 3] + h * .75), w * .68, h * .75), GeometryCombineMode.Exclude, null);
            if (!shut && now[o + 2] > .02) { double t = b.Top + h * now[o + 2], s = now[o + 4] * w / 2; var lid = new StreamGeometry(); using (var q = lid.Open()) { q.BeginFigure(new(b.Left - 3, b.Top - 6), true, true); q.PolyLineTo([new(b.Right + 3, b.Top - 6), new(b.Right + 3, t + s), new(b.Left - 3, t - s)], false, false); } g = Geometry.Combine(g, lid, GeometryCombineMode.Exclude, null); }
            c.DrawGeometry(ink, null, g);
        }
    }
}
