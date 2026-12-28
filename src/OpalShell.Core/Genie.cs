using System.IO.Compression;
using System.Runtime.InteropServices;

namespace OpalShell.Core;

/// <summary>
/// The way of a window into its icon, for a dock on any side. It is measured in rows that go toward the dock: along is how
/// far a row is on its way there, across goes from one edge of a row to the other.
/// </summary>
/// <param name="Left">Where the rows of the window begin, across.</param>
/// <param name="Top">Its first row, the farthest from the dock.</param>
/// <param name="MouthLeft">Where the icon begins, across.</param>
/// <param name="End">Along: here the rows disappear.</param>
public readonly record struct GeniePath(int Left, int Right, int Top, int Bottom, int MouthLeft, int MouthRight, int End)
{
    /// <param name="window">All three on the screen.</param>
    /// <param name="layer">What the way is measured from.</param>
    public static GeniePath Create(Box window, Box icon, Box layer, DockPosition dock)
    {
        Box w = window with { X = window.X - layer.X, Y = window.Y - layer.Y }, i = icon with { X = icon.X - layer.X, Y = icon.Y - layer.Y };
        GeniePath path = dock switch
        {
            DockPosition.Left => new(w.Y, w.Bottom, -w.Right, -w.X, i.Y, i.Bottom, -(i.X + i.Width / 2)),
            DockPosition.Right => new(w.Y, w.Bottom, w.X, w.Right, i.Y, i.Bottom, i.X + i.Width / 2),
            _ => new(w.X, w.Right, w.Y, w.Bottom, i.X, i.Right, i.Y + i.Height / 2),
        };
        return path with { End = Math.Max(path.End, path.Bottom) }; // a window can reach behind the dock
    }

    /// <summary>The part of the screen that the flight needs. Never all of it: Windows would take that for a full-screen app, and docks and bars would hide.</summary>
    public static Box Area(Box window, Box icon, Box screen)
    {
        int left = Math.Min(window.X, icon.X), top = Math.Min(window.Y, icon.Y), right = Math.Max(window.Right, icon.Right), bottom = Math.Max(window.Bottom, icon.Bottom);
        if (left <= screen.X && top <= screen.Y && right >= screen.Right && bottom >= screen.Bottom) top = screen.Y + 1;
        return new(left, top, right - left, bottom - top);
    }
}

/// <summary>Finds the minimize button of a window. Sizes are in units of 1/96 inch.</summary>
public static class MinimizeButton
{
    /// <summary>Whether a point is in the corner with a window's buttons.</summary>
    /// <param name="mirrored">The buttons are at the left, as in Arabic.</param>
    public static bool IsNear(Box window, int x, int y, double scale, bool mirrored) =>
        y >= window.Y && y - window.Y < 48 * scale && FromEdge(window, x, mirrored) is >= 0 and var far && far < 260 * scale;

    /// <param name="hit">What the program says is at the point: the answer to WM_NCHITTEST.</param>
    public static bool IsHit(int hit, Box window, int x, double scale, bool mirrored) => (FromEdge(window, x, mirrored) / scale) switch
    {
        < 90 => false, // maximize or close, although Windows can say otherwise: it answers as if they were as narrow as in old versions
        < 140 => hit is 8 or 1 or 2, // HTMINBUTTON; HTCLIENT, if a program draws its own; HTCAPTION, for the same reason as above
        _ => hit == 8, // wider buttons, or more of them
    };

    static int FromEdge(Box window, int x, bool mirrored) => mirrored ? x - window.X : window.Right - 1 - x;
}

public enum MinimizeKey { None, Ready, Down, Other, Done }

/// <summary>Tells the keys that minimize windows from the others. It remembers nothing but the Windows key.</summary>
public sealed class MinimizeKeys
{
    public const int LeftWindows = 0x5B, RightWindows = 0x5C;
    bool windows;

    /// <returns>Ready and Done for the Windows key. Between them, Down for the arrow, which first restores a maximized window, None for M and D, which always minimize, and Other for the rest.</returns>
    public MinimizeKey Hear(int key, bool down)
    {
        if (key is LeftWindows or RightWindows)
        {
            if (windows == down) return MinimizeKey.None; // a held key repeats
            windows = down;
            return down ? MinimizeKey.Ready : MinimizeKey.Done;
        }
        return !windows || !down ? MinimizeKey.None : key switch { 0x28 => MinimizeKey.Down, 'M' or 'D' => MinimizeKey.None, _ => MinimizeKey.Other };
    }
}

/// <summary>What is done with the picture of a window: four bytes for each pixel, the color already multiplied by the alpha.</summary>
public static class WindowPixels
{
    /// <summary>Nothing but black: Windows didn't give the window's content, as with protected films.</summary>
    public static bool IsBlank(ReadOnlySpan<byte> pixels)
    {
        foreach (int pixel in MemoryMarshal.Cast<byte, int>(pixels)) if ((pixel & 0xFFFFFF) != 0) return false;
        return true;
    }

    /// <summary>Makes everything solid, except outside the round corners.</summary>
    public static void Shape(byte[] pixels, int width, int height, float radius)
    {
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        int side = Math.Min((int)MathF.Ceiling(radius), Math.Min(width, height) / 2);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                float across = radius - x - 0.5f, down = radius - y - 0.5f, part = Math.Clamp(radius - MathF.Sqrt(across * across + down * down) + 0.5f, 0, 1);
                if (part == 1) continue;
                foreach (int at in (ReadOnlySpan<int>)[y * width + x, y * width + width - 1 - x, (height - 1 - y) * width + x, (height - 1 - y) * width + width - 1 - x])
                    for (int c = at * 4; c < at * 4 + 4; c++) pixels[c] = (byte)(pixels[c] * part);
            }
    }

    /// <summary>Makes columns into rows, with the one that is farthest from the dock first.</summary>
    /// <returns>As wide as the picture was high.</returns>
    public static byte[] Turn(byte[] pixels, int width, int height, DockPosition dock)
    {
        var turned = new byte[pixels.Length];
        Parallel.For(0, width, x =>
        {
            ReadOnlySpan<int> from = MemoryMarshal.Cast<byte, int>(pixels);
            Span<int> to = MemoryMarshal.Cast<byte, int>(turned.AsSpan()).Slice((dock == DockPosition.Right ? x : width - 1 - x) * height, height);
            for (int y = 0; y < height; y++) to[y] = from[y * width + x];
        });
        return turned;
    }

    /// <summary>Most windows are far smaller this way.</summary>
    public static byte[] Pack(byte[] pixels)
    {
        var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest)) zip.Write(pixels);
        return packed.ToArray();
    }

    public static byte[] Unpack(byte[] packed, int size)
    {
        var pixels = new byte[size];
        using var zip = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress);
        zip.ReadExactly(pixels);
        return pixels;
    }
}
