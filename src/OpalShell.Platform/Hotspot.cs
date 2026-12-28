using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace OpalShell.Platform;

public enum HotspotUse
{
    /// <summary>This PC can't be one.</summary>
    None,
    Ready,
    /// <summary>There is no internet to share.</summary>
    Offline,
    /// <summary>Only Windows' own settings can turn it on, or say why it can't be.</summary>
    Elsewhere,
}

/// <param name="Changing">It is being turned on or off, here or elsewhere.</param>
/// <param name="Name">Of the network that others see.</param>
/// <param name="Devices">How many are connected to it.</param>
public readonly record struct HotspotState(HotspotUse Use, bool On, bool Changing, string Name, int Devices);

public enum HotspotResult { Done, WifiOff, Offline, Failed }

/// <summary>
/// Windows' mobile hotspot, which shares the internet of this PC. Its name and password are those in Windows' settings; the password is
/// never read. Windows doesn't say when something changes. Everything here belongs on one ShellWorker.
/// </summary>
public sealed class Hotspot
{
    NetworkOperatorTetheringManager? manager;

    public HotspotState Read()
    {
        try
        {
            if (NetworkInformation.GetInternetConnectionProfile() is { } profile)
            {
                TetheringCapability can = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
                if (can != TetheringCapability.Enabled)
                {
                    manager = null;
                    return new(can == TetheringCapability.DisabledByHardwareLimitation ? HotspotUse.None : HotspotUse.Elsewhere, false, false, "", 0);
                }
                manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            }
            else if (manager?.TetheringOperationalState is null or TetheringOperationalState.Off) return new(HotspotUse.Offline, false, false, "", 0);
            TetheringOperationalState state = manager!.TetheringOperationalState;
            return new(HotspotUse.Ready, state == TetheringOperationalState.On, state == TetheringOperationalState.InTransition, manager.GetCurrentAccessPointConfiguration().Ssid, (int)manager.ClientCount);
        }
        catch (Exception) // Windows has a different one for each reason, and also throws while the network is changing
        {
            manager = null;
            return new(HotspotUse.Elsewhere, false, false, "", 0);
        }
    }

    /// <summary>It can take several seconds, so it doesn't keep the ShellWorker.</summary>
    /// <param name="done">Called on another thread, with what Windows said if it didn't work.</param>
    public void Turn(bool on, Action<HotspotResult, string> done)
    {
        if (manager is not { } its) { done(HotspotResult.Offline, ""); return; }
        Task.Run(async () =>
        {
            try
            {
                NetworkOperatorTetheringOperationResult result = await (on ? its.StartTetheringAsync() : its.StopTetheringAsync());
                done(result.Status switch
                {
                    TetheringOperationStatus.Success => HotspotResult.Done,
                    TetheringOperationStatus.WiFiDeviceOff => HotspotResult.WifiOff,
                    TetheringOperationStatus.NetworkLimitedConnectivity => HotspotResult.Offline,
                    _ => HotspotResult.Failed,
                }, $"{result.Status} {result.AdditionalErrorMessage}");
            }
            catch (Exception ex) { done(HotspotResult.Failed, ex.Message); } // such as a permission that it doesn't have
        });
    }
}
