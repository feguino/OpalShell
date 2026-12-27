using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>Whether Bluetooth is on, and which devices are connected while someone wants to know. Windows is slow with both, so this has a thread of its own.</summary>
sealed class BluetoothStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly Action changed;
    Bluetooth? radio; // belongs to the worker
    bool watching, disposed;
    volatile bool pending;

    public BluetoothState State { get; private set; }
    /// <summary>Null until they have been read.</summary>
    public IReadOnlyList<string>? Devices { get; private set; }

    /// <param name="changed">Called when there is something new to show.</param>
    public BluetoothStatus(Action changed)
    {
        this.changed = changed;
        worker.Run(() =>
        {
            radio = new Bluetooth();
            radio.Changed += () => worker.Run(Read);
            radio.DevicesChanged += () =>
            {
                if (pending) return; // several come at once
                pending = true;
                worker.Run(() => { Thread.Sleep(150); pending = false; ReadDevices(); });
            };
            Read();
        });
    }

    void Read()
    {
        BluetoothState now = radio!.Read();
        Tell(() => State = now);
    }

    void ReadDevices()
    {
        IReadOnlyList<string> now = Bluetooth.Devices();
        Tell(() => { if (watching) Devices = now; });
    }

    void Tell(Action take) => queue.TryEnqueue(() => Log.Guard(() =>
    {
        if (disposed) return;
        take();
        changed();
    }));

    /// <summary>Follows the connected devices, or no longer.</summary>
    public void Watch(bool on)
    {
        if (disposed || watching == on) return;
        watching = on;
        Devices = null;
        worker.Run(() =>
        {
            radio?.Watch(on);
            if (on) ReadDevices();
        });
    }

    public void Turn(bool on) => worker.Run(() =>
    {
        if (radio?.Set(on) == false) Log.Write("Windows didn't let Bluetooth be turned on or off");
        Read();
    });

    public void Dispose()
    {
        disposed = true;
        worker.Run(() => radio?.Dispose());
        worker.Dispose();
    }
}
