// Phase 0 probe.
//   Probe watch <seconds> <events.jsonl>     watch focus changes and console windows (and process starts, when run as admin)
//   Probe report <events.jsonl>              count the verdicts
//   Probe score <truth.jsonl> <events.jsonl> compare with what Troublemaker really did
//   Probe power <out.txt>                    who woke the PC, and who keeps it awake (admin)
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using WhoDidThat.Core;
using WhoDidThat.Probe;

return args switch
{
    ["watch", var s, var file] => new Watcher(file).Run(int.Parse(s)),
    ["admin", var s, var dir] => Reports.Admin(int.Parse(s), dir),
    ["report", var file] => Reports.Count(file),
    ["score", var truth, var file] => Reports.Score(truth, file),
    ["power", var file] => Reports.Power(file),
    _ => 1,
};

record Line(string Kind, DateTime Time, string Verdict, string Confidence, string Why, string Name, int Pid, string Parent, string Previous, string Class, double Lasted, FocusFacts Facts);

class Watcher(string file)
{
    const string Terminal = "CASCADIA_HOSTING_WINDOW_CLASS";
    readonly Dictionary<nint, Proc> terminalGuest = [];
    static readonly HashSet<string> ShellClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TaskSwitcherWnd", "ForegroundStaging", "ApplicationManager_DesktopShellWindow", "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow"];
    static readonly HashSet<string> ShellNames = new(StringComparer.OrdinalIgnoreCase) { "StartMenuExperienceHost", "SearchHost", "SearchApp", "ShellExperienceHost", "LockApp" };
    static readonly HashSet<string> Consoles = new(StringComparer.OrdinalIgnoreCase) { "cmd", "powershell", "pwsh", "wscript", "cscript", "conhost" };

    readonly FocusJudge judge = new();
    readonly object gate = new();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Dictionary<nint, (DateTime Shown, string Name, int Pid, string Parent, string Class)> consoles = [];
    double altTab = -1e9, winKey = -1e9, click = -1e9, enter = -1e9, shell = -1e9;
    nint current; int currentPid; string currentName; bool currentFull; int differs;

    double Now => clock.Elapsed.TotalSeconds;

    public int Run(int seconds)
    {
        current = Win.GetForegroundWindow(); currentPid = Win.Pid(current);
        currentName = Win.Processes().GetValueOrDefault(currentPid)?.Name; currentFull = Fullscreen(current);
        Win.WinEvent focus = (_, _, h, _, _, _, _) => Guard(() => OnFocus(h));
        Win.WinEvent show = (_, ev, h, obj, child, _, _) => { if (obj == 0 && child == 0) Guard(() => OnConsole(ev, h)); };
        bool ok = Win.SetWinEventHook(3, 3, 0, focus, 0, 0, 0) != 0 & Win.SetWinEventHook(0x8001, 0x8003, 0, show, 0, 0, 0) != 0;
        bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        Console.WriteLine($"watching for {seconds}s, hooks: {ok}, admin: {admin}");
        using var etw = admin ? StartEtw() : null;
        Win.SetTimer(0, 0, 30, 0);
        while (Now < seconds && Win.GetMessage(out var m, 0, 0, 0) > 0)
        {
            if (m.M == 0x113) Guard(Poll);
            Win.DispatchMessage(ref m);
        }
        GC.KeepAlive(focus); GC.KeepAlive(show);
        using var me = Process.GetCurrentProcess();
        Console.WriteLine($"cpu: {me.TotalProcessorTime.TotalSeconds / Now * 100 / Environment.ProcessorCount:0.00}% of the whole processor, memory: {me.WorkingSet64 >> 20} MB");
        return ok ? 0 : 1;
    }

    static bool Fullscreen(nint h) => !ShellClasses.Contains(Win.Class(h)) && Win.Fullscreen(h);

    static void Guard(Action a) { try { a(); } catch (Exception ex) { Console.WriteLine("error: " + ex.Message); } }

    /// <summary>Only the mouse buttons and the few keys that switch or open windows. What is typed is never looked at.</summary>
    void ReadKeys()
    {
        if (Win.Pressed(1) | Win.Pressed(2) | Win.Pressed(4)) click = Now;
        if (Win.Down(0x12) && Win.Down(0x09)) altTab = Now;
        if (Win.Pressed(0x5B) | Win.Pressed(0x5C)) winKey = Now;
        if (Win.Pressed(0x0D)) enter = Now;
    }

    void Poll()
    {
        ReadKeys();
        // Windows sends no event when the Alt+Tab screen goes away and the chosen window stays in front, so look as well.
        var front = Win.GetForegroundWindow();
        if (front == 0 || front == current) differs = 0;
        else if (++differs >= 3) { differs = 0; OnFocus(front); }
        if (current != 0) currentFull = Fullscreen(current); // a game can go full screen after it got focus
    }

