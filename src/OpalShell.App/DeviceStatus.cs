using System.Runtime.InteropServices;
using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>Says for a moment what has happened to a device, one at a time. It listens on a thread of its own.</summary>
sealed class DeviceStatus : IDisposable
{
    const int Most = 3; // still to be shown: turning off Bluetooth ends every connection at once
    static readonly TimeSpan moment = TimeSpan.FromSeconds(4), more = TimeSpan.FromSeconds(2);

    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly DispatcherQueueTimer gone;
    readonly DeviceAlerts alerts = new(); // Battery on the main thread, the rest on the worker: they share nothing
    readonly Queue<DeviceAlert> waiting = [];
    readonly Action changed;
    Bluetooth? bluetooth; // these two belong to the worker
    SoundOutput? output;
    volatile bool devicesPending, outputPending, disposed;

    /// <summary>Null while there is nothing new.</summary>
    public DeviceAlert? Current { get; private set; }

    /// <param name="inUse">Whether the user is just looking at it, so that it has to stay.</param>
    /// <param name="changed">Called when there is something new to show.</param>
    public DeviceStatus(Func<bool> inUse, Action changed)
    {
        this.changed = changed;
        gone = queue.CreateTimer();
        gone.IsRepeating = false;
        gone.Tick += (_, _) => Log.Guard(() =>
        {
            if (disposed) return;
            if (inUse()) { gone.Interval = more; gone.Start(); }
            else Next();
        });
        worker.Run(() => Try(() =>
        {
            ReadOutput(); // before the event, as only a change is news
            output = new SoundOutput();
            output.Changed += () =>
            {
                if (outputPending) return;
                outputPending = true;
                worker.Run(() => { Thread.Sleep(100); outputPending = false; Try(ReadOutput); });
            };
        }));
        worker.Run(() => Try(() =>
        {
            bluetooth = new Bluetooth();
            if (!bluetooth.Read().Available) return;
            ReadDevices();
            bluetooth.DevicesChanged += () =>
            {
                if (devicesPending) return; // several come at once
                devicesPending = true;
                worker.Run(() => { Thread.Sleep(500); devicesPending = false; Try(ReadDevices); });
            };
            bluetooth.Watch(true);
        }));
    }

    static void Try(Action what)
    {
        try { what(); }
        catch (Exception ex) when (ex is COMException or TimeoutException) { Log.Write($"device alerts: {ex.Message}"); }
    }

    void ReadDevices() { if (!disposed) Tell(alerts.Devices(Bluetooth.Devices(), Environment.TickCount64)); }
    void ReadOutput() { if (!disposed && alerts.Sound(SoundOutput.Name()) is { } alert) Tell([alert]); }

    void Tell(IReadOnlyList<DeviceAlert> news)
    {
        if (news.Count > 0) queue.TryEnqueue(() => Log.Guard(() => { foreach (DeviceAlert alert in news) Show(alert); }));
    }

    /// <param name="now">Null if the PC has no battery.</param>
    public void Power(BatteryState? now)
    {
        if (now is { } b && alerts.Battery(b.Level, b.PluggedIn) is { } alert) Show(alert);
    }

    void Show(DeviceAlert alert)
    {
        if (disposed || waiting.Count == Most) return;
        waiting.Enqueue(alert);
        if (Current == null) Next();
    }

    /// <summary>The user is done with this one.</summary>
    public void Next()
    {
        gone.Stop();
        Current = waiting.TryDequeue(out DeviceAlert alert) ? alert : null;
        if (Current != null) { gone.Interval = moment; gone.Start(); }
        changed();
    }

    public void Dispose()
    {
        disposed = true;
        gone.Stop();
        worker.Run(() => { bluetooth?.Dispose(); output?.Dispose(); });
        worker.Dispose();
    }
}
