// Tray: the small icon next to the clock. A click opens the panel, a right click shows Open and Quit.
using System.Runtime.InteropServices; using System.Windows; using System.Windows.Controls; using System.Windows.Interop;
namespace Blinkline;

public sealed class Tray : IDisposable {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DATA { public int size; public nint h; public uint id, flags, message; public nint icon; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip; public uint state, mask; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info; public uint version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title; public uint what; public Guid guid; public nint balloon; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint m, ref DATA d); [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string s); [DllImport("user32")] static extern nint CreateIcon(nint i, int w, int h, byte planes, byte bits, byte[] and, byte[] xor); [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    readonly HwndSource source; DATA d; readonly uint again = RegisterWindowMessageW("TaskbarCreated"); readonly ContextMenu menu = new();
    public Tray(Action open, Action quit) {
        source = new(new HwndSourceParameters("Blinkline tray") { Width = 0, Height = 0, WindowStyle = 0 }); var o = new MenuItem { Header = "Open Blinkline" }; o.Click += (_, _) => open(); var q = new MenuItem { Header = "Quit" }; q.Click += (_, _) => quit(); menu.Items.Add(o); menu.Items.Add(q);
        d = new() { size = Marshal.SizeOf<DATA>(), h = source.Handle, id = 1, flags = 7, message = 0x8001, icon = Eyes(), tip = "Blinkline", info = "", title = "" }; source.AddHook((nint h, int m, nint w, nint l, ref bool done) => { if ((uint)m == again) Shell_NotifyIconW(0, ref d); if (m == 0x8001) { int e = (int)(l & 0xFFFF); if (e == 0x202) open(); else if (e == 0x205) { SetForegroundWindow(source.Handle); menu.IsOpen = true; } } return 0; }); Shell_NotifyIconW(0, ref d);
    }
    /// Two white eyes, drawn here, so no picture file is needed.
    static nint Eyes() { const int n = 32; var c = new byte[n * n * 4]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { double e(double cx) { double u = (x + .5 - cx) / 5.2, v = (y + .5 - 16) / 8.5; return Math.Clamp((1 - Math.Sqrt(u * u + v * v)) * 5, 0, 1); } var a = (byte)(255 * Math.Max(e(9), e(23))); int i = (y * n + x) * 4; c[i] = c[i + 1] = c[i + 2] = a; c[i + 3] = a; } return CreateIcon(0, n, n, 1, 32, new byte[n * n / 8], c); }
    public void Dispose() { Shell_NotifyIconW(2, ref d); source.Dispose(); }
}
