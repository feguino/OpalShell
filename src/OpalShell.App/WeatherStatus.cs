using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The weather at one place. It exists only while the menu bar shows it, and asks for a forecast once an hour. The forecast is
/// kept in memory, and the place isn't written to the log.
/// </summary>
sealed class WeatherStatus : IDisposable
{
    static readonly TimeSpan pace = TimeSpan.FromHours(1);
    static readonly TimeSpan[] patience = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), pace]; // after it didn't work, once and more often
    const int Soonest = 60_000; // for a user who asks again and again

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly OpenMeteo service = new();
    readonly DispatcherQueueTimer next;
    readonly Action changed;
    long due, asked = -Soonest; // when to ask again, and when that was last done
    int failures;
    bool asking, disposed;

    public WeatherPlace Place { get; }
    /// <summary>The last one, or null before the first.</summary>
    public WeatherReport? Report { get; private set; }
    /// <summary>The last try didn't work.</summary>
    public bool Failed => failures > 0;
    public bool CanRefresh => !asking && Environment.TickCount64 - asked >= Soonest;

    /// <param name="changed">Called when there is something new to show.</param>
    public WeatherStatus(WeatherPlace place, Action changed)
    {
        (Place, this.changed) = (place, changed);
        next = queue.CreateTimer();
        next.IsRepeating = false;
        next.Tick += (_, _) => Log.Guard(Freshen);
        Ask();
    }

    /// <summary>Asks if it is time to. The timer does that too, but it doesn't count the time that the PC slept.</summary>
    public void Freshen() { if (Environment.TickCount64 >= due) Ask(); }

    public void Refresh() { if (CanRefresh) Ask(); }

    void Ask()
    {
        if (asking || disposed) return;
        (asking, asked) = (true, Environment.TickCount64);
        next.Stop();
        Task.Run(async () =>
        {
            WeatherReport? report = null;
            bool refused = false;
            try { report = await service.Forecast(Place); }
            catch (Exception ex) when (OpenMeteo.IsExpected(ex))
            {
                refused = OpenMeteo.Refuses(ex);
                if (!disposed) Log.Write($"weather: {OpenMeteo.Describe(ex)}");
            }
            queue.TryEnqueue(() => Log.Guard(() => Answered(report, refused)));
        });
    }

    void Answered(WeatherReport? report, bool refused)
    {
        if (disposed) return;
        asking = false;
        failures = report == null ? failures + 1 : 0;
        Report = report ?? Report;
        TimeSpan wait = report != null || refused ? pace : patience[Math.Min(failures, patience.Length) - 1];
        due = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        next.Interval = wait + TimeSpan.FromMilliseconds(50); // surely after it is due
        next.Start();
        changed();
    }

    public void Dispose()
    {
        disposed = true;
        next.Stop();
        service.Dispose();
    }
}
