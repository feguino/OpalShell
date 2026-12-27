using System.Text.Json;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>Looks for a newer OpalShell once a day, and only remembers what it found. Installing is up to the user, in Settings.</summary>
sealed class UpdateCheck : IDisposable
{
    static readonly TimeSpan first = TimeSpan.FromMinutes(2), day = TimeSpan.FromDays(1); // signing in is busy enough

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly DispatcherQueueTimer timer;
    bool disposed;

    /// <summary>Null if there is nothing newer.</summary>
    public Version? Found { get; private set; }

    public UpdateCheck()
    {
        timer = queue.CreateTimer();
        timer.IsRepeating = false;
        timer.Interval = first;
        timer.Tick += (_, _) => Log.Guard(Look);
        timer.Start();
    }

    void Look()
    {
        if (disposed) return;
        timer.Interval = day;
        timer.Start();
        Task.Run(async () =>
        {
            try
            {
                Updater.Clean(); // the setup that installed this version, for one
                Version? found = await Updater.Look();
                queue.TryEnqueue(() => { if (!disposed) Found = found; });
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or IOException) { Log.Write($"update check: {ex.GetType().Name}"); } // tomorrow again
        });
    }

    public void Dispose()
    {
        disposed = true;
        timer.Stop();
    }
}
