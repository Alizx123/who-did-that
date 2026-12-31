using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WhoDidThat.Core;

public enum ChangeKind { TaskOff, Closed, WakeOff, Ignored }

/// <summary>Something the user changed with a button here, so it can be put back.</summary>
public class Change
{
    public ChangeKind Kind { get; set; }
    /// <summary>The task path, program file, device name or program name.</summary>
    public string Target { get; set; }
    public string Name { get; set; }
    public DateTime Time { get; set; }
    public DateTime? Undone { get; set; }
}

/// <summary>What the user chose. A small file of its own: the history may belong to the admin recorder, this always belongs to the user.</summary>
public class UserSettings
{
    public string Language { get; set; } = "auto";
    public string Theme { get; set; } = "auto";
    public int KeepDays { get; set; } = 14;
    public bool Welcomed { get; set; }
    public bool CheckUpdates { get; set; } = true;
    public DateTime? LastCheck { get; set; }
    public DateTime? ClearedBefore { get; set; }
    public List<string> Ignored { get; set; } = [];
    /// <summary>Verdicts the user said are wrong.</summary>
    public List<string> Wrong { get; set; } = [];
    public List<Change> Changes { get; set; } = [];

    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public static string Key(Incident i) => $"{i.Time.Ticks}/{i.App}";
    public bool Hides(Incident i) => i.Time < ClearedBefore || (i.App != null && Ignored.Contains(i.App, StringComparer.OrdinalIgnoreCase)) || Wrong.Contains(Key(i));

    /// <summary>A missing or damaged file means the defaults.</summary>
    public static UserSettings Load(string file)
    {
        try
        {
            var s = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(file)) ?? new();
            s.KeepDays = Math.Clamp(s.KeepDays, 1, 90); s.Ignored ??= []; s.Wrong ??= []; s.Changes ??= [];
            return s;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Reads the file again right before writing, so the window and the lamp don't undo each other's changes.</summary>
    public static UserSettings Edit(string file, Action<UserSettings> change)
    {
        var s = Load(file); change(s);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var draft = file + ".new"; File.WriteAllText(draft, JsonSerializer.Serialize(s, Pretty)); File.Move(draft, file, true);
        return s;
    }
}

/// <summary>Where things are, and the names the two programs use to find each other.</summary>
public class Place
{
    public string Folder { get; }
    public string History => Path.Combine(Folder, "history.db");
    public string Settings { get; }
    public string Name { get; }
    public string[] Arguments { get; }

    public Place(string[] args)
    {
        int at = Array.IndexOf(args, "--data"); bool own = at >= 0 && at + 1 < args.Length;
        Folder = Path.GetFullPath(own ? args[at + 1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WhoDidThat"));
        Settings = Path.Combine(own ? Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhoDidThat"), "settings.json");
        Arguments = own ? ["--data", Folder] : [];
        Name = "WhoDidThat-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Folder.ToLowerInvariant())))[..16];
    }
}
