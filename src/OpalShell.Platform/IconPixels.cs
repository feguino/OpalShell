using System.Runtime.InteropServices;
using static OpalShell.Platform.Native;

namespace OpalShell.Platform;

static class IconPixels
{
    /// <summary>
    /// The picture of a Windows icon, which may belong to another program. It is drawn on black and on white: what differs is
    /// see-through. That works for icons of every age.
    /// </summary>
    /// <returns>Null if the icon can't be drawn.</returns>
    public static unsafe IconImage? Read(nint icon, int size)
    {
        nint dc = Gdi.CreateCompatibleDC(0), bitmap = TextImage.Bitmap(size, size, out nint bits), old = Gdi.SelectObject(dc, bitmap);
        try
        {
            if (bitmap == 0) return null;
            var pixels = new Span<byte>((void*)bits, size * size * 4);
            pixels.Clear();
            if (!DrawIconEx(dc, 0, 0, icon, size, size, 0, 0, 3)) return null; // DI_NORMAL
            GdiFlush();
            byte[] onBlack = pixels.ToArray();
            pixels.Fill(255);
            if (!DrawIconEx(dc, 0, 0, icon, size, size, 0, 0, 3)) return null;
            GdiFlush();
            for (int i = 0; i < onBlack.Length; i += 4)
            {
                int cover = 255 - Math.Clamp(pixels[i + 1] - onBlack[i + 1], 0, 255);
                onBlack[i + 3] = (byte)Math.Max(cover, Math.Max(onBlack[i], Math.Max(onBlack[i + 1], onBlack[i + 2]))); // no colour may be brighter than its cover
            }
            return new IconImage(size, size, onBlack);
        }
        finally
        {
            Gdi.SelectObject(dc, old);
            Gdi.DeleteObject(bitmap);
            Gdi.DeleteDC(dc);
        }
    }

    [DllImport("user32")] static extern bool DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags);
    [DllImport("gdi32")] static extern bool GdiFlush();
}
