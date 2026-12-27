using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>The font of what OpalShell draws itself. Menus and tooltips are drawn by Windows, in its own font.</summary>
public static class TextFont
{
    static readonly HashSet<string> loaded = [];

    /// <summary>Uses it for everything drawn from now on. No other program sees it, and nothing is installed.</summary>
    /// <param name="folder">Where the font files are.</param>
    /// <returns>False if it isn't there; Windows' own is used instead.</returns>
    public static bool Use(AppFont font, string folder)
    {
        string file = Path.Combine(folder, font.Files + "-Medium.ttf");
        bool usable = font.Family == null || loaded.Contains(file) || AddFontResourceExW(file, 0x10, 0) > 0; // FR_PRIVATE
        if (font.Family != null && usable) loaded.Add(file);
        Gdi.UseFont(usable && font.Family != null ? font.Family + " Medium" : null); // GDI knows each weight as a family of its own
        return usable;
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int AddFontResourceExW(string file, uint flags, nint reserved);
}
