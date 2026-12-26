// Pc: what the pages and the voice helper can ask of this PC. Every call answers calmly: null or false means "not available here".
using System.Collections.Concurrent; using System.Diagnostics; using System.IO; using System.Management; using System.Net.NetworkInformation; using System.Runtime.InteropServices; using System.Threading; using System.Windows.Media; using Microsoft.Win32;
namespace Blinkline;

public static class Pc {
    static T? Try<T>(Func<T?> f) { try { return f(); } catch { return default; } }
    static bool Did(Action f) { try { f(); return true; } catch { return false; } }

    // MARK: sound
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceList;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDeviceList { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out nint all); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(in Guid id, int context, nint p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int access, out IProps p); }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IProps { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out Key k); [PreserveSig] int GetValue(in Key k, out Variant v); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVolume {
        [PreserveSig] int RegisterControlChangeNotify(nint p); [PreserveSig] int UnregisterControlChangeNotify(nint p); [PreserveSig] int GetChannelCount(out int n); [PreserveSig] int SetMasterVolumeLevel(float db, in Guid c); [PreserveSig] int SetMasterVolumeLevelScalar(float v, in Guid c); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(int n, float db, in Guid c); [PreserveSig] int SetChannelVolumeLevelScalar(int n, float v, in Guid c); [PreserveSig] int GetChannelVolumeLevel(int n, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int n, out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, in Guid c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct Key { public Guid id; public int n; }
    [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort type, a, b, c; public nint p, q; }
    [DllImport("ole32")] static extern int PropVariantClear(ref Variant v);
    static IDevice? Device(bool mic) => Try(() => ((IDeviceList)new DeviceList()).GetDefaultAudioEndpoint(mic ? 1 : 0, mic ? 2 : 1, out var d) == 0 ? d : null);          // the mic that calls use, the speakers that music uses
    /// Runs away from the window's own thread, so the same call works from everywhere.
    static T? Sound<T>(bool mic, Func<IVolume, T?> f) => Try(() => Task.Run(() => Device(mic) is { } d && d.Activate(typeof(IVolume).GUID, 23, 0, out var o) == 0 ? f((IVolume)o) : default).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult());
    /// 0 to 1, or null when there are no speakers.
    public static double? Volume => Sound<double?>(false, v => v.GetMasterVolumeLevelScalar(out var x) == 0 ? x : null);
    public static bool SetVolume(double x) => Sound<bool?>(false, v => { x = Math.Clamp(x, 0, 1); var ok = v.SetMasterVolumeLevelScalar((float)x, Guid.Empty) == 0; if (ok && x > 0) v.SetMute(false, Guid.Empty); return ok; }) ?? false;
    public static bool? Muted => Sound<bool?>(false, v => v.GetMute(out var m) == 0 ? m : null);
    public static bool SetMuted(bool on) => Sound<bool?>(false, v => v.SetMute(on, Guid.Empty) >= 0) ?? false;
    public static bool? MicMuted => Sound<bool?>(true, v => v.GetMute(out var m) == 0 ? m : null);
    public static bool SetMicMuted(bool on) => Sound<bool?>(true, v => v.SetMute(on, Guid.Empty) >= 0) ?? false;
    /// "Speakers", "Headphones", without the long name of the sound card.
    public static string? Speaker => Try(() => Task.Run(() => {
        if (Device(false) is not { } d || d.OpenPropertyStore(0, out var p) != 0) return null; var k = new Key { id = new("a45c254e-df1c-4efd-8020-67d146a850e0"), n = 14 }; if (p.GetValue(k, out var v) != 0) return null;
        try { var s = v.type == 31 ? Marshal.PtrToStringUni(v.p) : null; var i = s?.IndexOf(" (") ?? -1; return i > 0 ? s![..i] : s; } finally { PropVariantClear(ref v); }
    }).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult());
    /// True while an app records from the microphone, which almost always means a call. Windows notes it for its own privacy page.
    public static bool MicInUse => Try(() => {
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone"); if (root == null) return false;
        static bool any(RegistryKey k) => k.GetSubKeyNames().Any(n => { using var s = k.OpenSubKey(n); return s != null && (s.GetValue("LastUsedTimeStart") is long a && a > 0 && s.GetValue("LastUsedTimeStop") is long b && b == 0 && !Mine(n) || n == "NonPackaged" && any(s)); }); return any(root);
    });
    static bool Mine(string key) => Environment.ProcessPath is { } p && key.Replace('#', '\\').Equals(p, StringComparison.OrdinalIgnoreCase);

    // MARK: brightness. A laptop's own screen goes through WMI, a separate monitor through its cable. Both are slow, so call them away from the window.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor { public nint h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
    delegate bool EachMonitor(nint m, nint dc, nint r, nint l);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(nint dc, nint clip, EachMonitor f, nint l);
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint m, out uint n);
    [DllImport("dxva2", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(nint m, uint n, [Out] Monitor[] l);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitors(uint n, Monitor[] l);
    [DllImport("dxva2")] static extern bool GetMonitorBrightness(nint h, out uint min, out uint now, out uint max);
    [DllImport("dxva2")] static extern bool SetMonitorBrightness(nint h, uint v);
    static readonly Lock light = new(); static int how;          // 0 not known yet, 1 laptop, 2 monitor, 3 neither
    static double? Cable(double? set) {
        double? got = null; var l = new List<nint>(); EnumDisplayMonitors(0, 0, (m, _, _, _) => { l.Add(m); return true; }, 0);
        foreach (var m in l) { if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out var n) || n == 0) continue; var p = new Monitor[n]; if (!GetPhysicalMonitorsFromHMONITOR(m, n, p)) continue;
            try { foreach (var x in p) if (GetMonitorBrightness(x.h, out var a, out var v, out var b) && b > a) { if (set is { } s && !SetMonitorBrightness(x.h, (uint)Math.Round(a + s * (b - a)))) continue; got ??= set ?? (double)(v - a) / (b - a); } } finally { DestroyPhysicalMonitors(n, p); } }
        return got;
    }
    static double? Panel(double? set) {
        if (set is { } s) { using var q = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"); foreach (ManagementObject o in q.Get()) using (o) { o.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Round(s * 100)]); return s; } }
        else { using var q = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"); foreach (ManagementObject o in q.Get()) using (o) return Convert.ToDouble(o["CurrentBrightness"]) / 100; }
        return null;
    }
    static double? Light(double? set) { lock (light) {
        if (how is 0 or 1) { var v = Try(() => Panel(set)); if (v != null) { how = 1; return v; } if (how == 1) return null; }
        if (how is 0 or 2) { var v = Try(() => Cable(set)); if (v != null) { how = 2; return v; } if (how == 0) how = 3; }
        return null;
    } }
    /// Look again, for example after a monitor was plugged in.
    public static void LookForScreens() { lock (light) how = 0; }
    /// 0 to 1, or null when no screen can be asked. Can take a moment.
    public static double? Brightness => Light(null);
    public static bool SetBrightness(double x) => Light(Math.Clamp(x, 0, 1)) != null;
    static readonly Newest dim = new(x => SetBrightness(x)), loud = new(x => SetVolume(x));
    /// For sliders: only the newest wish counts, so it never lags behind your hand.
    public static void DimTo(double x) => dim.Put(Math.Clamp(x, 0, 1)); public static void VolumeTo(double x) => loud.Put(Math.Clamp(x, 0, 1));
    sealed class Newest(Action<double> f) {
        double wish = -1; int busy;
        public void Put(double x) { Volatile.Write(ref wish, x); if (Interlocked.Exchange(ref busy, 1) == 1) return; Task.Run(() => { do { double w; while ((w = Interlocked.Exchange(ref wish, -1)) >= 0) Did(() => f(w)); Volatile.Write(ref busy, 0); } while (Volatile.Read(ref wish) >= 0 && Interlocked.Exchange(ref busy, 1) == 0); }); }
    }

    // MARK: switches
    const string look = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessageW(nint h, uint m, nint w, string l);
    public static bool? DarkMode => Try<bool?>(() => { using var k = Registry.CurrentUser.OpenSubKey(look); return k?.GetValue("AppsUseLightTheme") is int i ? i == 0 : null; });
    public static bool SetDarkMode(bool on) => Did(() => { using var k = Registry.CurrentUser.CreateSubKey(look); k.SetValue("AppsUseLightTheme", on ? 0 : 1, RegistryValueKind.DWord); k.SetValue("SystemUsesLightTheme", on ? 0 : 1, RegistryValueKind.DWord); SendNotifyMessageW(0xFFFF, 0x1A, 0, "ImmersiveColorSet"); });

    [DllImport("kernel32")] static extern uint SetThreadExecutionState(uint f);
    static BlockingCollection<uint>? awake; static Timer? sleepy; static readonly Lock cup = new();
    public static bool KeepAwake { get; private set; } public static DateTime? AwakeUntil { get; private set; }
    public static event Action? AwakeChanged;
    /// Keeps the PC and its screen on. The wish belongs to the thread that says it, so one quiet thread of its own holds it.
    public static bool SetKeepAwake(bool on, TimeSpan? during = null) {
        lock (cup) {
            if (awake == null) { var q = awake = []; new Thread(() => { foreach (var f in q.GetConsumingEnumerable()) Did(() => SetThreadExecutionState(f)); }) { IsBackground = true, Name = "awake" }.Start(); }
            awake.Add(on ? 0x80000003u : 0x80000000u); KeepAwake = on; sleepy?.Dispose(); sleepy = null; AwakeUntil = on && during is { } d ? DateTime.Now + d : null; if (AwakeUntil != null) sleepy = new(_ => SetKeepAwake(false), null, during!.Value, Timeout.InfiniteTimeSpan);
        }
        Did(() => AwakeChanged?.Invoke()); return true;
    }
    [DllImport("user32")] static extern bool LockWorkStation();
    public static bool Lock() => Try(() => LockWorkStation());
    [DllImport("user32")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string c, string? t);
    /// Only the screen goes dark. The next move of the mouse brings it back.
    public static bool ScreenOff() => Try(() => FindWindowW("Shell_TrayWnd", null) is var h && h != 0 && PostMessageW(h, 0x112, 0xF170, 2));
    [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint flags, nint extra);
    /// The same as Windows + Shift + S. Close the panel first, or it is in the picture.
    public static bool Screenshot() => Did(() => { foreach (var k in new byte[] { 0x5B, 0x10, 0x53 }) keybd_event(k, 0, 0, 0); foreach (var k in new byte[] { 0x53, 0x10, 0x5B }) keybd_event(k, 0, 2, 0); });
    /// One page of Windows Settings, such as "bluetooth" or "ms-settings:display". Nothing else can be opened with it.
    public static bool OpenSettings(string uri = "") { var u = uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ? uri[12..] : uri; return u.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') && Start("ms-settings:" + u); }
    internal static bool Start(string what, string args = "") => Did(() => Process.Start(new ProcessStartInfo(what, args) { UseShellExecute = true })?.Dispose());

    /// True, false, or null when there is no Wi-Fi here.
    public static async Task<bool?> Wifi() { try { return await Radio() is { } r ? r.State == Windows.Devices.Radios.RadioState.On : null; } catch { return null; } }
    public static async Task<bool> SetWifi(bool on) { try { return await Radio() is { } r && await r.SetStateAsync(on ? Windows.Devices.Radios.RadioState.On : Windows.Devices.Radios.RadioState.Off) == Windows.Devices.Radios.RadioAccessStatus.Allowed; } catch { return false; } }
    static async Task<Windows.Devices.Radios.Radio?> Radio() => (await Windows.Devices.Radios.Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == Windows.Devices.Radios.RadioKind.WiFi);

    // MARK: battery, processor, memory, network, disk
    [StructLayout(LayoutKind.Sequential)] struct Power { public byte plug, flag, percent, saver; public int left, full; }
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out Power p);
    public sealed record BatteryState(int Percent, bool Plugged, bool Charging, TimeSpan? Left);
    /// Null on a PC without one.
    public static BatteryState? Battery => Try(() => GetSystemPowerStatus(out var p) && (p.flag & 128) == 0 && p.flag != 255 && p.percent <= 100 ? new BatteryState(p.percent, p.plug == 1, (p.flag & 8) != 0, p.plug != 1 && p.left > 0 ? TimeSpan.FromSeconds(p.left) : null) : null);
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    static readonly Lock count = new(); static (long idle, long all) ticks; static double cpu;
    /// 0 to 1 since the last time it was asked.
    public static double Cpu { get { lock (count) { if (!GetSystemTimes(out var i, out var k, out var u)) return cpu; var all = k + u; if (all > ticks.all && ticks.all > 0) cpu = Math.Clamp(1 - (double)(i - ticks.idle) / (all - ticks.all), 0, 1); ticks = (i, all); return cpu; } } }
    [StructLayout(LayoutKind.Sequential)] struct Ram { public uint size, load; public ulong all, free, pageAll, pageFree, virtAll, virtFree, ext; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Ram m);
    public static (double used, double total) Memory { get { var m = new Ram { size = (uint)Marshal.SizeOf<Ram>() }; return Try(() => GlobalMemoryStatusEx(ref m)) ? (m.all - m.free, m.all) : (0, 0); } }
    static (long down, long up, long at) net;
    /// Bytes per second since the last time it was asked.
    public static (double down, double up) Network { get { lock (count) return Try(() => {
        long d = 0, u = 0; foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)) { var s = n.GetIPStatistics(); d += s.BytesReceived; u += s.BytesSent; }
        var now = Environment.TickCount64; var old = net; net = (d, u, now); var t = (now - old.at) / 1000.0; return old.at == 0 || t < 0.2 || t > 30 ? (0.0, 0.0) : (Math.Max(0, (d - old.down) / t), Math.Max(0, (u - old.up) / t));
    }); } }
    public static (double free, double total) Disk => Try(() => { var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!); return ((double)d.AvailableFreeSpace, (double)d.TotalSize); });

    public sealed record AppUse(string Name, string Key, string? File, double Memory, double Cpu, bool CanQuit);
    static readonly Dictionary<string, (string name, string? file)> named = []; static Dictionary<int, double> spent = []; static long spentAt;
    /// The apps that use the most memory, all their processes added up. Takes a moment.
    public static IReadOnlyList<AppUse> TopApps(int most = 6) { lock (named) {
        var now = new Dictionary<int, double>(); var by = new Dictionary<string, (double mem, double cpu, bool window, int pid)>(); var at = Environment.TickCount64; var dt = spentAt == 0 ? 0 : (at - spentAt) / 1000.0; spentAt = at;
        foreach (var p in Try(Process.GetProcesses) ?? []) using (p) try {
            if (p.Id <= 4) continue; var k = p.ProcessName; if (k is "Memory Compression" or "Registry" or "Secure System") continue; double mem = p.PrivateMemorySize64 is > 0 and var own ? own : p.WorkingSet64, c = Try(() => p.TotalProcessorTime.TotalSeconds); now[p.Id] = c;
            var o = by.GetValueOrDefault(k); by[k] = (o.mem + mem, o.cpu + (dt > 0 && spent.TryGetValue(p.Id, out var was) ? Math.Max(0, c - was) / dt / Environment.ProcessorCount : 0), o.window || Try(() => p.MainWindowHandle != 0), o.pid == 0 ? p.Id : o.pid);
        } catch { }
        spent = now; return [.. by.OrderByDescending(x => x.Value.mem).Take(most).Select(x => { var n = Name(x.Key, x.Value.pid); return new AppUse(n.name, x.Key, n.file, x.Value.mem, x.Value.cpu, x.Value.window && x.Key is not ("explorer" or "dwm") && x.Value.pid != Environment.ProcessId); })];
    } }
    static (string name, string? file) Name(string key, int pid) {
        if (named.TryGetValue(key, out var n)) return n; string? file = Try(() => { using var p = Process.GetProcessById(pid); return p.MainModule?.FileName; }), t = file == null ? null : Try(() => FileVersionInfo.GetVersionInfo(file).FileDescription)?.Trim();
        return named[key] = (string.IsNullOrEmpty(t) || t.Length > 40 ? key.Length > 0 ? char.ToUpperInvariant(key[0]) + key[1..] : key : t, file);
    }
    /// Asks an app to close, like clicking its X. It can still ask to save.
    public static bool Quit(string key) { bool any = false; foreach (var p in Try(() => Process.GetProcessesByName(key)) ?? []) using (p) any |= Try(() => p.CloseMainWindow()); return any; }

    // MARK: start with Windows
    const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool StartsWithWindows => Try(() => { using var k = Registry.CurrentUser.OpenSubKey(run); return k?.GetValue("Blinkline") is string s && Environment.ProcessPath is { } p && s.Contains(p, StringComparison.OrdinalIgnoreCase); });
    public static bool SetStartWithWindows(bool on) => Did(() => { using var k = Registry.CurrentUser.CreateSubKey(run); if (on) k.SetValue("Blinkline", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Blinkline", false); });

    // MARK: read aloud, with the voices Windows already has
    static Windows.Media.Playback.MediaPlayer? voice; static int turn; public static bool Reading { get; private set; } public static event Action? ReadingChanged;
    public static async Task<bool> ReadAloud(string text) {
        StopReading(); if (string.IsNullOrWhiteSpace(text)) return false; var mine = ++turn;
        try {
            using var s = new Windows.Media.SpeechSynthesis.SpeechSynthesizer(); var sound = await s.SynthesizeTextToStreamAsync(text.Length > 20000 ? text[..20000] : text); if (mine != turn) return true;
            var p = voice = new() { AudioCategory = Windows.Media.Playback.MediaPlayerAudioCategory.Speech }; p.CommandManager.IsEnabled = false; void end() { if (mine == turn) StopReading(); } p.MediaEnded += (_, _) => end(); p.MediaFailed += (_, _) => end();
            p.Source = Windows.Media.Core.MediaSource.CreateFromStream(sound, sound.ContentType); Reading = true; p.Play(); Did(() => ReadingChanged?.Invoke()); return true;
        } catch { StopReading(); return false; }
    }
    public static void StopReading() { turn++; var p = voice; voice = null; if (p != null) Task.Run(() => Did(() => { p.Pause(); p.Dispose(); })); if (Reading) { Reading = false; Did(() => ReadingChanged?.Invoke()); } }

    // MARK: bring the window of a program to the front, also when it runs inside a terminal
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Entry { public uint size, use, pid; public nint heap; public uint module, threads, parent; public int pri; public uint flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
    [DllImport("kernel32")] static extern nint CreateToolhelp32Snapshot(uint f, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint h, ref Entry e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint h, ref Entry e);
    [DllImport("kernel32")] static extern bool CloseHandle(nint h);
    [DllImport("user32")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] static extern bool ShowWindow(nint h, int c);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    public static bool Front(int pid) => Try(() => {
        var up = new Dictionary<int, int>(); var s = CreateToolhelp32Snapshot(2, 0); if (s == -1) return false; try { var e = new Entry { size = (uint)Marshal.SizeOf<Entry>() }; for (var ok = Process32FirstW(s, ref e); ok; ok = Process32NextW(s, ref e)) up[(int)e.pid] = (int)e.parent; } finally { CloseHandle(s); }
        for (int i = 0; i < 14 && pid > 4; i++) { var h = Try(() => { using var p = Process.GetProcessById(pid); return p.ProcessName == "explorer" ? 0 : p.MainWindowHandle; }); if (h != 0) { if (IsIconic(h)) ShowWindow(h, 9); return SetForegroundWindow(h); } if (!up.TryGetValue(pid, out pid)) return false; }
        return false;
    });
}
