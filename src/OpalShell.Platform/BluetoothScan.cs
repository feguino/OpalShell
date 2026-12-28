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

/// <summary>Pairs one device with this PC, and asks the user what the device wants to know. Steps come on Windows' own threads.</summary>
public sealed class BluetoothPairing : IDisposable
{
    const DevicePairingKinds Known = DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch;

    readonly Action<PairStep> tell;
    readonly object answering = new();
    IAsyncOperation<DevicePairingResult>? work;
    (DevicePairingRequestedEventArgs Request, Deferral Until)? question;
    volatile bool stopped;

    /// <param name="scan">Where the device was found.</param>
    public BluetoothPairing(BluetoothScan scan, string id, Action<PairStep> tell)
    {
        this.tell = tell;
        if (scan.Find(id) is not { } device) { Tell(new(PairStage.Failed)); return; } // it has gone meanwhile
        DeviceInformationCustomPairing pairing = device.Pairing.Custom;
        pairing.PairingRequested += Asked;
        Tell(new(PairStage.Working));
        work = pairing.PairAsync(Known);
        work.Completed = (done, status) =>
        {
            pairing.PairingRequested -= Asked;
            Tell(new(status == AsyncStatus.Completed ? Stage(done.GetResults().Status) : PairStage.Failed));
        };
    }

    void Tell(PairStep step) { if (!stopped) tell(step); }

    void Asked(DeviceInformationCustomPairing sender, DevicePairingRequestedEventArgs request)
    {
        switch (request.PairingKind)
        {
            case DevicePairingKinds.ConfirmPinMatch:
                lock (answering)
                {
                    if (stopped) return;
                    question = (request, request.GetDeferral());
                }
                Tell(new(PairStage.Compare, request.Pin));
                break;
            case DevicePairingKinds.DisplayPin:
                Tell(new(PairStage.Type, request.Pin));
                request.Accept();
                break;
            default: request.Accept(); break; // the user has already asked for it
        }
    }

    /// <summary>Whether the device shows the same code.</summary>
    public void Answer(bool same)
    {
        lock (answering)
        {
            if (question is not { } asked) return;
            question = null;
            if (same) asked.Request.Accept();
            asked.Until.Complete(); // without Accept, Windows takes it as a no
        }
        if (same) Tell(new(PairStage.Working));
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
        stopped = true;
        Answer(false);
        if (work?.Status == AsyncStatus.Started) work.Cancel();
    }
}
