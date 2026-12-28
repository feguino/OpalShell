using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Says when a window of another program has moved or changed its size. That comes many times a second during a move, and
/// Windows also tells of every movement of the pointer this way, so have one only while it is needed. Create and dispose
/// on a thread with a message loop.
/// </summary>
public sealed class MoveWatch : IDisposable
{
    readonly WinEventProc proc; // kept alive while Windows holds the pointer
    readonly nint hook;

    public MoveWatch(Action moved)
    {
        proc = (_, _, window, part, child, _, _) =>
        {
            if (window != 0 && part == 0 && child == 0 && ((uint)GetWindowLongW(window, GWL_STYLE) & 0x40000000) == 0) moved(); // WS_CHILD: a part of a window
        };
        hook = SetWinEventHook(0x800B, 0x800B, 0, proc, 0, 0, 2); // location change; skip our own process
        if (hook == 0) throw new InvalidOperationException("Windows refused the window event hook.");
    }

    public void Dispose()
    {
        UnhookWinEvent(hook);
        GC.KeepAlive(proc);
    }
}
