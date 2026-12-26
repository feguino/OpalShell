using OpalShell.Core;
using OpalShell.Platform;
using static OpalShell.Platform.Native;

namespace OpalShell.App;

/// <summary>
/// Leaves the screen to a full-screen app. Windows also says that one has ended when another screen is used, while a film, for
/// example, still fills this one. The window then stays away until it really has.
/// </summary>
/// <param name="hwnd">Registered as an AppBar, which is how Windows' news arrives.</param>
/// <param name="timer">One of the window's timers that is free for this. Its WM_TIMER goes to Check.</param>
sealed class FullScreenWatch(nint hwnd, nint timer, Func<Box> screen)
{
    nint covering; // the last window that filled the screen

    /// <summary>The window has to hide, or can show itself again.</summary>
    public event Action<bool>? Changed;

    /// <summary>Windows says that a full-screen app has opened or closed.</summary>
    public void Follow(bool on)
    {
        if (on && Fills(GetForegroundWindow())) covering = GetForegroundWindow();
        bool waiting = !on && StillCovered;
        if (waiting) SetTimer(hwnd, timer, 500, 0); else KillTimer(hwnd, timer);
        if (!waiting) Changed?.Invoke(on);
    }

    public void Check() { if (!StillCovered) Follow(false); }

    bool StillCovered => Fills(covering) && MonitorFromWindow(GetForegroundWindow(), 2) != MonitorFromWindow(covering, 2);

    bool Fills(nint window)
    {
        if (window == 0 || !IsWindowVisible(window) || IsIconic(window) || !GetWindowRect(window, out RECT r)) return false;
        if (DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return false; // on another virtual desktop
        Box all = screen();
        return r.Left <= all.X && r.Top <= all.Y && r.Right >= all.Right && r.Bottom >= all.Bottom;
    }
}
