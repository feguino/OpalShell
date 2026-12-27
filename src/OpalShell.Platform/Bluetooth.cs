using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace OpalShell.Platform;

/// <param name="Available">The PC has Bluetooth.</param>
public readonly record struct BluetoothState(bool Available, bool On);

/// <summary>
/// Bluetooth and the devices connected through it. Windows says when either changes, on threads of its own. Everything but the
/// events is slow: call it from a ShellWorker.
/// </summary>
public sealed class Bluetooth : IDisposable
{
    readonly Radio? radio;
    readonly List<DeviceWatcher> watchers = [];

    /// <summary>It was turned on or off.</summary>
    public event Action? Changed;
    /// <summary>A device was connected or has gone. Only after Watch.</summary>
    public event Action? DevicesChanged;

    public Bluetooth()
    {
        radio = Wait(Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
        if (radio != null) radio.StateChanged += Told;
    }

    void Told(Radio sender, object args) => Changed?.Invoke();

    public BluetoothState Read() => new(radio != null, radio?.State == RadioState.On);

    /// <returns>False if Windows refuses, for example in flight mode.</returns>
    public bool Set(bool on) => radio != null && Wait(Radio.RequestAccessAsync()) == RadioAccessStatus.Allowed && Wait(radio.SetStateAsync(on ? RadioState.On : RadioState.Off)) == RadioAccessStatus.Allowed;

    static string[] Connected => [BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected)];

    /// <summary>The names of the connected devices.</summary>
    public static IReadOnlyList<string> Devices() =>
        Connected.SelectMany(s => Wait(DeviceInformation.FindAllAsync(s))).Select(d => d.Name.Trim()).Where(n => n != "").Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Starts or stops DevicesChanged.</summary>
    public void Watch(bool on)
    {
        foreach (DeviceWatcher old in watchers) if (old.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) old.Stop();
        watchers.Clear();
        if (!on || radio == null) return;
        foreach (string which in Connected)
        {
            DeviceWatcher watcher = DeviceInformation.CreateWatcher(which);
            watcher.Added += (_, _) => DevicesChanged?.Invoke();
            watcher.Removed += (_, _) => DevicesChanged?.Invoke();
            watcher.Updated += (_, _) => { }; // Windows wants all three
            watcher.Start();
            watchers.Add(watcher);
        }
    }

    static T Wait<T>(IAsyncOperation<T> operation) => Task.Run(() => operation.AsTask()).GetAwaiter().GetResult();

    public void Dispose()
    {
        Watch(false);
        if (radio != null) radio.StateChanged -= Told;
    }
}
