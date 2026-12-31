using WhoDidThat.Core;
using Xunit;

public class StoreTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
    readonly DateTime now = new(2026, 12, 31, 10, 0, 0, DateTimeKind.Utc);
    Store Open() => new(file);
    public void Dispose() => File.Delete(file);

    [Fact] public void Incident_comes_back_the_same()
    {
        using (var s = Open()) s.Add(new Incident { Time = now, Kind = IncidentKind.Steal, App = "Updater", Path = @"C:\x.exe", StartedBy = "svchost", Task = @"\Up", Script = "a.bat", Victim = "Blur", Fullscreen = true, Confidence = Confidence.Sure, Why = "w", Lasted = 1.5 });
        using var again = Open(); var i = Assert.Single(again.Since(now));
        Assert.Equal((now, IncidentKind.Steal, "Updater", @"C:\x.exe", "svchost", @"\Up", "a.bat"), (i.Time, i.Kind, i.App, i.Path, i.StartedBy, i.Task, i.Script));
        Assert.Equal(("Blur", true, Confidence.Sure, "w", 1.5), (i.Victim, i.Fullscreen, i.Confidence, i.Why, i.Lasted));
        Assert.True(again.Has(IncidentKind.Steal, now)); Assert.False(again.Has(IncidentKind.Wake, now));
    }

    [Fact] public void Update_changes_only_that_incident()
    {
        using var s = Open(); var a = new Incident { Time = now, App = "a" }; var b = new Incident { Time = now.AddSeconds(1), App = "b" }; s.Add(a); s.Add(b);
        a.Kind = IncidentKind.Flash; a.Lasted = 0.4; s.Update(a);
        Assert.Equal([IncidentKind.Steal, IncidentKind.Flash], s.Since(now).Select(i => i.Kind));
    }

    [Fact] public void Clean_removes_only_what_is_old()
    {
        using var s = Open(); s.Add(new Incident { Time = now.AddDays(-15), App = "old" }); s.Add(new Incident { Time = now.AddDays(-13), App = "new" });
        s.Clean(now.AddDays(-14));
        Assert.Equal("new", Assert.Single(s.Since(now.AddDays(-99))).App);
    }

    [Fact] public void Crash_is_told_from_shutdown_and_power_loss()
    {
        using var s = Open(); var boot = now.AddHours(-1);
        s.Begin(now, boot, 8); s.Beat(now, 3600, 288, 50); s.End();                          // closed properly
        s.Begin(now, boot, 8); s.Beat(now, 7200, 0, 60);                                     // killed, same boot
        s.Begin(now.AddMinutes(5), boot, 8); s.Beat(now.AddMinutes(5), 0, 0, 40);            // power cut, then a new boot
        s.Begin(now.AddHours(2), now.AddHours(1), 8);
        var h = s.Health();
        Assert.Equal((4, 1, 0), (h.Runs, h.Crashes, h.Errors)); Assert.Equal((3.0, 2.0, 60.0), (h.Hours, h.LongestHours, h.PeakMb));
        Assert.Equal(100.0 * 288 / (10800 * 8), h.CpuPercent, 6);
    }

    [Fact] public void Counts_add_up()
    {
        using var s = Open(); s.Count(FocusVerdict.Stolen, now); s.Count(FocusVerdict.Stolen, now.AddDays(1));
        Assert.Equal(2, s.Counts()["Stolen"]);
    }

    [Fact] public void Reader_works_while_recorder_is_open()
    {
        using var s = Open(); s.Add(new Incident { Time = now, App = "a" });
        using var reader = new Store(file, readOnly: true); s.Add(new Incident { Time = now, App = "b" });
        Assert.Equal(2, reader.Since(now).Count);
    }
}

public class CluesTests
{
    [Theory]
    [InlineData(@"cmd.exe /c ""C:\My Files\up date.bat"" --password secret", @"C:\My Files\up date.bat")]
    [InlineData(@"C:\Windows\system32\cmd.exe /c """"C:\My Files\run.cmd"" arg""", @"C:\My Files\run.cmd")]
    [InlineData(@"powershell -File C:\x\sync.ps1 -Token abc", @"C:\x\sync.ps1")]
    [InlineData(@"cmd /c echo secret", null)]
    [InlineData(@"cmd /c C:\x\sync.ps1x", null)]
    [InlineData(null, null)]
    public void Only_the_script_is_kept(string line, string script) => Assert.Equal(script, Clues.Script(line));

    static readonly DateTime T = new(2026, 12, 31, 10, 0, 0);
    static readonly TaskRun[] Tasks = [new(@"\A", T, @"C:\Windows\cmd.exe", "/c a.bat"), new(@"\B", T.AddSeconds(1), "cmd", "/c b.bat"), new(@"\C", T, @"""C:\p\up.exe""", ""), new(@"\D", T.AddHours(-1), "old.exe", "")];
    [Fact] public void Task_is_found_by_program_and_time() => Assert.Equal(@"\C", Clues.TaskFor(T.AddSeconds(1), ["up"], null, Tasks));
    [Fact] public void Script_settles_two_tasks() => Assert.Equal(@"\B", Clues.TaskFor(T, ["cmd"], @"C:\b.bat", Tasks));
    [Fact] public void Task_that_names_the_script_itself_is_found() => Assert.Equal(@"\S", Clues.TaskFor(T, ["cmd"], @"C:\x\night.bat", [new(@"\S", T, @"""C:\x\night.bat""", null)]));
    [Fact] public void Two_possible_tasks_are_no_answer() => Assert.Null(Clues.TaskFor(T, ["cmd"], null, Tasks));
    [Fact] public void Task_that_ran_long_ago_is_innocent() => Assert.Null(Clues.TaskFor(T, ["old"], null, Tasks));

    [Fact] public void Only_real_sleep_blockers_are_read()
    {
        var b = Clues.Blockers("DISPLAY:\r\nNone.\r\n\r\nSYSTEM:\r\n[DRIVER] Realtek Audio (HDAUDIO\\X)\r\nAn audio stream is in use.\r\n[PROCESS] \\Device\\V\\a.exe\r\n\r\nEXECUTION:\r\n[PROCESS] \\Device\\V\\claude.exe\r\nElectron\r\n");
        Assert.Equal([new("SYSTEM", "DRIVER", "Realtek Audio"), new("SYSTEM", "PROCESS", @"\Device\V\a.exe")], b);
    }

    [Theory]
    [InlineData(1, "", null, "power button", Confidence.Sure)]
    [InlineData(5, "USB Hub", "USB Hub", "device", Confidence.Sure)]
    [InlineData(0, "", null, "not recorded by Windows", Confidence.None)]
    public void Wake_reason_is_read(int type, string source, string app, string why, Confidence c) { var i = Clues.Wake(T, type, source, ""); Assert.Equal((app, why, c), (i.App, i.Why, i.Confidence)); }
    [Fact] public void Wake_timer_names_its_owner() => Assert.Equal("Update", Clues.Wake(T, 6, "", "Update").App);

    [Fact] public void Blocker_from_before_a_restart_is_continued()
    {
        Incident B(double minutesAgo, double lasted, string app = "chrome", string why = "display") => new() { Kind = IncidentKind.Blocker, App = app, Why = why, Time = T.AddMinutes(-minutesAgo), Lasted = lasted };
        var recent = B(60, 55 * 60);
        Assert.Same(recent, Clues.Continued([B(300, 0), recent, B(1, 0, "vlc"), B(1, 0, why: "system")], "chrome", "display", T));
        Assert.Null(Clues.Continued([B(60, 40 * 60)], "chrome", "display", T));
    }
}
