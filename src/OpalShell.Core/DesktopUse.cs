namespace OpalShell.Core;

/// <summary>Whether the user is at the desktop, and not in a window.</summary>
public static class DesktopUse
{
    /// <param name="before">What the answer was until now.</param>
    /// <param name="own">The window in front is the dock, the menu bar or one of their panels. They are used on top of the desktop as well as of a window, so nothing changes.</param>
    /// <param name="front">The class of the window in front, or null while there is none.</param>
    /// <param name="anyWindow">Some app has a window that can be seen.</param>
    public static bool Now(bool before, bool own, string? front, Func<bool> anyWindow) => own ? before : front switch
    {
        "Progman" or "WorkerW" => true,
        null or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" => !anyWindow(), // the taskbar can stay in front after the last window has gone
        _ => false,
    };
}
