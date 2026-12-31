using WhoDidThat.Core;

namespace WhoDidThat.Recorder;

/// <summary>Asks the Windows Task Scheduler which tasks ran, and when. Reads only.</summary>
static class TaskFinder
{
    public static string Find(Incident i) => i.Born is { } born && i.Chain.Count > 0 ? Clues.TaskFor(born.ToLocalTime(), i.Chain, i.Script, Runs(born.ToLocalTime())) : null;

    static List<TaskRun> Runs(DateTime near)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
        service.Connect();
        var all = new List<TaskRun>();
        Read(service.GetFolder("\\"), near, all);
        return all;
    }

    static void Read(dynamic folder, DateTime near, List<TaskRun> all)
    {
        foreach (dynamic t in folder.GetTasks(1)) // 1: hidden ones too
        {
            try
            {
                DateTime last = t.LastRunTime;
                if (Math.Abs((last - near).TotalSeconds) > 5) continue;
                foreach (dynamic a in t.Definition.Actions) if (a.Type == 0) all.Add(new TaskRun((string)t.Path, last, Environment.ExpandEnvironmentVariables((string)a.Path ?? ""), (string)a.Arguments));
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or FileNotFoundException) { } // a task that went away or can't be read
        }
        foreach (dynamic f in folder.GetFolders(0)) Read(f, near, all);
    }
}
