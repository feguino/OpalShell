using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using OpalShell.Core;
using Windows.Networking.Connectivity;
using NetworkAdapter = OpalShell.Core.NetworkAdapter;

namespace OpalShell.Platform;

public enum NetworkKind { None, Wired, Wireless, Mobile }

/// <param name="Internet">False if the PC is connected, but not to the internet.</param>
/// <param name="Adapter">What it goes through, or null.</param>
public readonly record struct NetworkState(NetworkKind Kind, string Name, bool Internet, Guid? Adapter);

/// <summary>The connection in use, as Windows already knows it: nothing is sent. Changed is raised on Windows' own threads.</summary>
public sealed class Network : IDisposable
{
    readonly NetworkStatusChangedEventHandler handler;

    public event Action? Changed;

    public Network()
    {
        handler = _ => Changed?.Invoke();
        NetworkInformation.NetworkStatusChanged += handler;
    }

    /// <summary>Slow: call it from a ShellWorker.</summary>
    public static NetworkState Read()
    {
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile() is not { } profile) return default;
            NetworkConnectivityLevel level = profile.GetNetworkConnectivityLevel();
            if (level == NetworkConnectivityLevel.None) return default;
            NetworkKind kind = profile.IsWlanConnectionProfile ? NetworkKind.Wireless : profile.IsWwanConnectionProfile ? NetworkKind.Mobile : NetworkKind.Wired;
            return new(kind, profile.ProfileName, level == NetworkConnectivityLevel.InternetAccess, profile.NetworkAdapter?.NetworkAdapterId);
        }
        catch (COMException) { return default; } // the network is changing; Windows reports again when it has settled
    }

    /// <summary>
    /// The connections of the PC itself, such as its cable and its Wi-Fi. Those made by programs, such as virtual machines, are left out
    /// unless they are the one in use. Slow: call it from a ShellWorker.
    /// </summary>
    public static IReadOnlyList<NetworkAdapter> Adapters()
    {
        Guid used = default;
        try { used = NetworkInformation.GetInternetConnectionProfile()?.NetworkAdapter?.NetworkAdapterId ?? default; }
        catch (COMException) { } // the network is changing
        return NetworkInterface.GetAllNetworkInterfaces().Where(n => Guid.TryParse(n.Id, out Guid id) && (id == used || IsReal(id)))
            .Select(n => new NetworkAdapter(n.Id, Foreign.Name(n.Name, 60), n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, n.OperationalStatus == OperationalStatus.Up ? AddressOf(n) : "", Guid.Parse(n.Id) == used))
            .OrderBy(n => !n.InUse).ThenBy(n => n.Address == "").ThenBy(n => n.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static string AddressOf(NetworkInterface n)
    {
        List<System.Net.IPAddress> all = n.GetIPProperties().UnicastAddresses.Select(a => a.Address).ToList();
        return (all.Find(a => a.AddressFamily == AddressFamily.InterNetwork) ?? all.Find(a => !a.IsIPv6LinkLocal))?.ToString() ?? "";
    }

    /// <summary>Whether it is a part in the PC, or plugged into it, and not a filter that a program has put over one.</summary>
    static bool IsReal(Guid id)
    {
        return Row(id) is { } row && (row[1152] & 3) == 1; // HardwareInterface, FilterInterface
    }

    /// <summary>What has gone through an adapter, or null if it is gone. Quick, and nothing is sent.</summary>
    public static NetworkCount? Count(Guid adapter) => Row(adapter) is { } row
        ? new(adapter, BitConverter.ToUInt64(row, 1208), BitConverter.ToUInt64(row, 1280), Environment.TickCount64) : null; // InOctets, OutOctets

    /// <summary>What Windows knows about an adapter: a MIB_IF_ROW2.</summary>
    static byte[]? Row(Guid id)
    {
        var row = new byte[1352];
        if (ConvertInterfaceGuidToLuid(id, out ulong number) != 0) return null;
        BitConverter.TryWriteBytes(row, number);
        return GetIfEntry2(row) == 0 ? row : null;
    }

    public void Dispose() => NetworkInformation.NetworkStatusChanged -= handler;

    [DllImport("iphlpapi")] static extern int ConvertInterfaceGuidToLuid(in Guid id, out ulong number);
    [DllImport("iphlpapi")] static extern int GetIfEntry2([In, Out] byte[] row);
}
