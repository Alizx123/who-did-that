using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using WhoDidThat.Core;

namespace WhoDidThat.Recorder;

/// <summary>Who woke the PC (from the Windows log) and, as admin, who keeps it from sleeping. Checked now and then, off the tray's thread.</summary>
class PowerRecorder(Store store, Func<UserSettings> settings, bool admin, Action<Exception> failed) : IRecorder
{
    readonly Dictionary<Blocker, Incident> active = [];
    readonly object gate = new();
    Action<Incident> report; System.Threading.Timer timer;

    public void Start(Action<Incident> to) { report = to; timer = new(_ => Check(), null, 0, 5 * 60_000); }
    /// <summary>The wake event is written a little after the PC is back.</summary>
    public void Resumed() => timer?.Change(15_000, 5 * 60_000);
    public void Dispose() => timer?.Dispose();

    void Check()
    {
        lock (gate)
        {
            try { Wakes(); } catch (Exception ex) { failed(ex); }
            if (admin) try { Blockers(); } catch (Exception ex) { failed(ex); }
        }
    }

    void Wakes()
    {
        var q = new EventLogQuery("System", PathType.LogName, $"*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= {(long)TimeSpan.FromDays(settings().KeepDays).TotalMilliseconds}]]]");
        using var r = new EventLogReader(q);
        while (r.ReadEvent() is { } e)
            using (e)
            {
                var data = XElement.Parse(e.ToXml()).Descendants().Where(x => x.Name.LocalName == "Data").ToDictionary(x => (string)x.Attribute("Name"), x => x.Value);
                var time = DateTime.Parse(data["WakeTime"], null, System.Globalization.DateTimeStyles.AdjustToUniversal);
                if (!(time < settings().ClearedBefore) && !store.Has(IncidentKind.Wake, time)) report(Clues.Wake(time, int.Parse(data["WakeSourceType"]), data["WakeSourceText"], data["WakeTimerOwner"]));
            }
    }

    void Blockers()
    {
        using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/requests") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
        var now = Clues.Blockers(p.StandardOutput.ReadToEnd()).ToHashSet();
        p.WaitForExit();
        foreach (var gone in active.Keys.Except(now).ToList()) active.Remove(gone);
        foreach (var b in now)
        {
            if (!active.TryGetValue(b, out var i))
            {
                var app = b.Kind == "PROCESS" ? Path.GetFileNameWithoutExtension(b.Name) : b.Name; var why = b.Section.ToLowerInvariant();
                active[b] = i = Clues.Continued(store.Since(DateTime.UtcNow.AddDays(-2)), app, why, DateTime.UtcNow) ?? new Incident { Kind = IncidentKind.Blocker, Time = DateTime.UtcNow, Confidence = Confidence.Sure, Why = why, App = app, Path = b.Kind == "PROCESS" ? b.Name : null };
            }
            i.Lasted = (DateTime.UtcNow - i.Time).TotalSeconds;
            report(i);
        }
    }
}
