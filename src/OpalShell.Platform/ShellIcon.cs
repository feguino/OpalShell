using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Pixels in premultiplied BGRA, top row first.</summary>
public sealed record IconImage(int Width, int Height, byte[] Pixels);

public static class ShellIcon
{
    const int Largest = 256;

    /// <summary>
    /// The icon Windows shows for a file or "shell:AppsFolder" app. It is made from the largest one there is: Windows' own
    /// small copies are rougher, and icons differ in the border they have. Slow: call it from ShellWorker.
    /// </summary>
    public static IconImage Load(string target, int size)
    {
        Guid iid = typeof(IShellItemImageFactory).GUID;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(target, 0, iid, out IShellItemImageFactory factory));
        nint bitmap = 0;
        try
        {
            Marshal.ThrowExceptionForHR(factory.GetImage(new SIZE { Width = Math.Max(size, Largest), Height = Math.Max(size, Largest) }, 4, out bitmap)); // SIIGBF_ICONONLY
            IconImage image = Read(bitmap);
            return new IconImage(size, size, Picture.Fit(image.Pixels, image.Width, image.Height, size));
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    static IconImage Read(nint bitmap)
    {
        if (GetObjectW(bitmap, Marshal.SizeOf<BITMAP>(), out BITMAP b) == 0) throw new InvalidOperationException("Unreadable icon bitmap.");
        var header = new BITMAPINFOHEADER { Size = 40, Width = b.Width, Height = -b.Height, Planes = 1, BitCount = 32 };
        var pixels = new byte[b.Width * b.Height * 4];
        nint dc = GetDC(0);
        int rows = GetDIBits(dc, bitmap, 0, (uint)b.Height, pixels, ref header, 0);
        ReleaseDC(0, dc);
        if (rows == 0) throw new InvalidOperationException("Unreadable icon pixels.");

        bool hasAlpha = false;
        for (int i = 3; i < pixels.Length && !hasAlpha; i += 4) hasAlpha = pixels[i] != 0;
        if (!hasAlpha) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // an old icon without transparency
        Picture.Premultiply(pixels);
        return new IconImage(b.Width, b.Height, pixels);
    }

    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int Type, Width, Height, WidthBytes; public ushort Planes, BitsPixel; public nint Bits; }
    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER { public int Size, Width, Height; public ushort Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; public int Colour; }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out nint bitmap); }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid iid, out IShellItemImageFactory item);
    [DllImport("gdi32")] static extern int GetObjectW(nint h, int size, out BITMAP b);
    [DllImport("gdi32")] static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("gdi32")] static extern bool DeleteObject(nint h);
    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
}
