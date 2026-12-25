using System.Runtime.InteropServices;

namespace OpalShell.Platform;

public static class TextImage
{
    /// <summary>One line of smooth text on a transparent background, cut with "…" at the maximum width.</summary>
    public static unsafe IconImage Draw(string text, int pixelHeight, int maxWidth, byte r, byte g, byte b)
    {
        const uint flags = 0x20 | 0x800 | 0x8000; // DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS
        nint dc = CreateCompatibleDC(0);
        nint font = CreateFontW(-pixelHeight, 0, 0, 0, 500, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI Variable Text"); // 4: greyscale smoothing
        nint oldFont = SelectObject(dc, font), bitmap = 0, oldBitmap = 0;
        try
        {
            var size = new RECT { Right = maxWidth };
            DrawTextW(dc, text, text.Length, ref size, flags | 0x400); // DT_CALCRECT
            int width = Math.Clamp(size.Right, 1, maxWidth), height = Math.Max(1, size.Bottom);
            var info = new BITMAPINFOHEADER { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
            if (bitmap == 0) throw new InvalidOperationException("No memory for a label.");
            oldBitmap = SelectObject(dc, bitmap);
            SetTextColor(dc, 0xFFFFFF);
            SetBkMode(dc, 1);
            var area = new RECT { Right = width, Bottom = height };
            DrawTextW(dc, text, text.Length, ref area, flags);
            GdiFlush();

            // White on black: the brightness of each pixel is how much of it the text covers.
            var pixels = new byte[width * height * 4];
            var source = new ReadOnlySpan<byte>((void*)bits, pixels.Length);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int cover = source[i + 1];
                pixels[i] = (byte)(b * cover / 255);
                pixels[i + 1] = (byte)(g * cover / 255);
                pixels[i + 2] = (byte)(r * cover / 255);
                pixels[i + 3] = (byte)cover;
            }
            return new IconImage(width, height, pixels);
        }
        finally
        {
            if (oldBitmap != 0) SelectObject(dc, oldBitmap);
            if (bitmap != 0) DeleteObject(bitmap);
            SelectObject(dc, oldFont);
            DeleteObject(font);
            DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int Size, Width, Height; public ushort Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; public int Colour; }

    [DllImport("gdi32")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern nint CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32")] static extern nint SelectObject(nint dc, nint h);
    [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    [DllImport("gdi32")] static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] static extern uint SetTextColor(nint dc, uint colour);
    [DllImport("gdi32")] static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32")] static extern bool GdiFlush();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int DrawTextW(nint dc, string text, int length, ref RECT r, uint flags);
}
