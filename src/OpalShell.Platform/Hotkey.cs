using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>
/// Asks Windows to send WM_HOTKEY when a shortcut is pressed. Nothing else about the keyboard is seen.
/// </summary>
public static class Hotkey
{
    public const uint Message = 0x312; // WM_HOTKEY

    /// <returns>False if another app has the shortcut.</returns>
    public static bool Register(nint hwnd, int id, Shortcut s) => RegisterHotKey(hwnd, id, (uint)s.Held | 0x4000, (uint)s.Key); // MOD_NOREPEAT
    public static void Unregister(nint hwnd, int id) => UnregisterHotKey(hwnd, id);

    public static bool IsFree(Shortcut s)
    {
        if (!Register(0, 1, s)) return false;
        Unregister(0, 1);
        return true;
    }

    [DllImport("user32")] static extern bool RegisterHotKey(nint hwnd, int id, uint held, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint hwnd, int id);
}
