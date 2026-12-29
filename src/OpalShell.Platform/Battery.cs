using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <param name="Level">0 to 100.</param>
public readonly record struct BatteryState(int Level, bool PluggedIn);

/// <summary>Asks Windows to tell a window, with Battery.Message, when the charge or the power source changes.</summary>
public sealed class Battery : IDisposable
{
    public const uint Message = 0x218; // WM_POWERBROADCAST
    public const nint Changed = 0x8013; // PBT_POWERSETTINGCHANGE, in wParam
    readonly nint[] registered;

    public Battery(nint hwnd) => registered = [Register(hwnd, new("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1")), Register(hwnd, new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548"))]; // charge; power source

    static nint Register(nint hwnd, Guid setting) => RegisterPowerSettingNotification(hwnd, setting, 0);

    /// <returns>Null if the PC has no battery.</returns>
    public static BatteryState? Read() =>
        GetSystemPowerStatus(out PowerStatus s) && (s.Battery & 128) == 0 && s.Battery != 255 && s.Percent <= 100 ? new(s.Percent, s.Mains == 1) : null; // 128: none; 255: unknown

    /// <summary>Whether Windows is sure that the PC has none, so that it runs on mains power.</summary>
    public static bool IsMissing => GetSystemPowerStatus(out PowerStatus s) && s.Battery != 255 && (s.Battery & 128) != 0;

    public void Dispose()
    {
        foreach (nint r in registered) if (r != 0) UnregisterPowerSettingNotification(r);
    }

    [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte Mains, Battery, Percent, Saver; public uint Seconds, FullSeconds; }

    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("user32")] static extern nint RegisterPowerSettingNotification(nint hwnd, in Guid setting, uint flags);
    [DllImport("user32")] static extern bool UnregisterPowerSettingNotification(nint handle);
}