    void OnFocus(nint h)
    {
        var time = DateTime.UtcNow;
        if (h == current) return;
        bool full = currentFull;
        ReadKeys();
        var pid = Win.Pid(h);
        if (h == 0 || pid == 0) return;
        var all = Win.Processes();
        var p = all.GetValueOrDefault(pid);
        var cls = Win.Class(h);
        if (cls == Terminal && InsideTerminal(all, h, time) is { } inside) { terminalGuest[h] = p = inside; pid = p.Pid; }
        var started = Win.Started(pid);
        var parent = Parent(all, p, started);
        var origin = Origin(all, p, time);
        var over = Win.UnderPointer();
        bool isShell = ShellClasses.Contains(cls) || ShellNames.Contains(p?.Name ?? "");
        var f = new FocusFacts
        {
            Time = time, TargetWindow = h, TargetPid = pid, TargetName = p?.Name, TargetParent = parent?.Name, TargetIsShell = isShell,
            TargetAge = started is { } s ? (time - s).TotalSeconds : FocusFacts.Never,
            TargetStartedByPrevious = (parent != null && parent.Pid == currentPid) || (origin != null && origin.Pid == currentPid), Origin = origin?.Name,
            PreviousWindow = current, PreviousPid = currentPid, PreviousName = currentName, PreviousFullscreen = full, PreviousMinimized = Win.IsWindow(current) && Win.IsIconic(current),
            PreviousStillOpen = Win.IsWindow(current) && Win.IsWindowVisible(current) && !Win.IsIconic(current),
            SinceAltTab = Now - altTab, SinceWinKey = Now - winKey, SinceClick = Now - click, SinceEnter = Now - enter, SinceInput = Win.SinceInput(), SinceShell = Now - shell,
            PointerOnTarget = over == h, PointerOnShell = ShellClasses.Contains(Win.Class(over)),
        };
        var r = judge.Judge(f);
        if (isShell) shell = Now;
        Write(new Line("focus", time, r.Verdict.ToString(), r.Confidence.ToString(), r.Why, p?.Name, pid, parent?.Name, currentName, cls, 0, f));
        current = h; currentPid = pid; currentName = p?.Name; currentFull = Fullscreen(h);
    }

    /// <summary>Follows parents while they are as new as the target. Returns the first older one: the program that set it all off.</summary>
    static Proc Origin(Dictionary<int, Proc> all, Proc p, DateTime now)
    {
        for (int i = 0; p != null && i < 10; i++)
        {
            if (Win.Started(p.Pid) is not { } s) return i == 0 ? null : p; // can't be asked: a protected Windows process
            if ((now - s).TotalSeconds > 20) return i == 0 ? null : p;
            p = Parent(all, p, s);
        }
        return null;
    }

