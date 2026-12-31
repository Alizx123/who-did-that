using System.Collections.Concurrent;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;
using WhoDidThat.Core;

namespace WhoDidThat.Recorder;

/// <summary>Admin only. Windows reports every program start here, so even one that lived for a few milliseconds has a name and a starter.</summary>
class StartsTrace : IDisposable
{
    public record Start(string Name, int Parent, string Script, DateTime Time);
    public readonly ConcurrentDictionary<int, Start> Recent = [];
    readonly TraceEventSession session;

    public StartsTrace(Action<Exception> failed)
    {
        session = new TraceEventSession("WhoDidThatKernel") { StopOnDispose = true };
        session.EnableKernelProvider(KernelTraceEventParser.Keywords.Process);
        session.Source.Kernel.ProcessStart += e => Recent[e.ProcessID] = new(Path.GetFileNameWithoutExtension(e.ImageFileName), e.ParentID, Clues.Script(e.CommandLine), e.TimeStamp.ToUniversalTime());
        new Thread(() => { try { session.Source.Process(); } catch (Exception ex) { failed(ex); } }) { IsBackground = true }.Start();
    }

    public void Tidy() { foreach (var (pid, s) in Recent) if ((DateTime.UtcNow - s.Time).TotalSeconds > 60) Recent.TryRemove(pid, out _); }
    public void Dispose() => session.Dispose();
}
