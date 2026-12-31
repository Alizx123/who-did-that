using WhoDidThat.Core;
using Xunit;

public class FocusJudgeTests
{
    static readonly FocusFacts Base = new() { TargetWindow = 2, TargetPid = 20, TargetName = "updater", TargetParent = "svchost", PreviousWindow = 1, PreviousPid = 10, PreviousName = "game" };
    static FocusResult Judge(FocusFacts f) => new FocusJudge().Judge(f);

    [Fact] public void Untouched_pc_is_a_sure_steal() => Assert.Equal((FocusVerdict.Stolen, Confidence.Sure), Pair(Judge(Base)));
    [Fact] public void Typing_is_a_likely_steal() => Assert.Equal((FocusVerdict.Stolen, Confidence.Likely), Pair(Judge(Base with { SinceInput = 0.1 })));
    [Fact] public void Game_clicks_do_not_hide_a_steal() => Assert.Equal((FocusVerdict.Stolen, Confidence.Sure), Pair(Judge(Base with { PreviousFullscreen = true, SinceInput = 0, SinceClick = 0.1, SinceEnter = 0.2 })));
    [Fact] public void Alt_tab_out_of_a_game_is_the_user() => Is(FocusVerdict.UserSwitched, Base with { PreviousFullscreen = true, SinceAltTab = 0.3, SinceInput = 0.1 });
    [Fact] public void Click_on_the_window_is_the_user() => Is(FocusVerdict.UserSwitched, Base with { SinceClick = 0.05, SinceInput = 0.05, PointerOnTarget = true });
    [Fact] public void Taskbar_choice_is_the_user() => Is(FocusVerdict.UserSwitched, Base with { SinceShell = 0.5, SinceInput = 0.3 });
    [Fact] public void Click_elsewhere_is_not_an_accusation() => Is(FocusVerdict.Unsure, Base with { SinceClick = 0.5, SinceInput = 0.4 });
    [Fact] public void Closing_a_window_is_not_a_steal() => Is(FocusVerdict.FellBack, Base with { PreviousStillOpen = false });
    [Fact] public void Started_from_start_while_its_window_closes() => Is(FocusVerdict.UserLaunched, Base with { PreviousStillOpen = false, TargetParent = "explorer", Origin = "explorer", TargetAge = 0.6, SinceShell = 0.6, SinceInput = 2 });
    [Fact] public void Closing_window_does_not_excuse_a_newborn_thief() => Is(FocusVerdict.Stolen, Base with { PreviousStillOpen = false, TargetAge = 0.5, Origin = "agent" });
    [Fact] public void Game_that_minimizes_when_robbed_is_still_robbed() => Is(FocusVerdict.Stolen, Base with { PreviousFullscreen = true, PreviousStillOpen = false, PreviousMinimized = true });
    [Fact] public void Quitting_a_game_is_not_a_steal() => Is(FocusVerdict.FellBack, Base with { PreviousFullscreen = true, PreviousStillOpen = false });
    [Fact] public void Slow_program_from_start_is_the_user() => Is(FocusVerdict.UserLaunched, Base with { TargetParent = "explorer", TargetAge = 6, SinceShell = 7, SinceInput = 5 });
    [Fact] public void Old_program_with_explorer_parent_can_steal() => Is(FocusVerdict.Stolen, Base with { TargetParent = "explorer", TargetAge = 900, SinceShell = 60 });
    [Fact] public void Program_opened_by_the_app_in_use() => Is(FocusVerdict.OpenedByApp, Base with { TargetStartedByPrevious = true });
    [Fact] public void Same_program_is_ignored() => Is(FocusVerdict.SameApp, Base with { TargetPid = 10 });

    [Fact] public void Victim_getting_focus_back_is_not_accused()
    {
        var j = new FocusJudge();
        Assert.Equal(FocusVerdict.Stolen, j.Judge(Base).Verdict);
        Assert.Equal(FocusVerdict.HandedBack, j.Judge(Base with { TargetWindow = 1, TargetPid = 10, PreviousWindow = 2, PreviousPid = 20 }).Verdict);
        Assert.Equal(FocusVerdict.Stolen, j.Judge(Base).Verdict);
    }

    [Fact] public void Click_does_not_excuse_a_program_started_by_something_else() => Assert.Equal((FocusVerdict.Stolen, Confidence.Likely), Pair(Judge(Base with { SinceClick = 0.3, SinceInput = 0.3, PointerOnShell = true, SinceShell = 0.5, TargetAge = 0.4, Origin = "agent" })));
    [Fact] public void Started_through_windows_after_a_click_stays_unsure() => Is(FocusVerdict.Unsure, Base with { SinceClick = 0.3, SinceInput = 0.3, TargetAge = 0.4, Origin = "svchost" });
    [Fact] public void Launcher_opened_from_start_is_the_user() => Is(FocusVerdict.UserLaunched, Base with { TargetParent = "launcher", Origin = "explorer", TargetAge = 5, SinceShell = 7, SinceInput = 4 });

    [Fact] public void Return_after_an_unsure_change_is_not_accused()
    {
        var j = new FocusJudge();
        Assert.Equal(FocusVerdict.Unsure, j.Judge(Base with { SinceClick = 0.5, SinceInput = 0.4 }).Verdict);
        Assert.Equal(FocusVerdict.HandedBack, j.Judge(Base with { TargetWindow = 1, TargetPid = 10, PreviousWindow = 2, PreviousPid = 20 }).Verdict);
    }

    static void Is(FocusVerdict v, FocusFacts f) => Assert.Equal(v, Judge(f).Verdict);
    static (FocusVerdict, Confidence) Pair(FocusResult r) => (r.Verdict, r.Confidence);
}
