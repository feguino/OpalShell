using System.Runtime.InteropServices;

namespace OpalShell.Platform;

[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
[StructLayout(LayoutKind.Sequential)] public struct SIZE { public int Width, Height; }
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
[StructLayout(LayoutKind.Sequential)] public struct MSG { public nint Hwnd; public uint Message; public nint W, L; public uint Time; public POINT Point; }
[StructLayout(LayoutKind.Sequential)] public struct TRACKMOUSEEVENT { public int Size; public uint Flags; public nint Hwnd; public uint Hover; }
[StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int Size; public nint Hwnd; public uint Callback, Edge; public RECT Rect; public nint L; }
[StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
[StructLayout(LayoutKind.Sequential)] public struct DispatcherQueueOptions { public int Size, ThreadType, ApartmentType; }

public delegate nint WndProc(nint hwnd, uint message, nint w, nint l);
public delegate void WinEventProc(nint hook, uint ev, nint hwnd, int idObject, int idChild, uint thread, uint time);
public delegate bool EnumWindowsProc(nint hwnd, nint l);

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct WNDCLASSEX
{
    public int Size; public uint Style; public WndProc Proc; public int ClassExtra, WindowExtra;
    public nint Instance, Icon, Cursor, Background; public string? Menu; public string Name; public nint SmallIcon;
}

public static class Native
{
    public const uint WM_DESTROY = 2, WM_PAINT = 0xF, WM_ERASEBKGND = 0x14, WM_SYSCOMMAND = 0x112, WM_CLOSE = 0x10, WM_ENDSESSION = 0x16, WM_SETTINGCHANGE = 0x1A, WM_DISPLAYCHANGE = 0x7E, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200,
        WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_MOUSELEAVE = 0x2A3, WM_CAPTURECHANGED = 0x215, WM_DPICHANGED = 0x2E0, WM_APP = 0x8000,
        WM_ACTIVATE = 6, WM_SYSCOLORCHANGE = 0x15, WM_GETOBJECT = 0x3D, WM_CONTEXTMENU = 0x7B, WM_KEYDOWN = 0x100, WM_CHAR = 0x102, WM_MOUSEWHEEL = 0x20A;
    public const uint WS_POPUP = 0x80000000, WS_EX_TOPMOST = 8, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000,
        WS_EX_NOREDIRECTIONBITMAP = 0x200000, WS_EX_NOACTIVATE = 0x08000000, WS_CAPTION = 0xC00000;
    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20, DWMWA_CLOAKED = 14, DWMWA_USE_HOSTBACKDROPBRUSH = 17;
    public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_MINIMIZE = 6, SW_RESTORE = 9;
    public const uint SWP_NOACTIVATE = 0x10;

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(in WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32")] public static extern nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] public static extern int GetMessageW(out MSG m, nint h, uint min, uint max);
    [DllImport("user32")] public static extern bool TranslateMessage(in MSG m);
    [DllImport("user32")] public static extern short GetKeyState(int key);
    [DllImport("user32")] public static extern nint DispatchMessageW(in MSG m);
    [DllImport("user32")] public static extern void PostQuitMessage(int code);
    [DllImport("user32")] public static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] public static extern bool DestroyWindow(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string? cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32")] public static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? name);
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32")] public static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32")] public static extern int SetWindowRgn(nint h, nint region, bool redraw);
    [DllImport("gdi32")] public static extern nint CreateRectRgn(int l, int t, int r, int b);
    [DllImport("user32")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
    [DllImport("user32")] public static extern nint SetTimer(nint h, nint id, uint ms, nint proc);
    [DllImport("user32")] public static extern bool KillTimer(nint h, nint id);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] public static extern nint MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32")] public static extern nint MonitorFromWindow(nint h, uint flags);
    [DllImport("user32")] public static extern bool GetMonitorInfoW(nint m, ref MONITORINFO i);
    [DllImport("user32")] public static extern bool SystemParametersInfoW(uint action, uint p, out int value, uint flags);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern nint SetCapture(nint h);
    [DllImport("user32")] public static extern bool ReleaseCapture();
    [DllImport("user32")] public static extern bool ScreenToClient(nint h, ref POINT p);
    [DllImport("user32")] public static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(nint menu, uint flags, nint id, string text);
    [DllImport("user32")] static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint h, nint rect);

    /// <summary>Opens a menu and waits until it is closed.</summary>
    /// <param name="flags">0x20: above the point; 8: to the left of it, or to the right in languages written from right to left.</param>
    /// <returns>The choice, or 0.</returns>
    public static int ShowPopupMenu(nint menu, uint flags, int x, int y, nint h) =>
        TrackPopupMenu(menu, 0x100 | (OpalShell.Core.Words.RightToLeft ? flags ^ 0x8008 : flags), x, y, 0, h, 0); // TPM_RETURNCMD, TPM_LAYOUTRTL

    [DllImport("user32")] public static extern bool DestroyMenu(nint menu);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern nint GetAncestor(nint h, uint which);
    [DllImport("user32")] public static extern int SetWindowLongW(nint h, int index, int value);
    [DllImport("user32")] public static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] public static extern bool IsWindow(nint h);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] public static extern int GetWindowLongW(nint h, int index);
    [DllImport("user32")] public static extern int GetWindowTextLengthW(nint h);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(nint h, char[] text, int max);
    [DllImport("user32")] public static extern bool GetWindowRect(nint h, out RECT r);
    [DllImport("user32")] public static extern bool InvalidateRect(nint h, nint area, bool erase);
    [DllImport("user32")] public static extern nint GetWindow(nint h, uint cmd);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint h, char[] name, int max);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] public static extern bool EnumWindows(EnumWindowsProc proc, nint l);
    [DllImport("user32")] public static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint h, int attr, out int value, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(nint h, int attr, in int value, int size);
    [DllImport("shell32")] public static extern nuint SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("CoreMessaging")] public static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out nint controller);
}
