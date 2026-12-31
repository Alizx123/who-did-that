using System.Text.RegularExpressions;

namespace WhoDidThat.Core;

public record TaskRun(string Path, DateTime LastRun, string Exe, string Arguments);
public record Blocker(string Section, string Kind, string Name);

/// <summary>Small decisions on text and times, kept apart from Windows so they can be tested.</summary>
public static partial class Clues
{
    /// <summary>Only the script file out of a command line. The rest can hold passwords, so it is dropped here.</summary>
    public static string Script(string commandLine)
    {
        var m = ScriptFile().Match(commandLine ?? "");
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }

    [GeneratedRegex(@"""+([^""]+\.(?:bat|cmd|ps1|vbs|vbe|js|jse|wsf|py))""|(?<=^|\s|"")([^\s""]+\.(?:bat|cmd|ps1|vbs|vbe|js|jse|wsf|py))(?=$|\s|"")", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptFile();

    /// <summary>The one task that ran one of these programs at that moment. Several matches mean no answer.</summary>
    public static string TaskFor(DateTime started, IReadOnlyCollection<string> programs, string script, IEnumerable<TaskRun> tasks)
    {
        // A task can name the script itself as its program; Windows then runs it with cmd or another host.
        if (script != null) programs = [.. programs, System.IO.Path.GetFileNameWithoutExtension(script)];
        var near = tasks.Where(t => Math.Abs((t.LastRun - started).TotalSeconds) <= 3
            && programs.Contains(System.IO.Path.GetFileNameWithoutExtension((t.Exe ?? "").Trim('"')), StringComparer.OrdinalIgnoreCase)).ToList();
        if (near.Count > 1 && script != null)
            near = near.Where(t => (t.Arguments ?? "").Contains(System.IO.Path.GetFileName(script), StringComparison.OrdinalIgnoreCase)).ToList();
        return near.Count == 1 ? near[0].Path : null;
    }

    /// <summary>Reads "powercfg /requests". Only the sections that really stop sleep or the screen from turning off.</summary>
    /// <summary>"USB Audio Device (USB\VID_1&PID_2\7&22)" is just "USB Audio Device" to people.</summary>
    static string WithoutId(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^()\\\s]+\\[^()]*\)$", "");

    /// <summary>The same one, seen shortly before the recorder was restarted. Null when this is a new one.</summary>
    public static Incident Continued(IEnumerable<Incident> earlier, string app, string section, DateTime now) =>
        earlier.Where(i => i.Kind == IncidentKind.Blocker && i.App == app && i.Why == section && now - i.Time.AddSeconds(i.Lasted ?? 0) < TimeSpan.FromMinutes(10)).MaxBy(i => i.Time);

    public static List<Blocker> Blockers(string text)
    {
        var found = new List<Blocker>(); string section = null;
        foreach (var line in text.Split('\n').Select(l => l.Trim()))
        {
            if (line.EndsWith(':') && line.Length > 1 && line[..^1].All(char.IsAsciiLetterUpper)) section = line[..^1];
            else if (section is "DISPLAY" or "SYSTEM" or "AWAYMODE" && line.StartsWith('[') && line.IndexOf(']') is > 0 and var end)
                found.Add(new Blocker(section, line[1..end], WithoutId(line[(end + 1)..].Trim())));
        }
        return found;
    }

    /// <summary>What the wake event of Windows says. Type 1 is the power button, 5 a device, 6 a timer.</summary>
    public static Incident Wake(DateTime time, int type, string source, string timerOwner) => type switch
    {
        1 => new() { Kind = IncidentKind.Wake, Time = time, Confidence = Confidence.Sure, Why = "power button" },
        5 => new() { Kind = IncidentKind.Wake, Time = time, Confidence = Confidence.Sure, Why = "device", App = Text(source) },
        6 => new() { Kind = IncidentKind.Wake, Time = time, Confidence = Confidence.Sure, Why = "timer", App = Text(timerOwner) ?? Text(source) },
        _ => new() { Kind = IncidentKind.Wake, Time = time, Confidence = Confidence.None, Why = "not recorded by Windows", App = Text(source) },
    };

    static string Text(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
