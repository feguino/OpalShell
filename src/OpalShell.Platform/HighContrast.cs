using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Windows' contrast themes, for people who need strong colours to read.</summary>
public static class HighContrast
{
    /// <summary>The user's contrast colours, or null when no contrast theme is on.</summary>
    public static (Argb Back, Argb Text, Argb Highlight)? Colours
    {
        get
        {
            var info = new HIGHCONTRAST { Size = Marshal.SizeOf<HIGHCONTRAST>() };
            if (!SystemParametersInfoW(0x42, info.Size, ref info, 0) || (info.Flags & 1) == 0) return null; // SPI_GETHIGHCONTRAST
            return (Colour(5), Colour(8), Colour(13)); // COLOR_WINDOW, COLOR_WINDOWTEXT, COLOR_HIGHLIGHT
        }
    }

    static Argb Colour(int index)
    {
        uint c = GetSysColor(index);
        return new(255, (byte)c, (byte)(c >> 8), (byte)(c >> 16));
    }

    [StructLayout(LayoutKind.Sequential)] struct HIGHCONTRAST { public int Size; public uint Flags; public nint Scheme; }
    [DllImport("user32")] static extern bool SystemParametersInfoW(uint action, int size, ref HIGHCONTRAST info, uint flags);
    [DllImport("user32")] static extern uint GetSysColor(int index);
}
