// Test program that misbehaves on purpose and writes down what it did, so the probe can be scored against the truth.
//   Troublemaker steal  <count> <truth.jsonl>
//   Troublemaker flash  <count> <truth.jsonl>
//   Troublemaker nosleep <seconds>
//   Troublemaker game    <count> <truth.jsonl> <calm seconds>   steals from a full-screen game, never while an anti-cheat runs
//   Troublemaker fakegame <seconds>                             a black full-screen window, to try the above without a game
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

static class Program
{
    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length < 2) return 1;
        int n = int.Parse(a[1]);
        switch (a[0])
        {
            case "steal":
                for (int i = 0; i < n; i++)
                {
                    // Every second time a brand-new process does it, like an updater that just started.
                    if (i % 2 == 0) StealOnce(a[2]);
                    else Process.Start(new ProcessStartInfo(Environment.ProcessPath) { ArgumentList = { "once", "1", a[2] } }).WaitForExit();
                    Thread.Sleep(900);
                }
                return 0;
            case "once": StealOnce(a[2]); return 0;
            case "game":
                int calm = int.Parse(a[3]);
                for (int i = 0; i < n; i++)
                {
                    if (!WaitForGame(calm, i == 0 ? 600 : 180)) return 2;
                    if (AntiCheat() is { } guard) { Console.Error.WriteLine("anti-cheat running: " + guard); return 3; }
                    if (i % 2 == 0) StealOnce(a[2], overGame: true);
                    else Process.Start(new ProcessStartInfo(Environment.ProcessPath) { ArgumentList = { "oncegame", "1", a[2] } }).WaitForExit();
                }
                return 0;
            case "oncegame": if (AntiCheat() == null) StealOnce(a[2], overGame: true); return 0;
            case "anticheat": return AntiCheat() == null ? 0 : 3;
            case "alttab":
                for (int i = 0; i < n; i++)
                {
                    keybd_event(0x12, 0, 0, 0); Thread.Sleep(40); keybd_event(0x09, 0, 0, 0); Thread.Sleep(80); keybd_event(0x09, 0, 2, 0); Thread.Sleep(40); keybd_event(0x12, 0, 2, 0);
                    Thread.Sleep(900);
                }
                return 0;
            case "window" or "stubborn": // a small window that does not take the focus, and closes when asked (or refuses)
                using (var q = new Quiet { Text = "Who Did That test", Width = 260, Height = 90, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ShowInTaskbar = false })
                {
                    q.FormClosing += (_, e) => e.Cancel = a[0] == "stubborn";
                    using var end = new System.Windows.Forms.Timer { Interval = n * 1000, Enabled = true }; end.Tick += (_, _) => Environment.Exit(0);
                    Application.Run(q);
                }
                return 0;
            case "fakegame":
                using (var g = new Form { Text = "Fake game", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = Screen.PrimaryScreen.Bounds, BackColor = Color.Black, TopMost = false })
                {
                    TakeFocus(g, GetForegroundWindow());
                    Pump(n * 1000);
                }
                return 0;
            case "flash":
                for (int i = 0; i < n; i++)
                {
                    var t = DateTime.UtcNow;
                    using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 1 -w 300 192.0.2.1 >nul") { UseShellExecute = true });
                    p.WaitForExit();
                    Truth(a[2], "flash", t, p.Id, true, (DateTime.UtcNow - t).TotalSeconds);
                    Thread.Sleep(1200);
                }
                return 0;
            case "nosleep":
                SetThreadExecutionState(0x80000003); // continuous, system and display required
                Thread.Sleep(n * 1000);
                return 0;
        }
        return 1;
    }

    class Quiet : Form { protected override bool ShowWithoutActivation => true; }

    static readonly string[] AntiCheats = ["EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEService_x64", "vgc", "vgtray", "EAAntiCheat.GameService", "FACEITService", "faceitclient", "GameGuard", "GameMon", "GameMon64", "xhunter1", "PnkBstrA", "ACE-Tray", "SGuard64", "mhyprot"];
    static string AntiCheat() => Process.GetProcesses().Select(p => p.ProcessName).FirstOrDefault(p => AntiCheats.Contains(p, StringComparer.OrdinalIgnoreCase));

    /// <summary>True once the same full-screen window has been in front for the calm time.</summary>
    static bool WaitForGame(int calm, int limit)
    {
        var total = Stopwatch.StartNew(); var steady = Stopwatch.StartNew(); nint last = 0;
        while (total.Elapsed.TotalSeconds < limit)
        {
            var h = GetForegroundWindow();
            if (h == 0 || h != last || !Fullscreen(h)) { last = h; steady.Restart(); }
            else if (steady.Elapsed.TotalSeconds >= calm) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    /// <summary>Windows blocks a plain SetForegroundWindow from the background. Rude programs get around it like this.</summary>
    static void TakeFocus(Form f, nint victim)
    {
        uint other = GetWindowThreadProcessId(victim, out _), me = GetCurrentThreadId();
        AttachThreadInput(me, other, true);
        f.Show(); BringWindowToTop(f.Handle); SetForegroundWindow(f.Handle);
        AttachThreadInput(me, other, false);
    }

    static void StealOnce(string truth, bool overGame = false)
    {
        var victim = GetForegroundWindow();
        if (victim == 0 || Fullscreen(victim) != overGame) { Truth(truth, "steal", DateTime.UtcNow, Environment.ProcessId, false, 0); return; }
        using var f = new Form { Text = "Who Did That test", Width = 320, Height = 110, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ShowInTaskbar = false };
        f.Controls.Add(new Label { Text = "Focus test, closes by itself", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
        var t = DateTime.UtcNow;
        TakeFocus(f, victim);
        Pump(150);
        Truth(truth, "steal", t, Environment.ProcessId, GetForegroundWindow() == f.Handle, 0);
        Pump(450);
        if (GetForegroundWindow() == f.Handle) SetForegroundWindow(victim);
        Pump(50);
    }

    static void Pump(int ms) { var s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } }

    static bool Fullscreen(nint h)
    {
        var cls = new System.Text.StringBuilder(64); GetClassName(h, cls, 64);
        if (cls.ToString() is "Progman" or "WorkerW") return false;
        GetWindowRect(h, out var r);
        return Rectangle.FromLTRB(r.L, r.T, r.R, r.B).Contains(Screen.FromHandle(h).Bounds);
    }

    static void Truth(string file, string kind, DateTime t, int pid, bool worked, double lasted) =>
        File.AppendAllText(file, JsonSerializer.Serialize(new { Kind = kind, Time = t, Pid = pid, Worked = worked, Lasted = lasted }) + "\n");

    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, nint extra);
    struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool BringWindowToTop(nint h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint h, System.Text.StringBuilder s, int n);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
}
