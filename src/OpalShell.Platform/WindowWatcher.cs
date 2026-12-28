using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Says when a window opens, closes, hides, minimizes or comes to the front. Windows sends these events, so nothing is
/// polled. Create and dispose on a thread with a message loop; the events are raised on that thread.
/// </summary>
public sealed class WindowWatcher : IDisposable
{
    readonly WinEventProc proc; // kept alive while Windows holds the pointer
    readonly List<nint> hooks = [];

    /// <summary>What can be seen may have changed. A window that closes hides first, also if its program is stopped by force.</summary>
    public event Action? Changed;
    /// <summary>A window has gone for good. That may be one that was never seen: some programs make and drop those every second.</summary>
    public event Action? Gone;

    public WindowWatcher()
    {
        proc = (_, what, hwnd, idObject, idChild, _, _) => { if (hwnd != 0 && idObject == 0 && idChild == 0) (what == Destroyed ? Gone : Changed)?.Invoke(); };
        Hook(0x0003, 0x0003); // foreground
        Hook(0x0016, 0x0017); // minimize start, end
        Hook(Destroyed, 0x8003); // destroy, show, hide
        Hook(0x8017, 0x8018); // cloaked, uncloaked (virtual desktops, Store apps)
    }

    const uint Destroyed = 0x8001;

    void Hook(uint min, uint max)
    {
        nint h = SetWinEventHook(min, max, 0, proc, 0, 0, 2); // out of context, skip our own process
        if (h == 0) throw new InvalidOperationException("Windows refused the window event hook.");
        hooks.Add(h);
    }

    public void Dispose() { foreach (nint h in hooks) UnhookWinEvent(h); hooks.Clear(); }
}
