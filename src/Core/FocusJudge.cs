namespace WhoDidThat.Core;

public enum FocusVerdict { SameApp, Shell, UserSwitched, UserLaunched, OpenedByApp, FellBack, HandedBack, Unsure, Stolen }
public enum Confidence { None, Likely, Sure }

/// <summary>What was true at the moment another window came to the front. Times are "seconds ago"; Never means it was not seen.</summary>
public record FocusFacts
{
    public const double Never = 1e9;
    public DateTime Time { get; init; }
    public long TargetWindow { get; init; }
    public int TargetPid { get; init; }
    public string TargetName { get; init; }
    public string TargetParent { get; init; }
    public bool TargetIsShell { get; init; }
    public double TargetAge { get; init; } = Never;
    public bool TargetStartedByPrevious { get; init; }
    /// <summary>The older program at the start of the chain that led to a target that has just started. Null when the target is old or the chain is unknown.</summary>
    public string Origin { get; init; }
    public long PreviousWindow { get; init; }
    public int PreviousPid { get; init; }
    public string PreviousName { get; init; }
    public bool PreviousStillOpen { get; init; } = true;
    public bool PreviousFullscreen { get; init; }
    public bool PreviousMinimized { get; init; }
    public double SinceAltTab { get; init; } = Never;
    public double SinceWinKey { get; init; } = Never;
    public double SinceClick { get; init; } = Never;
    public double SinceEnter { get; init; } = Never;
    public double SinceInput { get; init; } = Never;
    public double SinceShell { get; init; } = Never;
    public bool PointerOnTarget { get; init; }
    public bool PointerOnShell { get; init; }
}

public record FocusResult(FocusVerdict Verdict, Confidence Confidence, string Why);

/// <summary>Decides whether a program took the screen or the user went to it. Knows nothing about Windows calls, so it can be tested alone.</summary>
public class FocusJudge
{
    long robbedWindow;

    public FocusResult Judge(FocusFacts f)
    {
        var r = Decide(f);
        if (r.Verdict is FocusVerdict.Stolen or FocusVerdict.Unsure) robbedWindow = f.PreviousWindow;
        else if (r.Verdict != FocusVerdict.SameApp) robbedWindow = 0;
        return r;
    }

    FocusResult Decide(FocusFacts f)
    {
        static FocusResult Is(FocusVerdict v, string why, Confidence c = Confidence.None) => new(v, c, why);

        if (f.TargetPid == f.PreviousPid) return Is(FocusVerdict.SameApp, "another window of the same program");
        if (f.TargetIsShell) return Is(FocusVerdict.Shell, "taskbar, Start, desktop or Alt+Tab");
        if (robbedWindow != 0 && f.TargetWindow == robbedWindow) return Is(FocusVerdict.HandedBack, "focus went back to the window it was taken from");

        if (f.SinceAltTab < 1.5) return Is(FocusVerdict.UserSwitched, "Alt+Tab");
        if (f.SinceWinKey < 2) return Is(FocusVerdict.UserSwitched, "Windows key");
        if (f.SinceClick < 0.4 && f.PointerOnTarget) return Is(FocusVerdict.UserSwitched, "click on the window");
        // Started a moment ago by some other program: no click or taskbar choice explains it.
        bool bornElsewhere = f.Origin != null && !f.TargetStartedByPrevious && !Launchers.Contains(f.Origin);
        if (f.SinceClick < 1 && f.PointerOnShell && !bornElsewhere) return Is(FocusVerdict.UserSwitched, "click on the taskbar");
        if (f.SinceShell < 3 && f.SinceInput < 1.5 && !bornElsewhere) return Is(FocusVerdict.UserSwitched, "chosen from the taskbar or Start");
        if (f.TargetStartedByPrevious) return Is(FocusVerdict.OpenedByApp, "opened by the program in use");
        // A program the user just started can take a while to show its window.
        if (f.TargetAge < 20 && f.SinceShell < f.TargetAge + 3 && (IsExplorer(f.TargetParent) || IsExplorer(f.Origin))) return Is(FocusVerdict.UserLaunched, "just started from Start, the desktop or the taskbar");

        // Checked late, so a program that was just started is not explained away by a window that happened to close.
        // Many games minimize themselves when they lose the screen: that is the result of a steal, not an excuse for it.
        bool gameDucked = f.PreviousFullscreen && f.PreviousMinimized;
        if (!f.PreviousStillOpen && !bornElsewhere && !gameDucked) return Is(FocusVerdict.FellBack, "the window before it was closed or minimized");

        // In a full-screen game clicks and Enter are part of playing, so they say nothing.
        if (!f.PreviousFullscreen && !bornElsewhere && Math.Min(f.SinceClick, f.SinceEnter) < 1) return Is(FocusVerdict.Unsure, "a click or Enter just before may have opened it");
        return f.PreviousFullscreen || f.SinceInput >= 1
            ? Is(FocusVerdict.Stolen, f.PreviousFullscreen ? "came over a full-screen window without a switch" : "nobody touched the mouse or keyboard", Confidence.Sure)
            : Is(FocusVerdict.Stolen, "came up while typing or moving the mouse, without a switch", Confidence.Likely);
    }

    /// <summary>Windows parts that start programs for others, so they don't tell who asked.</summary>
    static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase) { "explorer", "svchost", "sihost", "RuntimeBroker", "services" };

    static bool IsExplorer(string name) => string.Equals(name, "explorer", StringComparison.OrdinalIgnoreCase);
}
