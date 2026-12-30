using Windows.Foundation;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// A timer for something that exists only for a while, such as a panel or the widgets. Windows' own timer and what it calls keep each other
/// in memory for good, with two handles each time, unless they are parted. Dispose does that.
/// </summary>
sealed class PanelTimer : IDisposable
{
    readonly DispatcherQueueTimer timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
    readonly TypedEventHandler<DispatcherQueueTimer, object> tick;

    public PanelTimer(TimeSpan interval, bool repeats, Action action)
    {
        (timer.Interval, timer.IsRepeating) = (interval, repeats);
        timer.Tick += tick = (_, _) => Log.Guard(action);
    }

    public TimeSpan Interval { get => timer.Interval; set => timer.Interval = value; }
    public bool IsRunning => timer.IsRunning;

    public void Start() => timer.Start();
    public void Stop() => timer.Stop();

    public void Dispose()
    {
        timer.Stop();
        timer.Tick -= tick;
    }
}
