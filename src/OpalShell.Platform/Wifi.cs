using System.Runtime.InteropServices;
using OpalShell.Core;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace OpalShell.Platform;

/// <param name="Available">The PC has Wi-Fi.</param>
/// <param name="NeedsLocation">Windows shows networks only to programs that may know where the PC is, and this one may not.</param>
public sealed record WifiState(bool Available, bool On, bool NeedsLocation, IReadOnlyList<WifiNetwork> Networks)
{
    public static readonly WifiState None = new(false, false, false, []);
    public bool Same(WifiState other) => (Available, On, NeedsLocation) == (other.Available, other.On, other.NeedsLocation) && Seen(Networks).SequenceEqual(Seen(other.Networks));
    static IEnumerable<WifiNetwork> Seen(IEnumerable<WifiNetwork> all) => all.Select(n => n with { Signal = n.Bars }); // the exact signal always changes
}

/// <summary>
/// Wi-Fi and the networks nearby. Windows says when something changes, on threads of its own; everything else belongs on one
/// ShellWorker. Passwords go straight to Windows and are kept nowhere else.
/// </summary>
public sealed class Wifi : IDisposable
{
    const uint Known = 2, InUse = 1, FromWindows = 8; // of a network, and of a notice
    const int NetworkSize = 628;

    readonly Radio? radio;
    readonly NoticeCallback listener; // Windows keeps only its address
    readonly nint handle;
    readonly Guid adapter;
    IReadOnlyList<WifiNetwork> before = [];
    (string Name, string? Before)? joining; // the profile, and what it was like if there was one
    readonly object joinLock = new();

    public event Action? Changed;
    /// <summary>The network that was asked for is connected, or isn't.</summary>
    public event Action<WifiStep>? Joined;

    public Wifi()
    {
        listener = Told;
        radio = Wait(Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.WiFi);
        if (radio != null) radio.StateChanged += Turned;
        if (WlanOpenHandle(2, 0, out _, out handle) != 0) { handle = 0; return; } // the service is off, as on servers
        if (WlanEnumInterfaces(handle, 0, out nint list) == 0)
        {
            if (Marshal.ReadInt32(list) > 0) adapter = Marshal.PtrToStructure<Guid>(list + 8);
            WlanFreeMemory(list);
        }
        WlanRegisterNotification(handle, FromWindows, true, listener, 0, 0, 0);
    }

    void Turned(Radio sender, object args) => Changed?.Invoke();

    public WifiState Read()
    {
        if (handle == 0 || adapter == default) return WifiState.None;
        bool on = radio?.State != RadioState.Off && radio?.State != RadioState.Disabled;
        if (!on) { before = []; return new(true, false, false, []); }
        int error = WlanGetAvailableNetworkList(handle, adapter, 0, 0, out nint list);
        if (error != 0) return new(true, true, error == 5, []); // 5: access denied
        try
        {
            var found = new List<WifiNetwork>();
            for (int i = 0, count = Marshal.ReadInt32(list); i < count; i++) found.Add(Network(list + 8 + i * NetworkSize));
            return new(true, true, false, before = WifiNetwork.Join(found, before));
        }
        finally { WlanFreeMemory(list); }
    }

    static WifiNetwork Network(nint at)
    {
        var name = new byte[Math.Clamp(Marshal.ReadInt32(at + 512), 0, 32)];
        Marshal.Copy(at + 516, name, 0, name.Length);
        uint about = (uint)Marshal.ReadInt32(at + 620);
        return new(Convert.ToHexString(name), Marshal.ReadInt32(at + 604), Marshal.ReadInt32(at + 612), Marshal.ReadInt32(at + 616), (about & Known) != 0 ? Marshal.PtrToStringUni(at) ?? "" : "", (about & InUse) != 0);
    }

    /// <summary>Asks Windows to look around again. Changed follows after a few seconds.</summary>
    public void Look() { if (adapter != default) WlanScan(handle, adapter, 0, 0, 0); }

    /// <returns>False if Windows refuses.</returns>
    public bool Turn(bool on) => radio != null && Wait(Radio.RequestAccessAsync()) == RadioAccessStatus.Allowed && Wait(radio.SetStateAsync(on ? RadioState.On : RadioState.Off)) == RadioAccessStatus.Allowed;

    /// <param name="password">Null to use what Windows has saved.</param>
    /// <returns>False if Windows refuses at once. Otherwise Joined follows.</returns>
    public bool Connect(WifiNetwork network, string? password)
    {
        End(false); // an earlier one
        string name = network.Known ? network.Profile : network.Name;
        string? was = network.Known ? Profile(name) : null;
        if (network.Known && password != null && was == null) return false; // it couldn't be put back
        if ((!network.Known || password != null) && !Save(network.NewProfile(password ?? ""), network.Known)) return false; // also if another network is saved with this name
        lock (joinLock) joining = (name, network.Known ? password == null ? "" : was : null);
        nint text = Marshal.StringToHGlobalUni(name);
        try
        {
            if (WlanConnect(handle, adapter, new Connection { Profile = text, Kind = 1 }, 0) == 0) return true; // 1: not from PC to PC
            End(false);
            return false;
        }
        finally { Marshal.FreeHGlobal(text); }
    }

