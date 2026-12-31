using System.Runtime.InteropServices;
using System.Text;

namespace WhoDidThat.Recorder;

public record Proc(int Pid, string Name, DateTime? Started, int ParentPid);

/// <summary>Read-only questions to Windows. Nothing here changes or injects into another program.</summary>
static class Win
{
    public delegate void WinEvent(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint ms);
    public struct POINT { public int X, Y; }
    public struct RECT { public int L, T, R, B; }
    struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    struct LASTINPUTINFO { public uint Size, Time; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32 { public uint Size, Usage, Pid; public nint Heap; public uint Module, Threads, Parent; public int Pri; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }

    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEvent cb, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] public static extern nint GetAncestor(nint h, uint what);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint h, uint f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(nint m, ref MONITORINFO i);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint h, StringBuilder s, int n);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint h, uint flags, StringBuilder s, ref int n);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(nint h, out long create, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint s, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint s, ref PROCESSENTRY32 e);

    /// <summary>Down now, or pressed since the last time it was asked.</summary>
    public static bool Pressed(int key) => GetAsyncKeyState(key) != 0;
    public static bool Down(int key) => GetAsyncKeyState(key) < 0;
    public static string Class(nint h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }
    public static int Pid(nint h) { GetWindowThreadProcessId(h, out var p); return (int)p; }
    public static nint UnderPointer() => GetCursorPos(out var p) ? GetAncestor(WindowFromPoint(p), 2) : 0;

    public static double SinceInput()
    {
        var i = new LASTINPUTINFO { Size = 8 };
        return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Time) / 1000.0 : 1e9;
    }

    public static bool Fullscreen(nint h)
    {
        if (Class(h) is "Progman" or "WorkerW") return false;
        var i = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetWindowRect(h, out var r) && GetMonitorInfo(MonitorFromWindow(h, 2), ref i)
            && r.L <= i.Monitor.L && r.T <= i.Monitor.T && r.R >= i.Monitor.R && r.B >= i.Monitor.B;
    }

    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(nint h, int what, byte[] data, int size, out int needed);
    [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong ticks);
    /// <summary>Seconds the PC has been awake since it started. Sleep is not counted.</summary>
    public static double Awake() => QueryUnbiasedInterruptTime(out var t) ? t / 1e7 : 0;

    /// <summary>The script a program is running. The command line itself is dropped at once.</summary>
    public static string Script(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == 0) return null;
        try
        {
            NtQueryInformationProcess(h, 60, null, 0, out int size);
            if (size is < 16 or > 70000) return null;
            var data = new byte[size];
            if (NtQueryInformationProcess(h, 60, data, size, out _) != 0) return null;
            return Core.Clues.Script(Encoding.Unicode.GetString(data, 16, Math.Min(BitConverter.ToUInt16(data, 0), size - 16))); // after the 64-bit UNICODE_STRING header
        }
        finally { CloseHandle(h); }
    }

    public static string PathOf(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == 0) return null;
        try { var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : null; }
        finally { CloseHandle(h); }
    }

    public static DateTime? Started(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == 0) return null;
        try { return GetProcessTimes(h, out var c, out _, out _, out _) ? DateTime.FromFileTimeUtc(c) : null; }
        finally { CloseHandle(h); }
    }

    public static Dictionary<int, Proc> Processes()
    {
        var all = new Dictionary<int, Proc>();
        var s = CreateToolhelp32Snapshot(2, 0);
        var e = new PROCESSENTRY32 { Size = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
        for (bool ok = Process32FirstW(s, ref e); ok; ok = Process32NextW(s, ref e))
            all[(int)e.Pid] = new Proc((int)e.Pid, Path.GetFileNameWithoutExtension(e.Exe), null, (int)e.Parent);
        CloseHandle(s);
        return all;
    }
}
