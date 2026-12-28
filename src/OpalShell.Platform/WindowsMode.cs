using System.Runtime.InteropServices;
using Microsoft.Win32;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Windows' light or dark mode, as used by the taskbar and Start.</summary>
public static class WindowsMode
{
    public static bool IsLight
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is not 0; // light unless it says otherwise
        }
    }

    /// <summary>The color the user chose in Windows' settings, or that Windows took from the desktop picture. Null if it isn't known.</summary>
    public static Argb? Accent
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            return key?.GetValue("AccentColor") is int c ? new Argb(255, (byte)c, (byte)(c >> 8), (byte)(c >> 16)) : null; // red comes last
        }
    }

    /// <summary>Whether a WM_SETTINGCHANGE is about colors or the mode. Windows sends several for one change.</summary>
    public static bool MayHaveChanged(nint lParam) => lParam != 0 && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet";
}
