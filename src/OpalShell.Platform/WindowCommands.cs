using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>What can be done with another program's window. None of it waits for that program.</summary>
public static class WindowCommands
{
    public static bool IsMaximized(nint window) => IsZoomed(window);
    public static bool CanMaximize(nint window) => (GetWindowLongW(window, GWL_STYLE) & 0x10000) != 0; // WS_MAXIMIZEBOX
    public static bool CanMinimize(nint window) => (GetWindowLongW(window, GWL_STYLE) & 0x20000) != 0; // WS_MINIMIZEBOX

    public static void Maximize(nint window) => ShowWindowAsync(window, 3); // SW_MAXIMIZE
    public static void Restore(nint window) => ShowWindowAsync(window, SW_RESTORE);
    public static void Minimize(nint window) => ShowWindowAsync(window, SW_MINIMIZE);

    /// <summary>As if its cross were clicked: the program may ask about unsaved work.</summary>
    public static void Close(nint window) => PostMessageW(window, WM_SYSCOMMAND, 0xF060, 0); // SC_CLOSE

    /// <summary>Moves a window to the screen after the one it is on. A maximised window is maximised there.</summary>
    public static void ToNextScreen(nint window, IReadOnlyList<Screen> screens)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (screens.Count < 2 || !GetMonitorInfoW(MonitorFromWindow(window, 2), ref info)) return;
        int now = screens.ToList().FindIndex(s => (s.Area.X, s.Area.Y) == (info.Monitor.Left, info.Monitor.Top));
        Screen from = screens[Math.Max(now, 0)], to = screens[(now + 1) % screens.Count];
        bool maximized = IsMaximized(window);
        if (maximized) Restore(window);
        else if (!GetWindowRect(window, out RECT r)) return;
        else { Move(new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)); return; }
        var place = new WINDOWPLACEMENT { Length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (GetWindowPlacement(window, ref place))
            Move(new(place.Normal.Left + from.Work.X - from.Area.X, place.Normal.Top + from.Work.Y - from.Area.Y, place.Normal.Right - place.Normal.Left, place.Normal.Bottom - place.Normal.Top)); // it doesn't count reserved space
        Maximize(window);

        void Move(Box box)
        {
            Box at = Screen.Carry(box, from.Work, to.Work);
            SetWindowPos(window, 0, at.X, at.Y, at.Width, at.Height, SWP_NOACTIVATE | 0x4 | 0x4000); // SWP_NOZORDER, SWP_ASYNCWINDOWPOS
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct WINDOWPLACEMENT { public int Length, Flags, Show; public POINT Min, Max; public RECT Normal; }

    [DllImport("user32")] static extern bool IsZoomed(nint window);
    [DllImport("user32")] static extern bool GetWindowPlacement(nint window, ref WINDOWPLACEMENT place);
}
