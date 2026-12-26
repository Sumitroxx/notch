// Mirror: the camera, flipped like a real mirror. Nothing is recorded, and the camera is on only while you look.
using System.Runtime.InteropServices.WindowsRuntime; using System.Threading; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using Windows.Graphics.Imaging; using Windows.Media.Capture; using Windows.Media.Capture.Frames; using Windows.Media.MediaProperties;
namespace Blinkline;

public class Mirror : Grid {
    MediaCapture? camera; MediaFrameReader? reader; WriteableBitmap? picture; byte[] points = []; int waiting; bool gone; readonly Border glass = new() { CornerRadius = new(20), Background = Kit.White(0.06) }; readonly TextBlock says = Kit.Soft("Starting the camera", 13).At(HorizontalAlignment.Center);
    public Mirror(Action done) { Height = 340; Children.Add(glass); Children.Add(says); Children.Add(new Border { Height = 28, CornerRadius = new(14), Background = Kit.Of(Kit.Hex(0, 0.55)), Padding = new(12, 0, 12, 1), Margin = new(12), Child = Kit.Bold("Only you can see this", 12) }.At(HorizontalAlignment.Left, VerticalAlignment.Bottom)); Children.Add(new Chip("Done", done, Glyphs.Close, true) { Margin = new(12) }.At(HorizontalAlignment.Right, VerticalAlignment.Bottom)); }
    public async void Start() {
        try {
            var c = camera = new(); await c.InitializeAsync(new() { StreamingCaptureMode = StreamingCaptureMode.Video, MemoryPreference = MediaCaptureMemoryPreference.Cpu }); if (gone) { c.Dispose(); return; }
            var s = c.FrameSources.Values.Where(x => x.Info.SourceKind == MediaFrameSourceKind.Color).OrderBy(x => x.Info.MediaStreamType == MediaStreamType.VideoPreview ? 0 : 1).First(); var r = reader = await c.CreateFrameReaderAsync(s, MediaEncodingSubtypes.Bgra8); r.FrameArrived += Frame; await r.StartAsync(); if (gone) Stop();
        } catch (UnauthorizedAccessException) { says.Text = "Allow the camera in Windows Settings, under Privacy"; } catch { says.Text = "No camera here"; }
    }
    void Frame(MediaFrameReader r, MediaFrameArrivedEventArgs e) {
        if (gone || Interlocked.Exchange(ref waiting, 1) == 1) return; try {          // one picture at a time, late ones are dropped
            using var f = r.TryAcquireLatestFrame(); using var b = f?.VideoMediaFrame?.SoftwareBitmap; if (b == null) { waiting = 0; return; } using var made = b.BitmapPixelFormat == BitmapPixelFormat.Bgra8 ? null : SoftwareBitmap.Convert(b, BitmapPixelFormat.Bgra8); var s = made ?? b; int w = s.PixelWidth, h = s.PixelHeight; if (points.Length != w * h * 4) points = new byte[w * h * 4]; s.CopyToBuffer(points.AsBuffer());
            Dispatcher.BeginInvoke(() => { try { if (gone) return; if (picture == null || picture.PixelWidth != w || picture.PixelHeight != h) { picture = new(w, h, 96, 96, PixelFormats.Bgr32, null); glass.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, RelativeTransform = new ScaleTransform(-1, 1, 0.5, 0.5) }; says.Show(false); } picture.WritePixels(new(0, 0, w, h), points, w * 4, 0); } finally { waiting = 0; } });
        } catch { waiting = 0; }
    }
    public void Stop() { gone = true; var r = reader; var c = camera; reader = null; camera = null; Task.Run(async () => { try { if (r != null) { r.FrameArrived -= Frame; await r.StopAsync(); r.Dispose(); } } catch { } try { c?.Dispose(); } catch { } }); }
}
