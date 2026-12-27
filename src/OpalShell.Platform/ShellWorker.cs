using System.Collections.Concurrent;

namespace OpalShell.Platform;

/// <summary>One background thread for shell calls, which can be slow and may need STA.</summary>
public sealed class ShellWorker : IDisposable
{
    readonly BlockingCollection<Action> jobs = [];

    public ShellWorker(Action<Exception> failed, ApartmentState apartment = ApartmentState.STA)
    {
        var thread = new Thread(() =>
        {
            foreach (Action job in jobs.GetConsumingEnumerable())
                try { job(); }
                catch (Exception ex) { failed(ex); }
        }) { IsBackground = true, Name = "shell" };
        thread.SetApartmentState(apartment);
        thread.Start();
    }

    public void Run(Action job) { if (!jobs.IsAddingCompleted) jobs.Add(job); }
    public void Dispose() => jobs.CompleteAdding();
}
