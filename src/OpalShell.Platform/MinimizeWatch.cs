using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Says when the pointer has moved, when another window is in use, and when a window begins to minimize. Windows puts these
/// in this thread's queue, so the pointer is never held up. Create and dispose on a thread with a message loop.
/// </summary>
public sealed class MinimizeWatch : IDisposable
{
    readonly WinEventProc proc; // kept alive while Windows holds the pointer
    readonly List<nint> hooks = [];

    /// <summary>A window whose moves are told as well, or 0.</summary>
    public nint Follow { get; set; }

    /// <param name="moved">Can come a thousand times a second.</param>
    /// <param name="minimizing">Windows is about to take this window away.</param>
    public MinimizeWatch(Action moved, Action<nint> minimizing)
    {
        proc = (_, what, window, part, _, _, _) =>
        {
            if (what == 0x16) minimizing(window);
            else if (what == 3 || part == -9 || part == 0 && window == Follow) moved(); // OBJID_CURSOR
        };
        foreach (uint what in (uint[])[3, 0x16, 0x800B]) // foreground, minimize start, location change
            if (SetWinEventHook(what, what, 0, proc, 0, 0, 0) is not 0 and var hook) hooks.Add(hook);
    }

    /// <summary>Whether a mouse button is held down now.</summary>
    public static bool Pressed => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0;

    /// <summary>The window whose minimize button is under the pointer, or 0. It can wait for the program, so don't call it on the UI thread.</summary>
    public static nint Under()
    {
        if (!GetCursorPos(out POINT at)) return 0;
        nint part = WindowFromPoint(at), window = GetAncestor(part, 2); // GA_ROOT
        if (window == 0 || !WindowCommands.CanMinimize(window) || WindowPicture.PlaceOf(window) is not { } place) return 0;
        bool mirrored = (GetWindowLongW(window, GWL_EXSTYLE) & 0x400000) != 0; // WS_EX_LAYOUTRTL
        double scale = GetDpiForWindow(window) / 96.0;
        if (!MinimizeButton.IsNear(place, at.X, at.Y, scale, mirrored)) return 0; // most of the time, so no program is asked
        nint spot = (at.Y & 0xFFFF) << 16 | at.X & 0xFFFF;
        if (SendMessageTimeoutW(part, 0x84, 0, spot, 2, 100, out nint hit) == 0) return 0; // WM_NCHITTEST, SMTO_ABORTIFHUNG
        return MinimizeButton.IsHit((int)hit, place, at.X, scale, mirrored) ? window : 0;
    }

    public void Dispose()
    {
        foreach (nint hook in hooks) UnhookWinEvent(hook);
        hooks.Clear();
        GC.KeepAlive(proc);
    }

    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] static extern nint WindowFromPoint(POINT p);
    [DllImport("user32")] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint flags, uint ms, out nint result);
}
