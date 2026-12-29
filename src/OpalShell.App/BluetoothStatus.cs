using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>Bluetooth, and its devices while its panel is open, read on a thread of its own.</summary>
sealed class BluetoothStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly Action changed;
    Bluetooth? radio; // these three belong to the worker
    BluetoothScan? scan;
    BluetoothPairing? pairing;
    bool watching, disposed;
    int attempt; // to pair. What still comes from an earlier one is ignored
    volatile bool pending;

    public BluetoothState State { get; private set; }
    /// <summary>Windows didn't let it be turned on or off.</summary>
    public bool Refused { get; private set; }
    /// <summary>Paired or nearby. None unless Watch is on.</summary>
    public IReadOnlyList<BluetoothEntry> Devices { get; private set; } = [];
    /// <summary>More devices nearby may still come.</summary>
    public bool Looking { get; private set; }
    /// <summary>How far the pairing is, or null if there is none.</summary>
    public PairStep? Pairing { get; private set; }

    /// <param name="changed">Called when there is something new to show.</param>
    public BluetoothStatus(Action changed)
    {
        this.changed = changed;
        worker.Run(() =>
        {
            radio = new Bluetooth();
            radio.Changed += () => worker.Run(() => Read());
            Read();
        });
    }

    void Read(bool refused = false)
    {
        BluetoothState now = radio!.Read();
        Tell(() =>
        {
            bool turned = now != State;
            (State, Refused) = (now, refused);
            if (turned && watching) Follow();
        });
    }

    void ReadDevices()
    {
        if (scan == null) return;
        var (devices, looking) = scan.Read();
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed || !watching || !State.On || looking == Looking && devices.SequenceEqual(Devices)) return;
            (Devices, Looking) = (devices, looking);
            changed();
        }));
    }

    void Tell(Action take) => queue.TryEnqueue(() => Log.Guard(() =>
    {
        if (disposed) return;
        take();
        changed();
    }));

    /// <summary>Follows the paired devices and looks for others, or no longer.</summary>
    public void Watch(bool on)
    {
        if (disposed || watching == on) return;
        (watching, Refused) = (on, false);
        Follow();
    }

    void Follow()
    {
        StopPairing();
        bool on = watching && State.On;
        (Devices, Looking) = ([], on);
        worker.Run(() =>
        {
            scan?.Dispose();
            scan = !on ? null : new BluetoothScan(() =>
            {
                if (pending) return; // several come at once
                pending = true;
                worker.Run(() => { Thread.Sleep(100); pending = false; ReadDevices(); });
            });
        });
    }

    public void Turn(bool on) => worker.Run(() =>
    {
        bool refused = radio?.Set(on) == false;
        if (refused) Log.Write("Windows didn't let Bluetooth be turned on or off");
        Read(refused);
    });

    // ---------- pairing ----------

    public void Pair(string id)
    {
        int mine = ++attempt;
        worker.Run(() =>
        {
            pairing?.Dispose();
            pairing = null;
            void Show(PairStep step) => Tell(() => { if (mine == attempt) Pairing = step; });
            try { if (scan != null) pairing = new BluetoothPairing(scan, id, Show, Log.Write); }
            catch (Exception ex) // whatever Windows says, the user has to know that it is over
            {
                Log.Error(ex);
                Show(new(PairStage.Failed));
            }
        });
    }

    /// <summary>Whether the device shows the same code.</summary>
    public void Answer(bool same) => worker.Run(() => pairing?.Answer(same));

    public void StopPairing()
    {
        attempt++;
        Pairing = null;
        worker.Run(() => { pairing?.Dispose(); pairing = null; });
    }

    public void Dispose()
    {
        disposed = true;
        worker.Run(() => { pairing?.Dispose(); scan?.Dispose(); radio?.Dispose(); });
        worker.Dispose();
    }
}
