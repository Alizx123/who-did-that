namespace WhoDidThat.Core;

public enum IncidentKind { Steal, Flash, Wake, Blocker }

/// <summary>One thing that happened, and who did it. Window titles, typed text and command lines never get in here.</summary>
public class Incident
{
    public long Id { get; set; }
    public DateTime Time { get; set; }
    public IncidentKind Kind { get; set; }
    /// <summary>The program (or device) that did it. Null when Windows does not know.</summary>
    public string App { get; set; }
    public string Path { get; set; }
    public string StartedBy { get; set; }
    /// <summary>The scheduled task that probably started it.</summary>
    public string Task { get; set; }
    /// <summary>The script file it was running, without its arguments.</summary>
    public string Script { get; set; }
    public string Victim { get; set; }
    public bool Fullscreen { get; set; }
    public Confidence Confidence { get; set; }
    public string Why { get; set; }
    public double? Lasted { get; set; }

    /// <summary>Only for finding the task. Not stored.</summary>
    public DateTime? Born { get; set; }
    public List<string> Chain { get; set; } = [];
}

/// <summary>Watches all the time and reports incidents.</summary>
public interface IRecorder : IDisposable
{
    void Start(Action<Incident> report);
}
