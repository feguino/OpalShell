using System.Runtime.InteropServices;
using Microsoft.Win32;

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

    /// <summary>Whether a WM_SETTINGCHANGE is about colours or the mode. Windows sends several for one change.</summary>
    public static bool MayHaveChanged(nint lParam) => lParam != 0 && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet";
}
