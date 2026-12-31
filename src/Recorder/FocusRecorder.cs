using System.Diagnostics;
using WhoDidThat.Core;

namespace WhoDidThat.Recorder;

/// <summary>Who took the screen, and which console windows came and went. Runs on the tray's message loop.</summary>
class FocusRecorder(StartsTrace starts, Action<FocusVerdict, DateTime> judged, Action<Exception> failed) : IRecorder
{
    const string Terminal = "CASCADIA_HOSTING_WINDOW_CLASS";
    readonly Dictionary<nint, Proc> terminalGuest = [];
    static readonly HashSet<string> ShellClasses = ["Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "XamlExplorerHostIslandWindow", "MultitaskingViewFrame", "TaskSwitcherWnd", "ForegroundStaging", "ApplicationManager_DesktopShellWindow", "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow"];
    static readonly HashSet<string> ShellNames = new(StringComparer.OrdinalIgnoreCase) { "StartMenuExperienceHost", "SearchHost", "SearchApp", "ShellExperienceHost", "LockApp" };

    readonly FocusJudge judge = new();
    readonly Dictionary<int, Incident> steals = [];
    Action<Incident> report; Win.WinEvent focus, show; readonly List<nint> hooks = []; System.Windows.Forms.Timer timer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Dictionary<nint, (Incident What, int Pid)> consoles = [];
    double altTab = -1e9, winKey = -1e9, click = -1e9, enter = -1e9, shell = -1e9;
    nint current; int currentPid; string currentName; bool currentFull; int differs;

    double Now => clock.Elapsed.TotalSeconds;

    public void Start(Action<Incident> to)
    {
        report = to;
        current = Win.GetForegroundWindow(); currentPid = Win.Pid(current);
        currentName = Win.Processes().GetValueOrDefault(currentPid)?.Name; currentFull = Fullscreen(current);
        focus = (_, _, h, _, _, _, _) => Guard(() => OnFocus(h));
        show = (_, ev, h, obj, child, _, _) => { if (obj == 0 && child == 0) Guard(() => OnConsole(ev, h)); };
        hooks.Add(Win.SetWinEventHook(3, 3, 0, focus, 0, 0, 0)); hooks.Add(Win.SetWinEventHook(0x8001, 0x8003, 0, show, 0, 0, 0));
        if (hooks.Contains(0)) failed(new InvalidOperationException("window events are not available"));
        timer = new() { Interval = 30, Enabled = true };
        timer.Tick += (_, _) => Guard(Poll);
    }

    public void Dispose() { timer?.Dispose(); foreach (var h in hooks) Win.UnhookWinEvent(h); hooks.Clear(); }

    /// <summary>Forgets windows that are gone without a word, so nothing piles up over days.</summary>
    public void Tidy()
    {
        foreach (var h in consoles.Keys.Concat(terminalGuest.Keys).Where(h => !Win.IsWindow(h)).ToList()) { consoles.Remove(h); terminalGuest.Remove(h); }
        foreach (var pid in steals.Where(s => (DateTime.UtcNow - s.Value.Time).TotalSeconds > 60).Select(s => s.Key).ToList()) steals.Remove(pid);
    }

    static bool Fullscreen(nint h) => !ShellClasses.Contains(Win.Class(h)) && Win.Fullscreen(h);

    void Guard(Action a) { try { a(); } catch (Exception ex) { failed(ex); } }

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
        var all = Everyone();
        var p = all.GetValueOrDefault(pid);
        var cls = Win.Class(h);
        if (cls == Terminal && InsideTerminal(all, time) is { } inside) { terminalGuest[h] = p = inside; pid = p.Pid; }
        var started = Win.Started(pid);
        var parent = Parent(all, p, started);
        var origin = Origin(all, p, time);
        var over = Win.UnderPointer();
        bool isShell = pid == Environment.ProcessId || Ours(p, pid) || ShellClasses.Contains(cls) || ShellNames.Contains(p?.Name ?? "");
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
        judged(r.Verdict, time);
        if (r.Verdict is FocusVerdict.Stolen or FocusVerdict.Unsure)
        {
            var i = Describe(all, p, pid, time);
            i.Kind = IncidentKind.Steal; i.Victim = currentName; i.Fullscreen = full; i.Confidence = r.Confidence; i.Why = r.Why;
            steals[pid] = i; report(i);
        }
        current = h; currentPid = pid; currentName = p?.Name; currentFull = Fullscreen(h);
    }

