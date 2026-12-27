using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// For a panel that stays open while another program shows its menu. It says when the user turns to something else. Windows
/// tells the panel of presses of the mouse buttons for as long as this exists: not of movements, and nothing of the keyboard.
/// </summary>
public sealed class OutsideWatch : IDisposable
{
    public const uint Message = 0xFF; // WM_INPUT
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
        Register(0x100, window); // RIDEV_INPUTSINK: also while another window is in use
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
        int size = data.Length, header = 8 + 2 * nint.Size;
        if (GetRawInputData(input, 0x10000003, data, ref size, header) <= header) return; // RID_INPUT
        int pressed = BitConverter.ToUInt16(data, header + 4); // RAWMOUSE.usButtonFlags
        if ((pressed & 0x15) == 0) return; // the left, right or middle button down
        GetCursorPos(out POINT at);
        if (!Stays(GetAncestor(WindowFromPoint(at), 2))) left(); // GA_ROOT
    }

    static void Register(uint flags, nint target) => RegisterRawInputDevices([new Device { Page = 1, Usage = 2, Flags = flags, Target = target }], 1, Marshal.SizeOf<Device>()); // the mouse

    public void Dispose()
    {
        UnhookWinEvent(hook);
        Register(1, 0); // RIDEV_REMOVE
        GC.KeepAlive(proc);
    }

    [StructLayout(LayoutKind.Sequential)] struct Device { public ushort Page, Usage; public uint Flags; public nint Target; }
    [DllImport("user32")] static extern bool RegisterRawInputDevices(Device[] devices, int count, int size);
    [DllImport("user32")] static extern int GetRawInputData(nint input, uint command, byte[] data, ref int size, int header);
    [DllImport("user32")] static extern nint WindowFromPoint(POINT p);
}