    /// <summary>On Windows 11 console programs show inside Windows Terminal. This finds the program inside that has just started.</summary>
    static Proc InsideTerminal(Dictionary<int, Proc> all, nint window, DateTime now)
    {
        var fresh = all.Values.Where(p => p.Pid != Environment.ProcessId && p.Name is not ("WindowsTerminal" or "OpenConsole" or "conhost") && Win.Started(p.Pid) is { } s && (now - s).TotalSeconds < 3 && Win.IsConsoleApp(p.Pid)).ToDictionary(p => p.Pid);
        var roots = fresh.Values.Where(p => !fresh.ContainsKey(p.ParentPid)).ToList();
        if (roots.Count < 2) return roots.FirstOrDefault();
        // Several at once: Terminal's title starts out as the path of the program inside. Still more than one match means no answer.
        var title = Win.Title(window);
        var named = roots.Where(p => title.Contains(p.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    static Proc Parent(Dictionary<int, Proc> all, Proc p, DateTime? started)
    {
        if (p == null || !all.TryGetValue(p.ParentPid, out var parent)) return null;
        // Windows reuses process numbers: a "parent" that is younger than its child is somebody else.
        return Win.Started(parent.Pid) is { } ps && started is { } s && ps > s ? null : parent;
    }

    void OnConsole(uint ev, nint h)
    {
        if (ev == 0x8002)
        {
            var cls = Win.Class(h);
            if (cls is not ("ConsoleWindowClass" or Terminal)) return;
            var all = Win.Processes(); int pid = Win.Pid(h); var p = all.GetValueOrDefault(pid);
            if (cls == Terminal && (terminalGuest.GetValueOrDefault(h) ?? InsideTerminal(all, h, DateTime.UtcNow)) is { } inside) { p = inside; pid = p.Pid; }
            consoles[h] = (DateTime.UtcNow, p?.Name, pid, Parent(all, p, Win.Started(pid))?.Name, cls);
        }
        else if (consoles.Remove(h, out var c)) // hidden or destroyed
        {
            terminalGuest.Remove(h);
            var lasted = (DateTime.UtcNow - c.Shown).TotalSeconds;
            Write(new Line("console", c.Shown, lasted < 3 ? "Flashed" : "Open", "Sure", "console window", c.Name, c.Pid, c.Parent, null, c.Class, lasted, null));
        }
    }

    /// <summary>Windows reports every program start here, with its command line. Only the fact that there is one is written down.</summary>
    static TraceEventSession StartEtw()
    {
        var session = new TraceEventSession("WhoDidThatKernel") { StopOnDispose = true };
        session.EnableKernelProvider(KernelTraceEventParser.Keywords.Process);
        session.Source.Kernel.ProcessStart += e =>
        {
            if (Consoles.Contains(Path.GetFileNameWithoutExtension(e.ImageFileName)))
                Console.WriteLine($"kernel start {e.ImageFileName} {e.ProcessID} parent {e.ParentID}, command line known: {e.CommandLine.Length > 0}");
        };
        new Thread(() => { try { session.Source.Process(); } catch (Exception ex) { Console.WriteLine("etw error: " + ex); } }) { IsBackground = true }.Start();
        return session;
    }

    void Write(Line l)
    {
        lock (gate) File.AppendAllText(file, JsonSerializer.Serialize(l) + "\n");
        Console.WriteLine($"{l.Time.ToLocalTime():HH:mm:ss.fff} {l.Kind,-8}{l.Verdict,-13}{l.Confidence,-7}{l.Name} (from {l.Parent}) over {l.Previous} [{l.Class}] {l.Lasted:0.00}s: {l.Why}");
    }
}

record Truth(string Kind, DateTime Time, int Pid, bool Worked, double Lasted);

static class Reports
{
    static List<T> Read<T>(string file) => File.ReadLines(file).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize<T>(l)).ToList();

    public static int Count(string file)
    {
        var all = Read<Line>(file);
        foreach (var g in all.GroupBy(l => (l.Kind, l.Verdict, l.Confidence)).OrderByDescending(g => g.Count())) Console.WriteLine($"{g.Count(),5}  {g.Key.Kind} {g.Key.Verdict} {g.Key.Confidence}");
        foreach (var l in all.Where(l => l.Verdict is "Stolen" or "Unsure")) Console.WriteLine($"{l.Time.ToLocalTime():HH:mm:ss} {l.Verdict} {l.Confidence}: {l.Name} over {l.Previous}: {l.Why}");
        return 0;
    }

    public static int Score(string truthFile, string file)
    {
        var truth = Read<Truth>(truthFile); var seen = Read<Line>(file);
        foreach (var (kind, line, verdict) in new[] { ("steal", "focus", "Stolen"), ("flash", "console", "Flashed") })
        {
            var real = truth.Where(t => t.Kind == kind && t.Worked).ToList();
            if (real.Count == 0) continue;
            bool Near(Truth t, Line l) => l.Kind == line && Math.Abs((l.Time - t.Time).TotalSeconds) < 1;
            int right = real.Count(t => seen.Any(l => Near(t, l) && l.Verdict == verdict && l.Pid == t.Pid));
            Console.WriteLine($"{kind} by {line}: caught {right} of {real.Count} with the right program ({truth.Count(t => t.Kind == kind && !t.Worked)} attempts did not work)");
            foreach (var t in real.Where(t => !seen.Any(l => Near(t, l) && l.Verdict == verdict && l.Pid == t.Pid)))
                Console.WriteLine($"  missed {t.Time.ToLocalTime():HH:mm:ss.fff} pid {t.Pid}: " + string.Join(" | ", seen.Where(l => Near(t, l)).Select(l => $"{l.Verdict} {l.Name} {l.Pid} {l.Why}")));
        }
        var pids = truth.Select(t => t.Pid).ToHashSet();
        var others = seen.Where(l => l.Verdict == "Stolen" && !pids.Contains(l.Pid)).ToList();
        Console.WriteLine($"other programs accused: {others.Count}");
        var left = seen.Where(l => l.Kind == "focus" && l.Facts.PreviousFullscreen && l.Verdict != "SameApp").ToList();
        Console.WriteLine($"left a full-screen window: {left.Count}");
        foreach (var l in left) Console.WriteLine($"  {l.Time.ToLocalTime():HH:mm:ss} {l.Previous} -> {l.Name}: {l.Verdict} {l.Confidence} ({l.Why}){(pids.Contains(l.Pid) ? " [test]" : "")}");
        foreach (var l in others) Console.WriteLine($"  {l.Time.ToLocalTime():HH:mm:ss} {l.Name} over {l.Previous}: {l.Why}");
        return 0;
    }

    /// <summary>One elevated run for everything that needs admin, so there is a single prompt.</summary>
    public static int Admin(int seconds, string dir)
    {
        Console.SetOut(new StreamWriter(Path.Combine(dir, "watch.txt")) { AutoFlush = true });
        var power = Task.Run(async () => { await Task.Delay(4000); Power(Path.Combine(dir, "power.txt")); });
        int r = new Watcher(Path.Combine(dir, "events.jsonl")).Run(seconds);
        power.Wait();
        return r;
    }

    public static int Power(string file)
    {
        using var w = new StreamWriter(file);
        var q = new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]") { ReverseDirection = true };
        using (var r = new EventLogReader(q))
            for (int i = 0; i < 5 && r.ReadEvent() is { } e; i++) using (e) w.WriteLine($"{e.TimeCreated:s} {string.Join(" | ", e.Properties.Select(p => p.Value))}");
        using var p = Process.Start(new ProcessStartInfo("powercfg.exe", "/requests") { RedirectStandardOutput = true, UseShellExecute = false });
        w.WriteLine(p.StandardOutput.ReadToEnd());
        return 0;
    }
}
