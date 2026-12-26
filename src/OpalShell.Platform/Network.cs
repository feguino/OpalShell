using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;

namespace OpalShell.Platform;

public enum NetworkKind { None, Wired, Wireless, Mobile }

/// <param name="Internet">False if the PC is connected, but not to the internet.</param>
public readonly record struct NetworkState(NetworkKind Kind, string Name, bool Internet);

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
            return new(kind, profile.ProfileName, level == NetworkConnectivityLevel.InternetAccess);
        }
        catch (COMException) { return default; } // the network is changing; Windows reports again when it has settled
    }

    public void Dispose() => NetworkInformation.NetworkStatusChanged -= handler;
}
