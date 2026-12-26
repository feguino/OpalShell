using System.Runtime.InteropServices;

namespace OpalShell.Platform;

/// <summary>Puts symbols beside the choices of a Windows menu.</summary>
public static class MenuIcon
{
    /// <param name="glyph">A letter of Windows' own icon font.</param>
    /// <returns>Delete it with <see cref="Free"/> after the menu.</returns>
    public static nint Set(nint menu, int id, string glyph, double scale)
    {
        uint colour = GetSysColor(7); // COLOR_MENUTEXT
        IconImage image = TextImage.Draw(glyph, (int)Math.Round(16 * scale), (int)Math.Round(32 * scale), (byte)colour, (byte)(colour >> 8), (byte)(colour >> 16), "Segoe Fluent Icons");
        nint bitmap = TextImage.Bitmap(image.Width, image.Height, out nint bits);
        if (bitmap == 0) return 0;
        Marshal.Copy(image.Pixels, 0, bits, image.Pixels.Length);
        SetMenuItemInfoW(menu, (uint)id, false, new MenuItem { Size = Marshal.SizeOf<MenuItem>(), Mask = 0x80, Bitmap = bitmap }); // MIIM_BITMAP
        return bitmap;
    }

    public static void Free(nint icon) { if (icon != 0) Gdi.DeleteObject(icon); }

    [StructLayout(LayoutKind.Sequential)]
    struct MenuItem { public int Size, Mask, Type, State, Id; public nint SubMenu, Checked, Unchecked, Data, Text; public int Length; public nint Bitmap; }

    [DllImport("user32")] static extern uint GetSysColor(int index);
    [DllImport("user32")] static extern bool SetMenuItemInfoW(nint menu, uint id, bool byPosition, in MenuItem item);
}
