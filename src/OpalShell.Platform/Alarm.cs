using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>The sound of Windows' own alarms, which the user can change in Windows' sound settings.</summary>
public static class Alarm
{
    const uint Async = 1, Quiet = 2, Loop = 8, Alias = 0x10000, File = 0x20000; // Quiet: no other sound if this one is missing

    /// <summary>Plays it again and again until Stop.</summary>
    /// <returns>False if there is nothing to play it with.</returns>
    public static bool Start() => PlaySoundW("Notification.Looping.Alarm", 0, Alias | Async | Loop | Quiet)
        || PlaySoundW(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav"), 0, File | Async | Loop | Quiet);

    public static void Stop() => PlaySoundW(null, 0, 0);

    [DllImport("winmm", CharSet = CharSet.Unicode)] static extern bool PlaySoundW(string? sound, nint module, uint flags);
}