    /// <summary>Running programs, plus the ones that came and went a moment ago when the kernel tells us about them.</summary>
    Dictionary<int, Proc> Everyone()
    {
        var all = Win.Processes();
        if (starts != null) foreach (var (pid, s) in starts.Recent) if (!all.ContainsKey(pid)) all[pid] = new Proc(pid, s.Name, s.Time, s.Parent);
        return all;
    }

    Incident Describe(Dictionary<int, Proc> all, Proc p, int pid, DateTime now)
    {
        var born = Win.Started(pid) ?? p?.Started;
        var parent = Parent(all, p, born); var origin = Origin(all, p, now);
        var chain = new List<string>();
        for (var q = p; q != null && q.Pid != origin?.Pid && chain.Count < 10; q = Parent(all, q, Win.Started(q.Pid) ?? q.Started)) { chain.Add(q.Name); if (origin == null) break; }
        return new Incident
        {
            Time = now, App = p?.Name, Path = Win.PathOf(pid), StartedBy = (origin ?? parent)?.Name,
            Script = Win.Script(pid) ?? (starts != null && starts.Recent.TryGetValue(pid, out var s) ? s.Script : null),
            // Only a program that has just started can come from a task that has just run.
            Born = born is { } b && (now - b).TotalSeconds < 30 ? b : null, Chain = chain,
        };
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

    /// <summary>
    /// On Windows 11 console programs show inside Windows Terminal. The program inside has a conhost of its own, and that conhost
    /// asked for the Terminal: it started just before the OpenConsole that serves the window.
    /// </summary>
    static Proc InsideTerminal(Dictionary<int, Proc> all, DateTime now)
    {
        var fresh = all.Values.Where(p => p.Name is "conhost" or "OpenConsole").Select(p => (p, At: Win.Started(p.Pid) ?? p.Started)).Where(p => p.At is { } s && (now - s).TotalSeconds < 5).ToList();
        var served = fresh.Where(p => p.p.Name == "OpenConsole").Max(p => p.At);
        var host = fresh.Where(p => p.p.Name == "conhost" && (served == null || p.At <= served)).OrderByDescending(p => p.At).FirstOrDefault().p;
        return host != null && all.TryGetValue(host.ParentPid, out var inside) && inside.Pid != Environment.ProcessId ? inside : null;
    }

    /// <summary>Our own window, opened from the lamp or the shortcut.</summary>
    static bool Ours(Proc p, int pid) => p?.Name == "WhoDidThat" && string.Equals(Path.GetDirectoryName(Win.PathOf(pid)), Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);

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
            var time = DateTime.UtcNow; var all = Everyone(); int pid = Win.Pid(h); var p = all.GetValueOrDefault(pid);
            if (cls == Terminal && (terminalGuest.GetValueOrDefault(h) ?? InsideTerminal(all, time)) is { } inside) { p = inside; pid = p.Pid; }
            var i = Describe(all, p, pid, time);
            i.Kind = IncidentKind.Flash; i.Confidence = Confidence.Sure; i.Why = "console window";
            consoles[h] = (i, pid);
        }
        else if (consoles.Remove(h, out var c)) // hidden or destroyed
        {
            terminalGuest.Remove(h);
            var lasted = (DateTime.UtcNow - c.What.Time).TotalSeconds;
            if (lasted >= 3) return; // somebody is using it
            // The same window may already be known as a steal: then it is one incident, not two.
            var i = steals.Remove(c.Pid, out var known) ? known : c.What;
            i.Kind = IncidentKind.Flash; i.Lasted = lasted; i.Confidence = Confidence.Sure; i.Why = "console window";
            report(i);
        }
    }
}
