using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

/// <summary>What a window shows, for the genie effect.</summary>
/// <param name="At">On the screen, without the invisible edges by which it is resized.</param>
public sealed record WindowPicture(IconImage Image, Box At)
{
    /// <summary>Also gets the parts that other windows cover. It can wait for the program, so don't call it on the UI thread.</summary>
    /// <returns>Null if Windows doesn't give it.</returns>
    public static unsafe WindowPicture? Take(nint window)
    {
        var monitor = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (IsHungAppWindow(window) || !GetWindowRect(window, out RECT whole) || DwmGetWindowAttribute(window, 9, out RECT seen, 16) != 0) return null; // DWMWA_EXTENDED_FRAME_BOUNDS
        if (!GetMonitorInfoW(MonitorFromWindow(window, 2), ref monitor)) return null;
        RECT screen = monitor.Monitor;
        int left = Math.Max(seen.Left, screen.Left), top = Math.Max(seen.Top, screen.Top), width = Math.Min(seen.Right, screen.Right) - left, height = Math.Min(seen.Bottom, screen.Bottom) - top;
        int across = whole.Right - whole.Left, down = whole.Bottom - whole.Top;
        if (width < 8 || height < 8 || left < whole.Left || top < whole.Top || left + width > whole.Right || top + height > whole.Bottom) return null;

        var pixels = new byte[width * height * 4];
        nint dc = CreateCompatibleDC(0);
        var header = new BITMAPINFOHEADER { Size = 40, Width = across, Height = -down, Planes = 1, Bits = 32 }; // from the top down
        nint bitmap = CreateDIBSection(dc, header, 0, out nint bits, 0, 0);
        if (bitmap == 0) { DeleteDC(dc); return null; }
        nint before = SelectObject(dc, bitmap);
        try
        {
            if (!PrintWindow(window, dc, 2)) return null; // PW_RENDERFULLCONTENT: also what the graphics card has drawn
            GdiFlush();
            for (int y = 0; y < height; y++)
                new ReadOnlySpan<byte>((byte*)bits + ((long)(top - whole.Top + y) * across + left - whole.Left) * 4, width * 4).CopyTo(pixels.AsSpan(y * width * 4));
        }
        finally
        {
            SelectObject(dc, before);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
        if (WindowPixels.IsBlank(pixels)) return null;
        WindowPixels.Shape(pixels, width, height, WindowCommands.IsMaximized(window) ? 0 : 8 * GetDpiForWindow(window) / 96f);
        return new(new(width, height, pixels), new(left, top, width, height));
    }

    /// <summary>Where the window is seen, or null.</summary>
    public static Box? PlaceOf(nint window) => DwmGetWindowAttribute(window, 9, out RECT r, 16) == 0 ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

    /// <summary>Hides a window of this process from the eye, although Windows already draws it.</summary>
    public static void Cloak(nint window, bool on) => DwmSetWindowAttribute(window, 13, on ? 1 : 0, 4); // DWMWA_CLOAK

    /// <summary>Lets Windows' own animation of minimizing play for this window, or not.</summary>
    public static void Animate(nint window, bool on) => DwmSetWindowAttribute(window, 3, on ? 0 : 1, 4); // DWMWA_TRANSITIONS_FORCEDISABLED

    /// <summary>Waits until Windows has shown the next picture of the screen.</summary>
    public static void WaitForScreen() => _ = DwmFlush();

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPels, YPels, Used, Important; }

    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int what, out RECT value, int size);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("user32")] static extern bool IsHungAppWindow(nint h);
    [DllImport("user32")] static extern bool PrintWindow(nint h, nint dc, uint flags);
    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] static extern nint CreateDIBSection(nint dc, in BITMAPINFOHEADER header, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint what);
    [DllImport("gdi32")] static extern bool DeleteObject(nint what);
    [DllImport("gdi32")] static extern bool GdiFlush();
}
