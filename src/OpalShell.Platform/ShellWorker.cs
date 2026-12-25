using System.Collections.Concurrent;

namespace OpalShell.Platform;

/// <summary>One background STA thread for shell calls, which can be slow and may need STA.</summary>
public sealed class ShellWorker : IDisposable
{
    readonly BlockingCollection<Action> jobs = [];

    public ShellWorker(Action<Exception> failed)
    {
        var thread = new Thread(() =>
        {
            foreach (Action job in jobs.GetConsumingEnumerable())
                try { job(); }
                catch (Exception ex) { failed(ex); }
        }) { IsBackground = true, Name = "shell" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public void Run(Action job) { if (!jobs.IsAddingCompleted) jobs.Add(job); }
    public void Dispose() => jobs.CompleteAdding();
}
