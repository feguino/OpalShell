using OpalShell.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Foundation;

namespace OpalShell.Platform;

/// <summary>
/// The paired devices and those nearby. Looking for the ones nearby takes power and uses the radio, so this should exist only while
/// someone is looking at the list. Changed is raised on Windows' own threads.
/// </summary>
public sealed class BluetoothScan : IDisposable
{
    const string Aep = "System.Devices.Aep.", Class = Aep + "Bluetooth.Cod.", Look = Aep + "Bluetooth.Le.Appearance.";
    static readonly string[] wanted = [Aep + "DeviceAddress", Aep + "IsConnected", Aep + "IsPresent", Class + "Major", Class + "Minor", Look + "Category", Look + "Subcategory"];

    readonly List<DeviceWatcher> watchers = [];
    readonly List<(DeviceWatcher From, DeviceInformation Device)> found = []; // also the lock for what follows
    int looking = 2; // the watchers for devices nearby that haven't been through everything once
    volatile bool stopped;

    public event Action? Changed;

    public BluetoothScan(Action changed)
    {
        Changed += changed;
        foreach (bool paired in (bool[])[true, false])
            foreach (string which in (string[])[BluetoothDevice.GetDeviceSelectorFromPairingState(paired), BluetoothLEDevice.GetDeviceSelectorFromPairingState(paired)])
                Follow(DeviceInformation.CreateWatcher(which, wanted, DeviceInformationKind.AssociationEndpoint), paired);
    }

    void Follow(DeviceWatcher watcher, bool paired)
    {
        watchers.Add(watcher);
        watcher.Added += (_, device) => Tell(() => found.Add((watcher, device)));
        watcher.Updated += (_, news) => Tell(() => Find(watcher, news.Id)?.Update(news));
        watcher.Removed += (_, news) => Tell(() => found.RemoveAll(f => f.From == watcher && f.Device.Id == news.Id));
        if (!paired) watcher.EnumerationCompleted += (_, _) => Tell(() => looking--);
        watcher.Start();
    }

    void Tell(Action take)
    {
        if (stopped) return;
        lock (found) take();
        Changed?.Invoke();
    }

    DeviceInformation? Find(DeviceWatcher watcher, string id) => found.Find(f => f.From == watcher && f.Device.Id == id).Device;

    /// <param name="Looking">More devices nearby may still come.</param>
    public (IReadOnlyList<BluetoothEntry> Devices, bool Looking) Read()
    {
        lock (found) return (BluetoothEntry.Join(found.Select(f => f.Device).Where(d => d.Pairing.IsPaired || d.Pairing.CanPair && Value(d, Aep + "IsPresent") is not false).Select(Entry)), looking > 0);
    }

    internal bool IsPaired(string id) { lock (found) return found.Exists(f => f.Device.Id == id && f.Device.Pairing.IsPaired); }

    internal DeviceInformation? Find(string id) { lock (found) return found.Find(f => f.Device.Id == id).Device; }

    static BluetoothEntry Entry(DeviceInformation d) => new(d.Id, Value(d, Aep + "DeviceAddress") as string ?? "", Foreign.Name(d.Name, 60),
        new BluetoothClues(Number(d, Class + "Major"), Number(d, Class + "Minor"), Number(d, Look + "Category"), Number(d, Look + "Subcategory")).Kind,
        d.Id.StartsWith("BluetoothLE", StringComparison.Ordinal), d.Pairing.IsPaired, Value(d, Aep + "IsConnected") is true);

    static object? Value(DeviceInformation d, string name) => d.Properties.TryGetValue(name, out object? value) ? value : null;
    static int Number(DeviceInformation d, string name) => Value(d, name) is IConvertible value and not string ? Convert.ToInt32(value) : -1;

    public void Dispose()
    {
        stopped = true;
        foreach (DeviceWatcher watcher in watchers) if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
    }
}

/// <summary>
/// Pairs one device with this PC, and asks the user what the device wants to know. Steps come on Windows' own threads. After a
/// code has been compared, Windows may never say how it ended. So this also watches whether the device is paired, and stops waiting.
/// </summary>
public sealed class BluetoothPairing : IDisposable
{
    const DevicePairingKinds Known = DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch;
    static readonly TimeSpan patience = TimeSpan.FromSeconds(40), quick = TimeSpan.FromSeconds(5); // for each step; Windows itself gives a code 30 seconds

    readonly BluetoothScan scan;
    readonly string id;
    readonly Action<PairStep> tell;
    readonly Action<string> log;
    readonly object answering = new();
    readonly Timer late;
    IAsyncOperation<DevicePairingResult>? work;
    (DevicePairingRequestedEventArgs Request, Deferral Until)? question;
    volatile bool asked;
    int waits; // for an earlier try to end
    int over; // 1 once it is known how it ended, or nobody wants to know any more

    /// <param name="scan">Where the device was found.</param>
    /// <param name="log">Hears what Windows asks and answers, without names or codes.</param>
    public BluetoothPairing(BluetoothScan scan, string id, Action<PairStep> tell, Action<string> log)
    {
        (this.scan, this.id, this.tell, this.log) = (scan, id, tell, log);
        late = new(_ => GiveUp());
        scan.Changed += Look;
        Tell(new(PairStage.Working));
        try { Start(); }
        catch
        {
            Dispose();
            throw;
        }
    }

