// WhoDidThatRecorder                     run in the tray
// WhoDidThatRecorder --data <folder>     keep the history somewhere else (tests)
// WhoDidThatRecorder --stop              close the one that is running
// WhoDidThatRecorder --health            print how the recorder has been doing, and the latest incidents
using System.Security.Principal;
using WhoDidThat;
using WhoDidThat.Core;
using WhoDidThat.Recorder;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var place = new Place(args);
        if (args.Contains("--health")) return Print(place.History);

        var name = place.Name;
        EventWaitHandle stop; Mutex single; bool first;
        try { stop = Signals.Event(name + "-stop"); single = Signals.Single(name, out first); }
        catch (UnauthorizedAccessException) { return args.Contains("--stop") ? 5 : 0; } // one is already running as admin
        using var _1 = stop; using var _2 = single;
        if (args.Contains("--stop")) { if (!first) stop.Set(); return 0; }
        if (!first) return 0;
        stop.Reset(); // an old request that nobody was there to answer is not for us
        Directory.CreateDirectory(place.Folder);
        ApplicationConfiguration.Initialize();
        Store store;
        try { store = new Store(place.History); } catch (Microsoft.Data.Sqlite.SqliteException) { return 3; } // not ours to write, or damaged
        using var app = new App(store, place, new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator));
        var ui = new WindowsFormsSynchronizationContext();
        ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => ui.Post(_ => Application.Exit(), null), null, -1, true);
        Application.Run(app);
        return 0;
    }

    static int Print(string file)
    {
        if (!File.Exists(file)) { Console.WriteLine("no history yet"); return 1; }
        using var s = new Store(file, readOnly: true); var h = s.Health();
        Console.WriteLine($"awake and recording: {h.Hours:0.00} h (longest run {h.LongestHours:0.00} h), cpu {h.CpuPercent:0.00}%, peak memory {h.PeakMb:0} MB, runs {h.Runs}, crashes {h.Crashes}, errors {h.Errors}");
        Console.WriteLine("focus: " + string.Join(", ", s.Counts().OrderByDescending(c => c.Value).Select(c => $"{c.Key} {c.Value}")));
        foreach (var i in s.Since(DateTime.UtcNow.AddDays(-90)).Take(30))
            Console.WriteLine($"{i.Time.ToLocalTime():MM-dd HH:mm:ss} {i.Kind} {i.Confidence} {i.App ?? "?"} started by {i.StartedBy ?? "?"}, task {i.Task ?? "-"}, script {i.Script ?? "-"}, over {i.Victim ?? "-"}{(i.Fullscreen ? " (full screen)" : "")}, {i.Lasted:0.0}s: {i.Why}");
        return 0;
    }
}
