using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// For a panel that stays open while another program shows its menu. It says when the user turns to something else. Windows
/// tells the panel of presses of the mouse buttons for as long as this exists: not of movements, and nothing of the keyboard.
/// </summary>
public sealed class OutsideWatch : IDisposable
{
    public const uint Message = RawInput.Message;
    readonly nint window, hook;
    readonly uint program;
    readonly WinEventProc proc;
    readonly Action left;
    readonly Func<nint, bool> ours;

    /// <param name="window">The panel. It gets Message, and hands it to Receive.</param>
    /// <param name="program">The process that shows its menu.</param>
    /// <param name="ours">Whether a window of OpalShell looks after itself when it is clicked.</param>
    /// <param name="left">The user has turned to something else.</param>
    public OutsideWatch(nint window, uint program, Func<nint, bool> ours, Action left)
    {
        (this.window, this.program, this.ours, this.left) = (window, program, ours, left);
        proc = (_, _, front, _, _, _, _) => { if (front != window && !Stays(front)) left(); };
        hook = SetWinEventHook(3, 3, 0, proc, 0, 0, 0); // EVENT_SYSTEM_FOREGROUND
        RawInput.Start(RawInput.Mouse, window);
    }

    /// <summary>A menu has no title bar. A window that has one is what the user went on to.</summary>
    bool Stays(nint h)
    {
        if (h == 0 || h == window || ours(h)) return true;
        GetWindowThreadProcessId(h, out uint pid);
        return pid == program && ((uint)GetWindowLongW(h, GWL_STYLE) & WS_CAPTION) != WS_CAPTION || pid == program && !IsWindowVisible(h);
    }

    public void Receive(nint input)
    {
        var data = new byte[64];
        if (!RawInput.Read(input, data)) return;
        int pressed = BitConverter.ToUInt16(data, RawInput.Header + 4); // RAWMOUSE.usButtonFlags
        if ((pressed & 0x15) == 0) return; // the left, right or middle button down
        GetCursorPos(out POINT at);
        if (!Stays(GetAncestor(WindowFromPoint(at), 2))) left(); // GA_ROOT
    }

    public void Dispose()
    {
        UnhookWinEvent(hook);
        RawInput.Stop(RawInput.Mouse);
        GC.KeepAlive(proc);
    }

    [DllImport("user32")] static extern nint WindowFromPoint(POINT p);
}