    void Start()
    {
        if (Fresh() is not { } device) { End(PairStage.Failed); return; } // it has gone meanwhile
        DeviceInformationCustomPairing pairing = device.Pairing.Custom;
        pairing.PairingRequested += Asked;
        work = pairing.PairAsync(Known);
        work.Completed = (done, status) =>
        {
            pairing.PairingRequested -= Asked;
            DevicePairingResultStatus? result = status == AsyncStatus.Completed ? done.GetResults().Status : null;
            log($"pairing: {result?.ToString() ?? status.ToString()}");
            if (result == DevicePairingResultStatus.OperationAlreadyInProgress && over == 0 && ++waits <= 15) _ = StartLater();
            else End(result is { } its ? Stage(its) : PairStage.Failed);
        };
    }

    /// <summary>Windows needs about five seconds to end an earlier try, and refuses another one until then.</summary>
    async Task StartLater()
    {
        await Task.Delay(1000);
        if (over != 0) return;
        try { Start(); }
        catch (Exception ex)
        {
            log($"pairing: {ex.GetType().Name}");
            End(PairStage.Failed);
        }
    }

    /// <summary>What Windows knows of the device now. The one from the list can't be used again after a pairing that never ended.</summary>
    DeviceInformation? Fresh()
    {
        try { return Task.Run(() => DeviceInformation.CreateFromIdAsync(id, null, DeviceInformationKind.AssociationEndpoint).AsTask()).WaitAsync(quick).GetAwaiter().GetResult(); }
        catch (Exception ex)
        {
            log($"pairing: the device can't be read again: {ex.GetType().Name}");
            return scan.Find(id);
        }
    }

    void Tell(PairStep step)
    {
        if (over != 0) return;
        try { late.Change(patience, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { return; } // it has just ended
        tell(step);
    }

    /// <summary>Only the first of several ends counts.</summary>
    void End(PairStage stage)
    {
        if (Interlocked.Exchange(ref over, 1) != 0) return;
        Leave();
        tell(new(stage));
    }

    void Leave()
    {
        scan.Changed -= Look;
        late.Dispose();
    }

    void Look()
    {
        if (over != 0 || !scan.IsPaired(id)) return;
        log("pairing: the device is paired now");
        End(PairStage.Done);
    }

    void GiveUp()
    {
        if (over != 0) return;
        log("pairing: Windows doesn't say how it ended");
        End(asked ? PairStage.WrongCode : PairStage.Failed);
        Refuse();
    }

    void Asked(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs request)
    {
        if (over != 0) return; // without Accept, it is a no
        log($"pairing: Windows asks for {request.PairingKind}");
        switch (request.PairingKind)
        {
            case DevicePairingKinds.ConfirmPinMatch:
                lock (answering)
                {
                    if (over != 0) return;
                    question = (request, request.GetDeferral());
                }
                asked = true;
                Tell(new(PairStage.Compare, request.Pin));
                break;
            case DevicePairingKinds.DisplayPin:
                asked = true;
                Tell(new(PairStage.Type, request.Pin));
                request.Accept();
                break;
            default: request.Accept(); break; // the user has already asked for it
        }
    }

    /// <summary>Whether the device shows the same code.</summary>
    public void Answer(bool same)
    {
        if (over != 0) return;
        log($"pairing: the user says that the codes are {(same ? "the same" : "different")}");
        if (same) Tell(new(PairStage.Working)); // first, as the end can come at once
        else End(PairStage.WrongCode);
        if (same) Reply(true); else Refuse();
    }

    void Reply(bool same)
    {
        lock (answering)
        {
            if (question is not { } its) return;
            question = null;
            if (same) its.Request.Accept();
            its.Until.Complete(); // without Accept, Windows takes it as a no
        }
    }

    void Refuse()
    {
        try
        {
            Reply(false);
            if (work?.Status == AsyncStatus.Started) work.Cancel();
        }
        catch (Exception ex) { log($"pairing: couldn't be stopped: {ex.GetType().Name}"); }
    }

    static PairStage Stage(DevicePairingResultStatus status) => status switch
    {
        DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired => PairStage.Done,
        DevicePairingResultStatus.AuthenticationFailure or DevicePairingResultStatus.AuthenticationTimeout or DevicePairingResultStatus.RejectedByHandler => PairStage.WrongCode,
        DevicePairingResultStatus.RequiredHandlerNotRegistered or DevicePairingResultStatus.AccessDenied or DevicePairingResultStatus.AuthenticationNotAllowed or DevicePairingResultStatus.NoSupportedProfiles => PairStage.Elsewhere,
        _ => PairStage.Failed,
    };

    /// <summary>Stops it, if it isn't done yet.</summary>
    public void Dispose()
    {
        bool running = Interlocked.Exchange(ref over, 1) == 0;
        Leave();
        if (running) Refuse(); // a device that is paired already stays so
    }
}
