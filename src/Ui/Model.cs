using System.Diagnostics;
using Microsoft.Data.Sqlite;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

record Suspect(string App, string Path, int Count);

/// <summary>What the window knows: the history, the user's choices, and whether anybody is watching.</summary>
class Model(Place place)
{
    public Place Place => place;
    public UserSettings Settings { get; private set; } = UserSettings.Load(place.Settings);
    /// <summary>Newest first, without what the user has hidden.</summary>
    public List<Incident> All { get; private set; } = [];
    public bool Unreadable { get; private set; }
    DateTime read;

    /// <summary>True when there was something new.</summary>
    public bool Refresh(bool force = false)
    {
        var at = File.GetLastWriteTimeUtc(place.History);
        if (at == read && !force) return false;
        try
        {
            if (File.Exists(place.History)) { using var s = new Store(place.History, readOnly: true); All = s.Since(DateTime.UtcNow.AddDays(-Settings.KeepDays)).Where(i => !Settings.Hides(i)).ToList(); }
            read = at; Unreadable = false; return true;
        }
        catch (SqliteException) { Unreadable = true; return false; } // busy or damaged: keep what is on screen and try again
    }

    public void Edit(Action<UserSettings> change)
    {
        Settings = UserSettings.Edit(place.Settings, change); Refresh(true);
        if (EventWaitHandle.TryOpenExisting(place.Name + "-changed", out var e)) using (e) e.Set();
    }

    public void Remember(ChangeKind kind, string target, string name) => Edit(s => s.Changes.Insert(0, new Change { Kind = kind, Target = target, Name = name, Time = DateTime.UtcNow }));
    public void Forgive(Change c) => Edit(s => { foreach (var x in s.Changes.Where(x => x.Time == c.Time && x.Target == c.Target)) x.Undone = DateTime.UtcNow; });

    public static bool Accuses(Incident i) => i.Kind == IncidentKind.Flash || i is { Kind: IncidentKind.Steal, Confidence: not Confidence.None } || i is { Kind: IncidentKind.Wake, Why: "device" or "timer", App: not null };

    public List<Suspect> Suspects() => All.Where(i => Accuses(i) && i.App != null && i.Time > DateTime.UtcNow.AddDays(-7)).GroupBy(i => i.App, StringComparer.OrdinalIgnoreCase)
        .Select(g => new Suspect(g.Key, g.FirstOrDefault(i => i.Path != null)?.Path, g.Count())).OrderByDescending(s => s.Count).ToList();

    public int Before(Incident i) => All.Count(x => x.Id != i.Id && x.Kind == i.Kind && x.App != null && string.Equals(x.App, i.App, StringComparison.OrdinalIgnoreCase) && x.Time < i.Time && x.Time > i.Time.AddDays(-7));

    public bool Watching
    {
        get { try { if (!Mutex.TryOpenExisting(place.Name, out var m)) return false; m.Dispose(); return true; } catch (UnauthorizedAccessException) { return true; } }
    }

    public void StartWatching()
    {
        if (Startup.Installed && place.Arguments.Length == 0 && Startup.HasTask) { Startup.Run(); return; } // the task gives it the rights chosen at setup
        using var p = Process.Start(new ProcessStartInfo(Startup.Recorder, place.Arguments));
    }
    public void StopWatching() { if (EventWaitHandle.TryOpenExisting(place.Name + "-stop", out var e)) using (e) e.Set(); }
}
