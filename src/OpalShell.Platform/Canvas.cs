using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Simple drawing for a window's WM_PAINT, shown all at once so it never flickers.</summary>
public readonly struct Canvas
{
    readonly nint dc;

    Canvas(nint dc) => this.dc = dc;

    public static void Paint(nint hwnd, int width, int height, Action<Canvas> draw)
    {
        nint screen = BeginPaint(hwnd, out PAINTSTRUCT paint);
        nint memory = Gdi.CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height), old = Gdi.SelectObject(memory, bitmap);
        try
        {
            draw(new Canvas(memory));
            BitBlt(screen, 0, 0, width, height, memory, 0, 0, 0x00CC0020); // SRCCOPY
        }
        finally
        {
            Gdi.SelectObject(memory, old);
            Gdi.DeleteObject(bitmap);
            Gdi.DeleteDC(memory);
            EndPaint(hwnd, paint);
        }
    }

    public void Fill(Box box, Argb colour)
    {
        nint brush = CreateSolidBrush(Colour(colour));
        FillRect(dc, Rect(box), brush);
        Gdi.DeleteObject(brush);
    }

    /// <summary>One line, centered vertically and cut with "…" if it is too long.</summary>
    public void Text(string text, Box box, int pixelHeight, Argb colour, bool centred = false, string? font = null)
    {
        nint handle = Gdi.CreateFont(pixelHeight, font ?? Gdi.FontFor(text), 5), old = Gdi.SelectObject(dc, handle); // 5: ClearType
        Gdi.SetTextColor(dc, Colour(colour));
        Gdi.SetBkMode(dc, 1);
        RECT area = Rect(box);
        Gdi.DrawTextW(dc, text, text.Length, ref area, Gdi.OneLine | 0x4u | (centred ? 0x1u : Words.RightToLeft ? 0x2u : 0) | Gdi.Reading(text)); // DT_VCENTER, DT_CENTER, DT_RIGHT
        Gdi.SelectObject(dc, old);
        Gdi.DeleteObject(handle);
    }

    static uint Colour(Argb c) => (uint)(c.R | c.G << 8 | c.B << 16);
    static RECT Rect(Box b) => new() { Left = b.X, Top = b.Y, Right = b.Right, Bottom = b.Bottom };

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct PAINTSTRUCT { public nint Dc; public int Erase; public RECT Area; public int Restore, Update; fixed byte reserved[32]; }

    [DllImport("user32")] static extern nint BeginPaint(nint hwnd, out PAINTSTRUCT p);
    [DllImport("user32")] static extern bool EndPaint(nint hwnd, in PAINTSTRUCT p);
    [DllImport("user32")] static extern int FillRect(nint dc, in RECT r, nint brush);
    [DllImport("gdi32")] static extern nint CreateSolidBrush(uint colour);
    [DllImport("gdi32")] static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, uint operation);
}

static class Gdi
{
    const string WindowsFont = "Segoe UI Variable Text";
    static string textFont = WindowsFont, strongFont = WindowsFont;
    public const uint OneLine = 0x20 | 0x800 | 0x8000; // DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS

    static bool HasRightToLeft(string text) => text.AsSpan().IndexOfAnyInRange('\u0590', '\u08FF') >= 0 || text.AsSpan().IndexOfAnyInRange('\uFB1D', '\uFEFC') >= 0; // Hebrew, Arabic and their relatives

    /// <summary>The normal font has no Arabic or Hebrew letters, and what Windows takes instead is too small.</summary>
    public static string FontFor(string text, bool strong = false) => HasRightToLeft(text) ? "Segoe UI" : strong ? strongFont : textFont;

    /// <summary>
    /// How many times larger to draw a text before it is made small. Here Windows puts every letter on whole pixels, which its
    /// own font is made for. Others get uneven gaps.
    /// </summary>
    public static int Fineness(string text) => FontFor(text) is WindowsFont or "Segoe UI" ? 1 : 4;

    /// <param name="face">Or null for Windows' own.</param>
    /// <param name="strong">For what matters most, or null for the same one.</param>
    public static void UseFont(string? face, string? strong = null) => (textFont, strongFont) = (face ?? WindowsFont, strong ?? face ?? WindowsFont);

    /// <summary>For a mix of words and numbers, or of two languages, in the right order. An English name stays as it is.</summary>
    public static uint Reading(string text) => Words.RightToLeft && HasRightToLeft(text) ? 0x20000u : 0; // DT_RTLREADING

    public static nint CreateFont(int pixelHeight, string face, uint quality, bool strong = false) =>
        CreateFontW(-pixelHeight, 0, 0, 0, strong ? 600 : face == textFont || face == "Segoe UI" ? 500 : 400, 0, 0, 0, 1, 0, 0, quality, 0, face);

    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern nint CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32")] public static extern nint CreateSolidBrush(uint colour);
    [DllImport("gdi32")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")] public static extern nint SelectObject(nint dc, nint h);
    [DllImport("gdi32")] public static extern bool DeleteObject(nint h);
    [DllImport("gdi32")] public static extern uint SetTextColor(nint dc, uint colour);
    [DllImport("gdi32")] public static extern int SetBkMode(nint dc, int mode);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int DrawTextW(nint dc, string text, int length, ref RECT r, uint flags);
}
