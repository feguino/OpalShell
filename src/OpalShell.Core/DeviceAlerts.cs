namespace OpalShell.Core;

public enum DeviceEvent { Connected, Disconnected, PluggedIn, OnBattery, LowBattery, SoundOutput }

/// <summary>Something that has just happened to a device.</summary>
/// <param name="Name">Of the device. Empty for the PC's own battery.</param>
/// <param name="Level">Of the battery, 0 to 100.</param>
public readonly record struct DeviceAlert(DeviceEvent Event, string Name = "", int Level = 0);

/// <summary>Finds out what is worth an alert. What is there at first is not news.</summary>
public sealed class DeviceAlerts
{
    /// <summary>The battery is low from here down, and no longer from the second one up, so that it isn't said twice.</summary>
    const int Low = 20, Enough = 25;
    /// <summary>In milliseconds. A device with a poor connection doesn't say the same again within this time.</summary>
    const long Quiet = 60_000;

    readonly Dictionary<(DeviceEvent, string), long> said = [];
    HashSet<string>? devices;
    bool? pluggedIn;
    bool low;
    string? output;

    /// <param name="connected">The names of all devices that are connected now.</param>
    /// <param name="at">The time in milliseconds.</param>
    public IReadOnlyList<DeviceAlert> Devices(IEnumerable<string> connected, long at)
    {
        HashSet<string> now = [.. connected.Select(n => Foreign.Name(n, 100)).Where(n => n != "")], before = devices ?? now;
        devices = now;
        IEnumerable<DeviceAlert> all = [.. now.Except(before).Select(n => new DeviceAlert(DeviceEvent.Connected, n)), .. before.Except(now).Select(n => new DeviceAlert(DeviceEvent.Disconnected, n))];
        List<DeviceAlert> news = all.Where(a => !said.TryGetValue((a.Event, a.Name), out long last) || at - last >= Quiet).ToList();
        foreach (DeviceAlert alert in news) said[(alert.Event, alert.Name)] = at;
        return news;
    }

    public DeviceAlert? Battery(int level, bool pluggedIn)
    {
        bool first = this.pluggedIn == null, switched = !first && this.pluggedIn != pluggedIn, wasLow = low;
        this.pluggedIn = pluggedIn;
        low = !pluggedIn && level <= (wasLow ? Enough - 1 : Low);
        if (first) return null;
        if (low && !wasLow) return new(DeviceEvent.LowBattery, Level: level);
        return switched ? new(pluggedIn ? DeviceEvent.PluggedIn : DeviceEvent.OnBattery, Level: level) : null;
    }

    /// <param name="name">The device that plays the sound now, or null if there is none.</param>
    public DeviceAlert? Sound(string? name)
    {
        string now = Foreign.Name(name, 100);
        string? before = output;
        output = now;
        return before == null || now == "" || now == before ? null : new(DeviceEvent.SoundOutput, now);
    }
}
