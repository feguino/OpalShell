using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>The one timer of the status island. It wakes up once a second while it runs, and never otherwise.</summary>
sealed class BarTimer : IDisposable
{
    static readonly TimeSpan longest = TimeSpan.FromSeconds(30); // of the sound, if nobody is there

    readonly DispatcherQueueTimer clock = DispatcherQueue.GetForCurrentThread().CreateTimer();
    readonly Action changed, over;
    bool ringing;

    public static long Now => Environment.TickCount64;

    /// <summary>Null while none is set.</summary>
    public Countdown? Current { get; private set; }
    public bool IsOver => Current?.IsOver(Now) == true;
    /// <summary>The length to offer for the next one.</summary>
    public int Minutes { get; private set; } = 5;

    /// <param name="changed">Called when there is something new to show.</param>
    /// <param name="over">Called once when the time is up.</param>
    public BarTimer(Action changed, Action over)
    {
        (this.changed, this.over) = (changed, over);
        clock.IsRepeating = false;
        clock.Tick += (_, _) => Log.Guard(Tick);
    }

    void Tick()
    {
        if (ringing) { Quiet(); return; }
        if (IsOver)
        {
            ringing = true;
            if (!Alarm.Start()) Log.Write("the timer has no sound");
            over();
        }
        Follow();
    }

    /// <summary>Wakes up when there is something to do, and tells what is new.</summary>
    void Follow()
    {
        clock.Stop();
        if (ringing) clock.Interval = longest;
        else if (Current is { Paused: false } running) clock.Interval = TimeSpan.FromMilliseconds(Math.Max(1, running.UntilNextSecond(Now)));
        if (ringing || Current is { Paused: false }) clock.Start();
        changed();
    }

    void Set(Countdown? next)
    {
        Quiet();
        Current = next;
        Follow();
    }

    /// <summary>Stops the sound. The timer still says that the time is up.</summary>
    public void Quiet()
    {
        if (!ringing) return;
        ringing = false;
        clock.Stop();
        Alarm.Stop();
    }

    public void Start(int minutes)
    {
        Minutes = Math.Clamp(minutes, 1, Countdown.MostMinutes);
        Set(Countdown.Start(TimeSpan.FromMinutes(Minutes), Now));
    }

    public void Toggle() { if (Current is { } its && !IsOver) Set(its.Paused ? its.Resume(Now) : its.Pause(Now)); }
    public void AddMinute() { if (Current is { } its) Set(its.Add(TimeSpan.FromMinutes(1), Now)); }
    public void Cancel() => Set(null);

    public void Dispose()
    {
        clock.Stop();
        Quiet();
    }
}
