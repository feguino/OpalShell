using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The weather at one place. It exists only while the menu bar or a widget shows it, and asks for a forecast once an hour. The forecast is
/// kept in memory, and the place isn't written to the log.
/// </summary>
sealed class WeatherStatus : IDisposable
{
    static readonly TimeSpan pace = TimeSpan.FromHours(1);
    static readonly TimeSpan[] patience = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), pace]; // after it didn't work, once and more often
    const int Soonest = 60_000; // for a user who asks again and again

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly OpenMeteo service = new();
    readonly PanelTimer next;
    long due, asked = -Soonest; // when to ask again, and when that was last done
    int failures;
    bool asking, disposed;

    /// <summary>There is something new to show.</summary>
    public event Action? Changed;
    /// <summary>Null until the user has chosen one. Nothing is asked then.</summary>
    public WeatherPlace? Place { get; private set; }
    public string PlaceName => Place?.Name ?? "";
    /// <summary>The last one, or null before the first.</summary>
    public WeatherReport? Report { get; private set; }
    /// <summary>The last try didn't work.</summary>
    public bool Failed => failures > 0;
    public bool CanRefresh => Place != null && !asking && Environment.TickCount64 - asked >= Soonest;

    public WeatherStatus()
    {
        next = new PanelTimer(pace, repeats: false, Freshen);
    }

    /// <summary>Goes to another place, or asks again if it is time to.</summary>
    public void Follow(WeatherPlace? place)
    {
        if (place == Place) { Freshen(); return; }
        (Place, Report, failures, asking) = (place, null, 0, false); // an answer for the old place is left out
        next.Stop();
        Ask();
    }

    /// <summary>Asks if it is time to. The timer does that too, but it doesn't count the time that the PC slept.</summary>
    public void Freshen() { if (Environment.TickCount64 >= due) Ask(); }

    public void Refresh() { if (CanRefresh) Ask(); }

    void Ask()
    {
        if (asking || disposed || Place is not { } place) return;
        (asking, asked) = (true, Environment.TickCount64);
        next.Stop();
        Task.Run(async () =>
        {
            WeatherReport? report = null;
            bool refused = false;
            try { report = await service.Forecast(place); }
            catch (Exception ex) when (OpenMeteo.IsExpected(ex))
            {
                refused = OpenMeteo.Refuses(ex);
                if (!disposed) Log.Write($"weather: {WebFailure.Describe(ex)}");
            }
            queue.TryEnqueue(() => Log.Guard(() => Answered(place, report, refused)));
        });
    }

    void Answered(WeatherPlace place, WeatherReport? report, bool refused)
    {
        if (disposed || place != Place) return;
        asking = false;
        failures = report == null ? failures + 1 : 0;
        Report = report ?? Report;
        TimeSpan wait = report != null || refused ? pace : patience[Math.Min(failures, patience.Length) - 1];
        due = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        next.Interval = wait + TimeSpan.FromMilliseconds(50); // surely after it is due
        next.Start();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        disposed = true;
        next.Dispose();
        service.Dispose();
    }
}
