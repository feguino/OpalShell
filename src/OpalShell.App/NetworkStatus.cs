using OpalShell.Core;
using OpalShell.Platform;
using Windows.System;

namespace OpalShell.App;

/// <summary>
/// The connections of the PC and the Wi-Fi networks nearby, read on a thread of its own. It is made for one panel and ends with it,
/// except that it first waits for a network that the user has just asked for.
/// </summary>
sealed class NetworkStatus : IDisposable
{
    readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    readonly ShellWorker worker = new(Log.Error);
    readonly DispatcherQueueTimer look, late;
    readonly Hotspot hotspot = new(); // these three belong to the worker
    Network? network;
    Wifi? wifi;
    bool disposed;
    volatile bool pending;

    /// <summary>There is something new to show.</summary>
    public event Action? Changed;

    /// <summary>False until everything has been read once.</summary>
    public bool Loaded { get; private set; }
    public IReadOnlyList<NetworkAdapter> Adapters { get; private set; } = [];
    public WifiState Wifi { get; private set; } = WifiState.None;
    /// <summary>Windows didn't let Wi-Fi be turned on or off.</summary>
    public bool Refused { get; private set; }
    public HotspotState Hotspot { get; private set; }
    /// <summary>The user has just turned the hotspot on or off, and Windows is still busy with it.</summary>
    public bool Turning { get; private set; }
    /// <summary>What came of turning the hotspot on or off last.</summary>
    public HotspotResult Turned { get; private set; }
    /// <summary>Networks nearby may still come.</summary>
    public bool Looking { get; private set; } = true;
    /// <summary>The network that the user has asked for, and how far that is. None is connected, and null that nothing was asked.</summary>
    public (string Ssid, WifiStep Step)? Joining { get; private set; }

    public NetworkStatus()
    {
        look = queue.CreateTimer();
        look.Interval = TimeSpan.FromSeconds(15);
        look.Tick += (_, _) => Log.Guard(() =>
        {
            worker.Run(() => wifi?.Look());
            ReadSoon(); // Windows doesn't say when the hotspot changes
            if (!Looking) return;
            Looking = false;
            Changed?.Invoke();
        });
        look.Start();
        late = queue.CreateTimer();
        (late.Interval, late.IsRepeating) = (TimeSpan.FromSeconds(45), false);
        late.Tick += (_, _) => worker.Run(() => wifi?.GiveUp());
        worker.Run(() =>
        {
            try
            {
                network = new Network();
                network.Changed += ReadSoon;
                wifi = new Wifi();
                wifi.Changed += ReadSoon;
                wifi.Joined += Finish;
            }
            finally { Read(); } // what works is shown
            wifi.Look();
        });
    }

    void ReadSoon()
    {
        if (pending) return; // several come at once
        pending = true;
        worker.Run(() => { Thread.Sleep(100); pending = false; Read(); });
    }

    void Read(bool refused = false)
    {
        IReadOnlyList<NetworkAdapter> adapters = Network.Adapters();
        WifiState now = wifi?.Read() ?? WifiState.None;
        HotspotState shared = hotspot.Read();
        queue.TryEnqueue(() => Log.Guard(() =>
        {
            if (disposed || Loaded && refused == Refused && shared == Hotspot && now.Same(Wifi) && adapters.SequenceEqual(Adapters)) return;
            (Loaded, Refused, Hotspot, Wifi, Adapters) = (true, refused, shared, now, adapters);
            Changed?.Invoke();
        }));
    }

    public void Turn(bool on) => worker.Run(() =>
    {
        bool refused = wifi?.Turn(on) == false;
        if (refused) Log.Write("Windows didn't let Wi-Fi be turned on or off");
        Read(refused);
    });

    public void TurnHotspot(bool on)
    {
        if (Turning) return;
        (Turning, Turned) = (true, HotspotResult.Done);
        Changed?.Invoke();
        worker.Run(() => hotspot.Turn(on, (result, words) =>
        {
            if (result != HotspotResult.Done) Log.Write($"The hotspot couldn't be turned {(on ? "on" : "off")}: {words}");
            worker.Run(() =>
            {
                Read(); // first, so that the switch doesn't go back for a moment
                queue.TryEnqueue(() => Log.Guard(() =>
                {
                    if (disposed) return;
                    (Turning, Turned) = (false, result);
                    Changed?.Invoke();
                }));
            });
        }));
    }

    // ---------- connecting ----------

    /// <param name="password">Null to use what Windows has saved. It goes to Windows, and is kept nowhere else.</param>
    public void Connect(WifiNetwork to, string? password)
    {
        Joining = (to.Ssid, WifiStep.Connecting);
        late.Stop();
        late.Start();
        worker.Run(() =>
        {
            bool started = false;
            try { started = wifi?.Connect(to, password) == true; }
            finally { if (!started) Finish(WifiStep.Failed); } // whatever Windows says, the user has to know that it is over
        });
        Changed?.Invoke();
    }

    void Finish(WifiStep step) => queue.TryEnqueue(() => Log.Guard(() =>
    {
        if (Joining is not { Step: WifiStep.Connecting } now) return;
        late.Stop();
        Joining = now with { Step = step };
        if (disposed) End(); else Changed?.Invoke();
    }));

    /// <summary>What came of an earlier try is no longer of interest.</summary>
    public void Forget() { if (Joining is not { Step: WifiStep.Connecting }) Joining = null; }

    public void Disconnect() => worker.Run(() => wifi?.Disconnect());

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        look.Stop();
        if (Joining is not { Step: WifiStep.Connecting }) End();
    }

    void End()
    {
        worker.Run(() => { network?.Dispose(); wifi?.Dispose(); });
        worker.Dispose();
    }
}
