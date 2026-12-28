using System.Text.Json;

namespace OpalShell.Core;

/// <summary>Where the color of the active app, sliders, switches and what is selected comes from: one of these, or a color such as "#0078D4".</summary>
public static class Accent
{
    public const string FromTheme = "theme", FromWindows = "windows";

    /// <summary>The user's own color, or null if it comes from elsewhere.</summary>
    public static Argb? Color(string accent)
    {
        if (!accent.StartsWith('#')) return null;
        try { return Argb.Parse(accent) with { A = 255 }; }
        catch (JsonException) { return null; }
    }

    public static string Of(Argb color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>What can't be used stands for the theme's own.</summary>
    internal static string Clean(string accent) =>
        Color(accent) is { } color ? Of(color) : accent.Equals(FromWindows, StringComparison.OrdinalIgnoreCase) ? FromWindows : FromTheme;
}
