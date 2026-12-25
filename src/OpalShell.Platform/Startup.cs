using Microsoft.Win32;

namespace OpalShell.Platform;

/// <summary>
/// "Start with Windows", through the current user's Run key. The entry is listed in Task Manager > Startup apps, and a
/// choice made there is respected.
/// </summary>
public static class Startup
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // Task Manager's switches
    const string Name = "OpalShell";

    static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>True when Windows will start this copy of OpalShell.</summary>
    public static bool Enabled
    {
        get
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(Run);
            if (!string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase)) return false;
            using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(Approved);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0; // odd: switched off
        }
    }

    public static void Set(bool on)
    {
        using RegistryKey run = Registry.CurrentUser.CreateSubKey(Run);
        if (on) run.SetValue(Name, Command); else run.DeleteValue(Name, throwOnMissingValue: false);
        // Without this, an entry switched off earlier in Task Manager would stay off.
        using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(Approved, writable: true);
        approved?.DeleteValue(Name, throwOnMissingValue: false);
    }
}
