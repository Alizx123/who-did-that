using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using WhoDidThat.Core;

namespace WhoDidThat.Ui;

enum Outcome { Done, NoWindow, StillOpen, Refused, NotFound, Declined, Failed }

/// <summary>Everything a button can change. Nothing here deletes a file or ends a program by force.</summary>
static class Actions
{
    static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";

    public static bool PartOfWindows(string path) => path == null || path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase);
    public static bool CanClose(string path) => !PartOfWindows(path) && !path.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase);
    /// <summary>Tasks that belong to Windows keep it updated and healthy.</summary>
    public static bool CanStop(string task) => task != null && task.StartsWith('\\') && !task.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase);

    public static Outcome ShowFile(string path)
    {
        if (!File.Exists(path)) return Outcome.NotFound;
        using var p = Process.Start(new ProcessStartInfo(Windows + "explorer.exe", $"/select,\"{path}\""));
        return Outcome.Done;
    }

    public static async Task<Outcome> Close(string path)
    {
        if (!CanClose(path)) return Outcome.Refused;
        var pids = Native.Running(path);
        if (pids.Count == 0) return Outcome.NotFound;
        var (asked, refused) = Native.AskToClose(pids);
        if (asked == 0) return refused > 0 ? Outcome.Refused : Outcome.NoWindow;
        for (int i = 0; i < 20; i++) { await Task.Delay(200); if (Native.Running(path).Count == 0) return Outcome.Done; }
        return Outcome.StillOpen;
    }

    public static Outcome Reopen(string path)
    {
        if (!File.Exists(path)) return Outcome.NotFound;
        try { using var p = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) }); return Outcome.Done; }
        catch (Win32Exception) { return Outcome.Failed; }
    }

    /// <summary>Tries as the normal user first; asks for admin only when Windows says no.</summary>
    public static async Task<Outcome> SetTask(string task, bool on)
    {
        if (!CanStop(task)) return Outcome.Refused;
        var r = SetTaskHere(task, on);
        return r == Outcome.Refused ? (await AsAdmin(on ? "task-on" : "task-off", task)).Outcome : r;
    }

    public static Outcome SetTaskHere(string task, bool on)
    {
        try
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); service.Connect();
            dynamic t = service.GetFolder("\\").GetTask(task);
            t.Enabled = on;
            return (bool)service.GetFolder("\\").GetTask(task).Enabled == on ? Outcome.Done : Outcome.Failed;
        }
        catch (UnauthorizedAccessException) { return Outcome.Refused; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return Outcome.NotFound; }
        catch (COMException) { return Outcome.Failed; }
    }

    public static async Task<Outcome> SetStartup(bool on)
    {
        if (Startup.Installed) return (await AsAdmin(on ? "startup-on" : "startup-off", null)).Outcome;
        try { Startup.SetRunKey(on); return Outcome.Done; } catch (UnauthorizedAccessException) { return Outcome.Refused; }
    }

    public static List<string> WakeDevices() => PowerCfg("/devicequery", "wake_armed").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.Equals("NONE", StringComparison.OrdinalIgnoreCase)).ToList();
    public static async Task<Outcome> SetWake(string device, bool on) => (await AsAdmin(on ? "wake-on" : "wake-off", device)).Outcome;
    public static async Task<(Outcome Outcome, List<Blocker> Found)> SleepBlockers() { var (o, text) = await AsAdmin("requests", null); return (o, Clues.Blockers(text)); }

    public static string PowerCfg(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe")) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info); var text = p.StandardOutput.ReadToEnd(); p.WaitForExit();
        return text;
    }

    /// <summary>One action, one Windows prompt. The answer comes back through a pipe only this user can open.</summary>
    static async Task<(Outcome Outcome, string Text)> AsAdmin(string verb, string target)
    {
        var name = "WhoDidThat-" + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var info = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var a in new[] { "--admin", name, verb, target }) if (a != null) info.ArgumentList.Add(a);
        try
        {
            using var p = await Task.Run(() => Process.Start(info));
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(limit.Token);
            using var r = new StreamReader(pipe); var all = await r.ReadToEndAsync(limit.Token);
            int cut = all.IndexOf('\n');
            return cut > 0 && Enum.TryParse<Outcome>(all[..cut], out var o) ? (o, all[(cut + 1)..]) : (Outcome.Failed, "");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return (Outcome.Declined, ""); }
        catch (Exception ex) when (ex is Win32Exception or OperationCanceledException or IOException or UnauthorizedAccessException) { return (Outcome.Failed, ""); }
    }
}

/// <summary>Runs as admin for a moment. It knows a few things to do and checks the target itself.</summary>
static class AdminPart
{
    public static int Run(string pipe, string verb, string target)
    {
        var (outcome, text) = Do(verb, target);
        using var c = new NamedPipeClientStream(".", pipe, PipeDirection.Out);
        c.Connect(5000);
        using var w = new StreamWriter(c); w.Write(outcome + "\n" + text);
        return outcome == Outcome.Done ? 0 : 1;
    }

    public static (Outcome, string) Do(string verb, string target)
    {
        switch (verb)
        {
            case "requests": return (Outcome.Done, Actions.PowerCfg("/requests"));
            case "task-off" or "task-on": return (Actions.CanStop(target) ? Actions.SetTaskHere(target, verb == "task-on") : Outcome.Refused, "");
            case "startup-on" or "startup-off":
                if (!Startup.HasTask) return (Outcome.NotFound, "");
                Startup.SetTask(verb == "startup-on"); return (Startup.On == (verb == "startup-on") ? Outcome.Done : Outcome.Failed, "");
            case "wake-off" or "wake-on":
                bool on = verb == "wake-on";
                if (string.IsNullOrWhiteSpace(target) || target.StartsWith('/') || Actions.WakeDevices().Contains(target) == on) return (on && !string.IsNullOrWhiteSpace(target) ? Outcome.Done : Outcome.NotFound, "");
                Actions.PowerCfg(on ? "/deviceenablewake" : "/devicedisablewake", target);
                return (Actions.WakeDevices().Contains(target) == on ? Outcome.Done : Outcome.Failed, "");
            default: return (Outcome.Refused, "");
        }
    }
}
