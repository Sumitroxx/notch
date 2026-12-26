// Native: the few calls into Windows itself that the helper needs. Nothing here decides anything.
using System.Diagnostics; using System.Runtime.InteropServices; using System.Text;
namespace Blinkline;

public readonly record struct Box(double X, double Y, double W, double H) {
    public double Right => X + W; public double Bottom => Y + H; public double MidX => X + W / 2; public double MidY => Y + H / 2;
    public bool Has(double x, double y) => x >= X && x < Right && y >= Y && y < Bottom;
    public bool Meets(Box o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
}
public static unsafe class Native {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; public readonly Box Box => new(L, T, R - L, B - T); }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public nint extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public nint extra; }
    [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public MOUSEINPUT m; [FieldOffset(0)] public KEYBDINPUT k; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public UNION u; }
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, StringBuilder s, int n);
    public delegate bool EnumProc(nint h, nint l);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc f, nint l);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint h);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] public static extern bool IsZoomed(nint h);
    [DllImport("user32")] public static extern bool IsHungAppWindow(nint h);
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32")] public static extern nint GetWindow(nint h, uint c);
    [DllImport("user32")] public static extern nint GetAncestor(nint h, uint f);
    [DllImport("user32")] public static extern nint WindowFromPoint(POINT p);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetLong(nint h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetLong(nint h, int i, nint v);
    [DllImport("user32")] public static extern bool ShowWindow(nint h, int c);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern bool BringWindowToTop(nint h);
    [DllImport("user32")] public static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int t, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string? c, string? t);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(nint h, uint a);
    [DllImport("user32")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] static extern uint SendInput(uint n, INPUT* i, int size);
    [DllImport("user32")] static extern short VkKeyScanW(char c);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int a, void* v, int n);
    [DllImport("dwmapi")] public static extern int DwmFlush();
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int size; public RECT all, work; public uint flags; }
    [DllImport("user32")] public static extern nint MonitorFromWindow(nint h, uint f);
    [DllImport("user32")] public static extern nint MonitorFromPoint(POINT p, uint f);
    [DllImport("user32")] public static extern bool GetMonitorInfoW(nint m, ref MONITORINFO i);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint m, int t, out uint x, out uint y);
    [DllImport("kernel32")] static extern nint OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    [DllImport("advapi32")] static extern bool OpenProcessToken(nint p, uint a, out nint t);
    [DllImport("advapi32")] static extern bool GetTokenInformation(nint t, int c, void* v, int n, out int got);

    public static string Title(nint h) { var s = new StringBuilder(512); GetWindowTextW(h, s, 512); return Text.Tidy(s.ToString()); }
    public static string Class(nint h) { var s = new StringBuilder(256); GetClassNameW(h, s, 256); return s.ToString(); }
    public static uint Pid(nint h) { GetWindowThreadProcessId(h, out var p); return p; }
    /// The visible edge of a window. Windows adds an unseen border around it that would make clicks miss.
    public static Box Frame(nint h) { RECT r; if (DwmGetWindowAttribute(h, 9, &r, sizeof(RECT)) == 0 && r.R > r.L) return r.Box; GetWindowRect(h, out r); return r.Box; }
    /// Hidden by Windows although it says it is visible: on another desktop, or an app that sleeps.
    public static bool Cloaked(nint h) { int c = 0; return DwmGetWindowAttribute(h, 14, &c, 4) == 0 && c != 0; }
    public static Box Work(nint h) { var i = new MONITORINFO { size = sizeof(MONITORINFO) }; GetMonitorInfoW(MonitorFromWindow(h, 2), ref i); return i.work.Box; }
    public static Box Screen(nint h) { var i = new MONITORINFO { size = sizeof(MONITORINFO) }; GetMonitorInfoW(MonitorFromWindow(h, 2), ref i); return i.all.Box; }
    public static Box Desktop => new(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
    /// The program behind a window, in small letters and without .exe.
    static readonly Dictionary<uint, (string, DateTime)> names = [];
    /// The program behind a window. An old console window belongs to the program inside it, so its kind of window tells more.
    public static string Behind(nint h) => Class(h) == "ConsoleWindowClass" ? "conhost" : Program(Pid(h));
    public static string Program(uint pid) {
        lock (names) if (names.TryGetValue(pid, out var n) && DateTime.Now - n.Item2 < TimeSpan.FromSeconds(20)) return n.Item1;
        string s; try { using var p = Process.GetProcessById((int)pid); s = p.ProcessName.ToLowerInvariant(); } catch { s = ""; }
        lock (names) { if (names.Count > 400) names.Clear(); names[pid] = (s, DateTime.Now); } return s;
    }
    /// A program that runs as administrator takes no clicks or keys from a normal one. Then it is better to say so than to click in vain.
    public static bool Above(uint pid) {
        var p = OpenProcess(0x1000, false, pid); if (p == 0) return true; try { if (!OpenProcessToken(p, 8, out var t)) return true; try { int e = 0; return GetTokenInformation(t, 20, &e, 4, out _) && e != 0 && !Environment.IsPrivilegedProcess; } finally { CloseHandle(t); } } finally { CloseHandle(p); }
    }

    // MARK: mouse and keys. Everything sent carries a mark, so the app knows its own input from yours.
    public const nint Mark = 0x424C4B;
    static void Send(params ReadOnlySpan<INPUT> l) { fixed (INPUT* p = l) SendInput((uint)l.Length, p, sizeof(INPUT)); }
    static INPUT Mouse(uint f, int x = 0, int y = 0, int d = 0) => new() { type = 0, u = new() { m = new() { dx = x, dy = y, data = (uint)d, flags = f, extra = Mark } } };
    public static void Move(double x, double y) { var d = Desktop; Send(Mouse(0x0001 | 0x8000 | 0x4000, (int)Math.Round((x - d.X) * 65535 / Math.Max(1, d.W - 1)), (int)Math.Round((y - d.Y) * 65535 / Math.Max(1, d.H - 1)))); }
    public static void Button(bool down, bool right = false) { if (GetSystemMetrics(23) != 0) right = !right; Send(Mouse(right ? down ? 8u : 16u : down ? 2u : 4u)); }          // also when left and right are swapped
    public static void Wheel(int d, bool side) => Send(Mouse(side ? 0x1000u : 0x800u, d: d));
    static INPUT Key(ushort vk, ushort scan, uint f) => new() { type = 1, u = new() { k = new() { vk = vk, scan = scan, flags = f, extra = Mark } } };
    public static void Unicode(char c) => Send(Key(0, c, 4), Key(0, c, 4 | 2));
    static readonly Dictionary<string, ushort> codes = new() { ["return"] = 13, ["tab"] = 9, ["space"] = 32, ["delete"] = 8, ["backspace"] = 8, ["escape"] = 27, ["left"] = 37, ["up"] = 38, ["right"] = 39, ["down"] = 40, ["home"] = 36, ["end"] = 35, ["pageup"] = 33, ["pagedown"] = 34, ["forwarddelete"] = 46, ["insert"] = 45, ["printscreen"] = 44, ["menu"] = 93 };
    static ushort Code(string k) { if (codes.TryGetValue(k, out var c)) return c; if (k.Length > 1 && k[0] == 'f') return (ushort)(111 + int.Parse(k[1..])); var v = VkKeyScanW(k[0]); return v == -1 ? (ushort)0 : (ushort)(v & 0xFF); }
    static readonly HashSet<ushort> wide = [33, 34, 35, 36, 37, 38, 39, 40, 45, 46, 91, 93, 44];
    public static void Down(ushort v, bool down) => Send(Key(v, 0, (down ? 0u : 2u) | (wide.Contains(v) ? 1u : 0)));
    public static bool Press(Combo c) {
        var k = Code(c.Key); if (k == 0) return false; List<ushort> hold = []; if (c.Ctrl) hold.Add(17); if (c.Alt) hold.Add(18); if (c.Shift) hold.Add(16); if (c.Win) hold.Add(91);
        foreach (var h in hold) { Down(h, true); Thread.Sleep(5); } Down(k, true); Thread.Sleep(12); Down(k, false); for (int i = hold.Count - 1; i >= 0; i--) { Thread.Sleep(5); Down(hold[i], false); } return true;
    }
    /// Brings a window to the front. Windows allows that only to whoever got the last input, so the two threads are joined for a moment.
    public static bool Front(nint h) {
        if (!IsWindow(h)) return false; if (IsIconic(h)) ShowWindow(h, 9);
        for (int i = 0; i < 4; i++) {
            if (GetForegroundWindow() == h) return true; uint me = GetCurrentThreadId(), other = GetWindowThreadProcessId(GetForegroundWindow(), out _); bool on = other != 0 && other != me && AttachThreadInput(me, other, true);
            if (i > 0) { Down(0xE8, true); Down(0xE8, false); } BringWindowToTop(h); SetForegroundWindow(h); if (on) AttachThreadInput(me, other, false); Thread.Sleep(60 + 60 * i);
        }
        var f = GetForegroundWindow(); return f == h || GetAncestor(f, 3) == GetAncestor(h, 3);
    }
}
/// Watches the mouse and the keys: when you use them yourself the helper waits, Escape stops it, and one key makes it listen.
public sealed unsafe class Senses {
    public static readonly Senses Shared = new();
    [StructLayout(LayoutKind.Sequential)] struct KB { public uint vk, scan, flags, time; public nint extra; }
    [StructLayout(LayoutKind.Sequential)] struct MS { public Native.POINT p; public uint data, flags, time; public nint extra; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint h; public uint m; public nint w, l; public uint t; public Native.POINT p; }
    delegate nint Hook(int code, nint w, nint l);
    [DllImport("user32", SetLastError = true)] static extern nint SetWindowsHookExW(int id, Hook f, nint mod, uint thread);
    [DllImport("user32")] static extern nint CallNextHookEx(nint h, int c, nint w, nint l);
    [DllImport("user32")] static extern int GetMessageW(out MSG m, nint h, uint a, uint b);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint GetModuleHandleW(string? n);
    Hook? keys, mouse; long userAt = -100000; Native.POINT last;
    public volatile bool Holding, On;
    /// The talk key: 165 is the right Alt key, 163 the right Ctrl key, 119 is F8.
    public volatile int TalkKey = 165;
    /// While this is true, Escape belongs to the helper and stops it.
    public volatile bool OwnEscape;
    public event Action? Escape; public event Action? TalkDown; public event Action<bool>? TalkUp;          // TalkUp(true): it was held alone, false: it was part of a shortcut
    public event Action<int, int, bool>? Pointer;
    bool talk, clean;
    public bool Yours { get { if (Holding && (Native.GetAsyncKeyState(1) & 0x8000) != 0) return true; return Environment.TickCount64 - Interlocked.Read(ref userAt) < 850; } }
    public long UserAt => Interlocked.Read(ref userAt);
    void Touched() => Interlocked.Exchange(ref userAt, Environment.TickCount64);
    static void Later(Action? a) { if (a != null) ThreadPool.QueueUserWorkItem(_ => a()); }          // a hook that takes long is switched off by Windows, so nothing is done inside it
    public void Start() {
        if (On) return; On = true; var t = new Thread(() => {
            keys = (c, w, l) => {
                if (c >= 0) { ref var k = ref *(KB*)l; bool own = k.extra == Native.Mark, down = w is 0x100 or 0x104;
                    if (!own && (k.flags & 0x10) == 0) {
                        if (k.vk == TalkKey) { if (down && !talk) { talk = clean = true; Later(TalkDown); } else if (!down && talk) { talk = false; if (TalkKey == 165) { Native.Down(0xE8, true); Native.Down(0xE8, false); } var ok = clean; Later(() => TalkUp?.Invoke(ok)); } }          // the silent key in between keeps Alt alone from opening the menu bar
                        else { if (down) { clean = false; if (k.vk == 27 && OwnEscape) { Later(Escape); return 1; } } Touched(); } } }
                return CallNextHookEx(0, c, w, l);
            };
            mouse = (c, w, l) => {
                if (c >= 0) { ref var m = ref *(MS*)l; if (m.extra != Native.Mark && (m.flags & 1) == 0) { if (w == 0x201) Holding = true; if (w == 0x202) Holding = false; if (w != 0x200 || Math.Abs(m.p.X - last.X) + Math.Abs(m.p.Y - last.Y) > 2) Touched(); last = m.p; if (w is 0x200 or 0x201) { int x = m.p.X, y = m.p.Y; var b = w == 0x201; Pointer?.Invoke(x, y, b); } } }
                return CallNextHookEx(0, c, w, l);
            };
            var mod = GetModuleHandleW(null); SetWindowsHookExW(13, keys, mod, 0); SetWindowsHookExW(14, mouse, mod, 0); while (GetMessageW(out _, 0, 0, 0) > 0) { }
        }) { IsBackground = true, Name = "senses", Priority = ThreadPriority.AboveNormal }; t.Start();
    }
}
