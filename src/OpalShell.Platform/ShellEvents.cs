using static OpalShell.Platform.Native;
using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>What Windows tells taskbars: a window has a new title, or asks for attention.</summary>
public static class ShellEvents
{
    public static readonly uint Message = RegisterWindowMessageW("SHELLHOOK");
    public const int TitleChanged = 6, Attention = 0x8006; // HSHELL_REDRAW, HSHELL_FLASH; the window is in lParam

    public static bool Listen(nint hwnd) => RegisterShellHookWindow(hwnd);
    public static void Stop(nint hwnd) => DeregisterShellHookWindow(hwnd);

    [DllImport("user32")] static extern bool RegisterShellHookWindow(nint hwnd);
    [DllImport("user32")] static extern bool DeregisterShellHookWindow(nint hwnd);
}
