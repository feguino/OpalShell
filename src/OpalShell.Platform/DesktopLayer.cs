using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Keeps windows just above the desktop, and so below every other one. Windows moves the desktop itself in front of
/// everything when the user wants to see it. It says so with events, so nothing is polled. Create and dispose on a thread
/// with a message loop.
/// </summary>
public sealed class DesktopLayer : IDisposable
{
    readonly WinEventProc proc; // kept alive while Windows holds the pointer
    readonly List<nint> hooks = [];
    readonly List<nint> windows = [];
    readonly nint all = GetDesktopWindow(); // the parent of every window
    long second; // when it began, and how often windows were put back in it
    int repairs;
    bool raised, waiting, disposed;

    /// <summary>Other windows may cover these now, or no longer. It can come many times in a row.</summary>
    public event Action? Changed;

    /// <param name="soon">Runs something on this thread, once it has taken the events that are already there. One change of windows sends several, and one answer is enough.</param>
    public DesktopLayer(Action<Action> soon)
    {
        proc = (_, what, window, _, _, _, _) =>
        {
            if (what != Reorder) Follow(what);
            else if (window == all && !waiting)
            {
                waiting = true;
                soon(() =>
                {
                    waiting = false;
                    if (!disposed) Follow(Reorder);
                });
            }
        };
        // Another window in front is announced before Windows has finished moving the desktop, and the new order after it.
        foreach (uint what in (uint[])[Foreground, MoveEnded, Reorder])
        {
            nint hook = SetWinEventHook(what, what, 0, proc, 0, 0, 2); // not of our own process
            if (hook == 0) { Dispose(); throw new InvalidOperationException("Windows refused the window event hook."); }
            hooks.Add(hook);
        }
    }

    const uint Foreground = 3, MoveEnded = 0xB, Reorder = 0x8004;
    const int MostRepairs = 20; // in a second. Showing the desktop takes one or two

    void Follow(uint what)
    {
        Changed?.Invoke();
        long now = Environment.TickCount64;
        if (now - second > 1000) (second, repairs) = (now, 0);
        if (what == Reorder && repairs >= MostRepairs) return; // another program wants the same place, and would move back each time
        if (Keep()) repairs++;
    }

    public void Add(nint window) { windows.Add(window); Keep(); }
    public void Remove(nint window) => windows.Remove(window);

    /// <summary>Puts them in front of all windows, until the next Lower.</summary>
    public void Raise()
    {
        raised = true;
        foreach (nint window in windows) Put(window, -1); // HWND_TOPMOST
    }

    public void Lower()
    {
        if (!raised) return;
        raised = false;
        foreach (nint window in windows) Put(window, -2); // HWND_NOTOPMOST
        Keep();
    }

    /// <summary>Puts back the windows that aren't where they belong.</summary>
    /// <returns>Whether there were any.</returns>
    public bool Keep()
    {
        if (raised || windows.Count == 0 || Desktop() is not (not 0 and var desktop)) return false; // 0: Explorer isn't running
        var there = new HashSet<nint>();
        nint above = GetWindow(desktop, 3); // GW_HWNDPREV
        for (; above != 0 && windows.Contains(above); above = GetWindow(above, 3)) there.Add(above);
        if (there.Count == windows.Count) return false;
        bool front = above == 0 || (GetWindowLongW(above, GWL_EXSTYLE) & (int)WS_EX_TOPMOST) != 0; // below a window that is always on top, these would become so too
        foreach (nint window in windows) if (!there.Contains(window)) Put(window, front ? 0 : above); // HWND_TOP
        return true;
    }

    static void Put(nint window, nint after) => SetWindowPos(window, after, 0, 0, 0, 0, SWP_NOACTIVATE | 0x200 | 3); // SWP_NOOWNERZORDER | SWP_NOSIZE | SWP_NOMOVE

    /// <summary>The front-most of the windows that Explorer makes the desktop of, or 0. Asked at every change, so it doesn't go through all windows.</summary>
    static nint Desktop()
    {
        nint one = First("Progman"), other = First("WorkerW");
        if (one == 0 || other == 0) return one + other;
        for (nint below = other; below != 0; below = GetWindow(below, 2)) if (below == one) return other; // GW_HWNDNEXT
        return one;

        static nint First(string name)
        {
            nint found = 0;
            while ((found = FindWindowExW(0, found, name, null)) != 0 && !IsWindowVisible(found)) { }
            return found;
        }
    }

    public void Dispose()
    {
        disposed = true;
        foreach (nint hook in hooks) UnhookWinEvent(hook);
        hooks.Clear();
        GC.KeepAlive(proc);
    }

    [DllImport("user32")] static extern nint GetDesktopWindow();
}
