using System.Runtime.InteropServices;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>The font of what OpalShell draws itself. Menus and tooltips are drawn by Windows, in its own font.</summary>
public static class TextFont
{
    static readonly HashSet<string> loaded = [];

    /// <summary>Uses it for everything drawn from now on. No other program sees it, and nothing is installed.</summary>
    /// <param name="folder">Where the font files are.</param>
    /// <returns>False if it isn't there. Instead of an installed one, the default is used; instead of that, Windows' own.</returns>
    public static bool Use(AppFont font, string folder)
    {
        if (font.IsInstalled)
        {
            bool there = Exists(font.Family!);
            if (there) Gdi.UseFont(Exists(font.Family + " Medium") ? font.Family + " Medium" : font.Family, Exists(font.Family + " SemiBold") ? font.Family + " SemiBold" : font.Family);
            else Use(AppFont.Find(AppFont.Default), folder);
            return there;
        }
        bool usable = font.Family == null || Load("Medium");
        if (usable && font.Family != null) Gdi.UseFont(font.Family + " Medium", Load("SemiBold") ? font.Family + " SemiBold" : null); // GDI knows each weight as a family of its own
        else Gdi.UseFont(null);
        return usable;

        bool Load(string weight)
        {
            string file = Path.Combine(folder, $"{font.Files}-{weight}.ttf");
            if (loaded.Contains(file)) return true;
            if (AddFontResourceExW(file, 0x10, 0) == 0) return false; // FR_PRIVATE
            return loaded.Add(file);
        }
    }

    /// <summary>Whether Windows has a font family with this name, and its lines fit the menu bar. Those of some fonts, for formulas, are six times as high as the letters.</summary>
    public static unsafe bool Exists(string family)
    {
        if (family.Length is 0 or > 31) return false; // Windows' limit
        var wanted = new LOGFONT { Characters = 1 }; // any
        family.CopyTo(new Span<char>(wanted.Face, 31));
        int fits = 0;
        nint dc = Gdi.CreateCompatibleDC(0);
        EnumFontFamiliesExW(dc, wanted, &Found, (nint)(&fits), 0);
        Gdi.DeleteDC(dc);
        return fits != 0;
    }

    [UnmanagedCallersOnly]
    static unsafe int Found(nint font, int* measures, uint type, nint fits)
    {
        int line = measures[0], extra = measures[3]; // of a TEXTMETRIC: its height, and the part that is not letters
        *(int*)fits = line <= (line - extra) * 2 ? 1 : 0;
        return 0; // one is enough
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    unsafe struct LOGFONT { public int Height, Width, Escapement, Orientation, Weight; public byte Italic, Underline, StrikeOut, Characters, Precision, Clip, Quality, Pitch; public fixed char Face[32]; }

    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern unsafe int EnumFontFamiliesExW(nint dc, in LOGFONT font, delegate* unmanaged<nint, int*, uint, nint, int> found, nint data, uint flags);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] static extern int AddFontResourceExW(string file, uint flags, nint reserved);
}
