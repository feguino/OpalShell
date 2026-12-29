using System.Runtime.InteropServices;
using OpalShell.Core;
using static OpalShell.Platform.Gdi;

namespace OpalShell.Platform;

public static class TextImage
{
    /// <summary>Smooth text on a transparent background, cut with "…" at the maximum width.</summary>
    /// <param name="lines">More than one: long text continues on the next line.</param>
    /// <param name="centred">For more than one line. Otherwise they start at the side where reading starts.</param>
    /// <param name="strong">Heavier, for what matters most. Only for the normal font.</param>
    public static unsafe IconImage Draw(string text, int pixelHeight, int maxWidth, byte r, byte g, byte b, string? face = null, int lines = 1, bool centred = true, bool strong = false)
    {
        if (face == Symbols.Font && Symbols.Find(text) is { } parts) return Draw(parts, pixelHeight, r, g, b);
        int fine = face == null ? Fineness(text) : 1;
        (pixelHeight, maxWidth) = (pixelHeight * fine, maxWidth * fine);
        nint dc = CreateCompatibleDC(0);
        nint font = CreateFont(pixelHeight, face ?? FontFor(text, strong), 4, strong && face == null); // 4: grayscale smoothing
        nint oldFont = SelectObject(dc, font), bitmap = 0, oldBitmap = 0;
        try
        {
            uint format = lines == 1 ? OneLine : 0x2810u | (centred ? 0x1u : Words.RightToLeft ? 0x2u : 0); // DT_WORDBREAK, DT_NOPREFIX, DT_EDITCONTROL (breaks long words, shows whole lines only), DT_CENTER, DT_RIGHT
            if (lines > 1) format |= 0x8000; // DT_END_ELLIPSIS
            format |= Reading(text);
            var size = new RECT { Right = maxWidth };
            DrawTextW(dc, "X", 1, ref size, OneLine | 0x400);
            int most = size.Bottom * lines;
            size = new RECT { Right = maxWidth };
            DrawTextW(dc, text, text.Length, ref size, format | 0x400); // DT_CALCRECT
            int width = Math.Clamp(size.Right, 1, maxWidth), height = Math.Clamp(size.Bottom, 1, most);
            bitmap = Bitmap(width, height, out nint bits);
            if (bitmap == 0) throw new InvalidOperationException("No memory for a label.");
            oldBitmap = SelectObject(dc, bitmap);
            SetTextColor(dc, 0xFFFFFF);
            SetBkMode(dc, 1);
            var area = new RECT { Right = width, Bottom = height };
            DrawTextW(dc, text, text.Length, ref area, format);
            GdiFlush();

            // White on black: the brightness of each pixel is how much of it the text covers.
            var source = new ReadOnlySpan<byte>((void*)bits, width * height * 4);
            int across = (width + fine - 1) / fine, down = (height + fine - 1) / fine;
            var pixels = new byte[across * down * 4];
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    int cover = 0, i = (y * across + x) * 4;
                    for (int v = y * fine; v < Math.Min(height, (y + 1) * fine); v++)
                        for (int u = x * fine; u < Math.Min(width, (x + 1) * fine); u++) cover += source[(v * width + u) * 4 + 1];
                    cover /= fine * fine;
                    pixels[i] = (byte)(b * cover / 255);
                    pixels[i + 1] = (byte)(g * cover / 255);
                    pixels[i + 2] = (byte)(r * cover / 255);
                    pixels[i + 3] = (byte)cover;
                }
            return new IconImage(across, down, pixels);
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

    /// <summary>One of OpalShell's own symbols. It is a little larger than a letter of that height, as it has a margin around it.</summary>
    static IconImage Draw(IReadOnlyList<SymbolPart> parts, int pixelHeight, byte r, byte g, byte b)
    {
        int size = SymbolArt.SizeFor(pixelHeight * 1.125);
        byte[] cover = SymbolArt.Draw(parts, size);
        var pixels = new byte[cover.Length * 4];
        for (int i = 0; i < cover.Length; i++)
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = ((byte)(b * cover[i] / 255), (byte)(g * cover[i] / 255), (byte)(r * cover[i] / 255), cover[i]);
        return new IconImage(size, size, pixels);
    }

    /// <summary>How wide a line of text will be.</summary>
    public static int Width(string text, int pixelHeight)
    {
        int fine = Fineness(text);
        nint dc = CreateCompatibleDC(0), font = CreateFont(pixelHeight * fine, FontFor(text), 4), old = SelectObject(dc, font);
        var size = new RECT { Right = int.MaxValue };
        DrawTextW(dc, text, text.Length, ref size, 0x20 | 0x800 | 0x400); // DT_SINGLELINE, DT_NOPREFIX, DT_CALCRECT
        SelectObject(dc, old);
        DeleteObject(font);
        DeleteDC(dc);
        return (size.Right + fine - 1) / fine;
    }

    /// <summary>An empty bitmap with 4 bytes for each pixel, from the top line down, or 0. Delete it afterwards.</summary>
    internal static nint Bitmap(int width, int height, out nint bits)
    {
        var info = new BITMAPINFOHEADER { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        return CreateDIBSection(0, ref info, 0, out bits, 0, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int Size, Width, Height; public ushort Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; public int Colour; }

    [DllImport("gdi32")] static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32")] static extern bool GdiFlush();
}