    /// <summary>For everybody on this PC, as Windows does, or only for this user if that isn't allowed.</summary>
    bool Save(string profile, bool replace) => WlanSetProfile(handle, adapter, 0, profile, 0, replace, 0, out _) is var error && (error == 0 || error == 5 && WlanSetProfile(handle, adapter, 2, profile, 0, replace, 0, out _) == 0);

    /// <summary>What Windows has saved. The password in it is encrypted, and only Windows can read it.</summary>
    string? Profile(string name)
    {
        uint flags = 0;
        if (WlanGetProfile(handle, adapter, name, 0, out nint text, ref flags, 0) != 0) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { WlanFreeMemory(text); }
    }

    public void Disconnect() => WlanDisconnect(handle, adapter, 0);

    /// <summary>It takes too long.</summary>
    public void GiveUp() { if (End(false)) Joined?.Invoke(WifiStep.Failed); }

    /// <summary>
    /// If it didn't work, what Windows has saved is as it was before: Windows would try a wrong password again and again, and the
    /// old one may still be right.
    /// </summary>
    bool End(bool connected)
    {
        (string Name, string? Before) was;
        lock (joinLock)
        {
            if (joining is not { } now) return false;
            (was, joining) = (now, null);
        }
        if (connected || was.Before == "") return true; // nothing was changed
        if (was.Before == null) WlanDeleteProfile(handle, adapter, was.Name, 0); else Save(was.Before, true);
        return true;
    }

    void Told(in Notice notice, nint context)
    {
        if (notice.Adapter != adapter) return;
        if (notice.Code is 10 or 11 && notice.Size >= 564 && joining is { } wanted && Marshal.PtrToStringUni(notice.Data + 4) == wanted.Name) // connected, or tried in vain
        {
            int reason = Marshal.ReadInt32(notice.Data + 560);
            WifiStep step = reason == 0 && notice.Code == 10 ? WifiStep.None : reason >> 16 == 4 ? WifiStep.WrongPassword : WifiStep.Failed; // 4: something about the protection
            // Windows waits for this method, and must not be asked for anything meanwhile.
            ThreadPool.QueueUserWorkItem(_ => { if (End(step == WifiStep.None)) Joined?.Invoke(step); Changed?.Invoke(); });
        }
        else if (notice.Code is 7 or 8 or 10 or 21) Changed?.Invoke(); // it has looked around, or failed to; connected; disconnected
    }

    static T Wait<T>(IAsyncOperation<T> operation) => Task.Run(() => operation.AsTask()).GetAwaiter().GetResult();

    public void Dispose()
    {
        if (radio != null) radio.StateChanged -= Turned;
        if (handle == 0) return;
        WlanRegisterNotification(handle, 0, true, null, 0, 0, 0);
        WlanCloseHandle(handle, 0);
        GC.KeepAlive(listener);
    }

    [StructLayout(LayoutKind.Sequential)] struct Notice { public uint Source, Code; public Guid Adapter; public int Size; public nint Data; }
    [StructLayout(LayoutKind.Sequential)] struct Connection { public int Mode; public nint Profile, Ssid, Stations; public int Kind; public uint Flags; }
    delegate void NoticeCallback(in Notice notice, nint context);

    [DllImport("wlanapi")] static extern int WlanOpenHandle(uint version, nint reserved, out uint used, out nint handle);
    [DllImport("wlanapi")] static extern int WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi")] static extern void WlanFreeMemory(nint memory);
    [DllImport("wlanapi")] static extern int WlanEnumInterfaces(nint handle, nint reserved, out nint list);
    [DllImport("wlanapi")] static extern int WlanRegisterNotification(nint handle, uint source, bool once, NoticeCallback? callback, nint context, nint reserved, nint before);
    [DllImport("wlanapi")] static extern int WlanGetAvailableNetworkList(nint handle, in Guid adapter, uint flags, nint reserved, out nint list);
    [DllImport("wlanapi")] static extern int WlanScan(nint handle, in Guid adapter, nint ssid, nint data, nint reserved);
    [DllImport("wlanapi")] static extern int WlanConnect(nint handle, in Guid adapter, in Connection how, nint reserved);
    [DllImport("wlanapi")] static extern int WlanDisconnect(nint handle, in Guid adapter, nint reserved);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(nint handle, in Guid adapter, uint flags, string profile, nint security, bool replace, nint reserved, out uint reason);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(nint handle, in Guid adapter, string name, nint reserved, out nint profile, ref uint flags, nint access);
    [DllImport("wlanapi", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(nint handle, in Guid adapter, string name, nint reserved);
}
