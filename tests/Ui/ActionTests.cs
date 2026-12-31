using System.Diagnostics;
using WhoDidThat.Core;
using WhoDidThat.Ui;
using Xunit;

/// <summary>Real buttons on real things, made here and removed here.</summary>
public class ActionTests
{
    static readonly string Trouble = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../tools/Troublemaker/bin/Debug/net10.0-windows/Troublemaker.exe"));

    static void Schtasks(params string[] a) { var i = new ProcessStartInfo("schtasks.exe") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }; foreach (var x in a) i.ArgumentList.Add(x); using var p = Process.Start(i); p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
    static bool Enabled(string task) { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s.GetFolder("\\").GetTask(task).Enabled; }

    [Fact] public async Task Task_stops_and_comes_back()
    {
        const string name = "WhoDidThatButtonTest"; Schtasks("/create", "/f", "/tn", name, "/sc", "once", "/st", "23:59", "/tr", "cmd /c exit");
        try
        {
            Assert.True(Enabled("\\" + name));
            Assert.Equal(Outcome.Done, await Actions.SetTask("\\" + name, false)); Assert.False(Enabled("\\" + name));
            Assert.Equal(Outcome.Done, await Actions.SetTask("\\" + name, true)); Assert.True(Enabled("\\" + name));
        }
        finally { Schtasks("/delete", "/f", "/tn", name); }
        Assert.Equal(Outcome.NotFound, await Actions.SetTask("\\" + name, false));
    }

    [Fact] public async Task Program_is_asked_to_close_and_never_forced()
    {
        // A copy with its own path, so nothing else is touched.
        var dir = Directory.CreateTempSubdirectory("wdt-").FullName; foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Trouble))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        var exe = Path.Combine(dir, "Troublemaker.exe");
        async Task<Outcome> Try(string mode) { using var p = Process.Start(exe, [mode, "15"]); await Task.Delay(1500); var r = await Actions.Close(exe); bool gone = p.HasExited; if (!gone) { p.Kill(); p.WaitForExit(); } Assert.Equal(r == Outcome.Done, gone); return r; }
        try
        {
            Assert.Equal(Outcome.Done, await Try("window")); Assert.Equal(Outcome.StillOpen, await Try("stubborn")); Assert.Equal(Outcome.NoWindow, await Try("nosleep"));
            Assert.Equal(Outcome.NotFound, await Actions.Close(exe));
            Assert.Equal(Outcome.Done, Actions.Reopen(exe)); Assert.Equal(Outcome.NotFound, Actions.Reopen(exe + "x"));
        }
        finally { await Task.Delay(700); Directory.Delete(dir, true); }
    }

    [Fact] public async Task Windows_itself_is_never_touched()
    {
        Assert.Equal(Outcome.Refused, await Actions.Close(Environment.ExpandEnvironmentVariables(@"%windir%\explorer.exe")));
        Assert.Equal(Outcome.Refused, await Actions.SetTask(@"\Microsoft\Windows\Defrag\ScheduledDefrag", false));
        Assert.Equal(Outcome.Refused, AdminPart.Do("task-off", @"\microsoft\windows\Defrag\ScheduledDefrag").Item1);
        Assert.Equal(Outcome.Refused, AdminPart.Do("format", "C:").Item1);
        foreach (var bad in new[] { null, "", "/a", "No such device" }) Assert.Equal(Outcome.NotFound, AdminPart.Do("wake-off", bad).Item1);
    }

    [Fact] public void Ignored_program_leaves_the_line_up_and_returns()
    {
        var dir = Directory.CreateTempSubdirectory("wdt-").FullName; var place = new Place(["--data", dir]);
        using (var s = new Store(place.History)) for (int i = 0; i < 3; i++) s.Add(new Incident { Time = DateTime.UtcNow.AddHours(-i), App = i == 2 ? "b" : "a", Confidence = Confidence.Sure });
        var m = new Model(place); m.Refresh(true); Assert.Equal(["a", "b"], m.Suspects().Select(x => x.App)); Assert.Equal(1, m.Before(m.All[0]));
        m.Edit(s => s.Ignored.Add("A")); m.Remember(ChangeKind.Ignored, "a", "a"); Assert.Equal(["b"], m.Suspects().Select(x => x.App));
        m.Edit(s => s.Ignored.Clear()); m.Forgive(m.Settings.Changes[0]); Assert.Equal(2, m.Suspects().Count); Assert.NotNull(m.Settings.Changes[0].Undone); Assert.False(m.Watching);
        Directory.Delete(dir, true);
    }

    [Theory] [InlineData(true)] [InlineData(false)]
    public void Every_reason_the_engine_gives_has_its_own_words(bool arabic)
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack; Look.Arabic = arabic; var known = new[] { "came over a full-screen window without a switch", "nobody touched the mouse or keyboard", "came up while typing or moving the mouse, without a switch", "a click or Enter just before may have opened it", "console window", "power button" };
        Assert.Equal(known.Length, known.Select(w => Words.Proof(new Incident { Why = w })).Append(Words.Proof(new Incident { Why = "?" })).Distinct().Count() - 1);
        foreach (var k in Enum.GetValues<IncidentKind>()) foreach (var c in Enum.GetValues<Confidence>()) Assert.NotEmpty(Words.Title(new Incident { Kind = k, Confidence = c, App = "x" }) + Words.Story(new Incident { Kind = k, Confidence = c }));
    }
}
