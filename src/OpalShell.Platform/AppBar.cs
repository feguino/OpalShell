using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>
/// Registers a window with Windows as an app bar, so that it hears of full-screen apps, and can reserve space at the top of a
/// screen that other windows then keep clear of.
/// </summary>
public static class AppBar
{
    /// <summary>What Windows says in wParam: another bar has changed, or a full-screen app has opened or closed (lParam).</summary>
    public const nint PlaceChanged = 1, FullScreen = 2;

    public static void Register(nint hwnd, uint message)
    {
        var data = New(hwnd);
        data.Callback = message;
        SHAppBarMessage(0, ref data); // ABM_NEW
    }

    /// <summary>Gives the space back, too.</summary>
    public static void Remove(nint hwnd)
    {
        var data = New(hwnd);
        SHAppBarMessage(1, ref data); // ABM_REMOVE
    }

    /// <summary>Where a bar at the top goes that reserves nothing: below any that does.</summary>
    public static Box FindTop(nint hwnd, Box screen, int height)
    {
        using var direct = TrayHost.StepAside();
        var data = AtTop(hwnd, screen, height);
        return new(data.Rect.Left, data.Rect.Top, data.Rect.Right - data.Rect.Left, height);
    }

    /// <summary>Reserves a strip at the top, below any bar that is there already.</summary>
    /// <param name="now">What it has reserved so far. Windows isn't asked again for the same, as it tells every window each time.</param>
    /// <returns>Where the bar goes.</returns>
    public static Box ReserveTop(nint hwnd, Box screen, int height, Box now)
    {
        using var direct = TrayHost.StepAside();
        var data = AtTop(hwnd, screen, height);
        if (Place() == now) return now;
        SHAppBarMessage(3, ref data); // ABM_SETPOS
        return Place();

        Box Place() => new(data.Rect.Left, data.Rect.Top, data.Rect.Right - data.Rect.Left, height);
    }

    /// <summary>Gives the space back. The window still hears of full-screen apps.</summary>
    public static void ReserveNothing(nint hwnd, Box screen)
    {
        using var direct = TrayHost.StepAside();
        var data = AtTop(hwnd, screen, 0);
        SHAppBarMessage(3, ref data); // ABM_SETPOS
    }

    static APPBARDATA AtTop(nint hwnd, Box screen, int height)
    {
        var data = New(hwnd);
        data.Edge = 1; // ABE_TOP
        data.Rect = new RECT { Left = screen.X, Top = screen.Y, Right = screen.Right, Bottom = screen.Y + height };
        SHAppBarMessage(2, ref data); // ABM_QUERYPOS
        data.Rect.Bottom = data.Rect.Top + height;
        return data;
    }

    static APPBARDATA New(nint hwnd) => new() { Size = Marshal.SizeOf<APPBARDATA>(), Hwnd = hwnd };
}
