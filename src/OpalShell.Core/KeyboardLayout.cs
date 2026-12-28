using System.Globalization;

namespace OpalShell.Core;

/// <summary>A keyboard the user has added to Windows.</summary>
/// <param name="Handle">Windows' number for it.</param>
/// <param name="Language">Its language, such as "es-MX", or "" if Windows doesn't say.</param>
/// <param name="Name">The arrangement of its keys, such as "Latin American".</param>
public sealed record KeyboardLayout(nint Handle, string Language, string Name)
{
    /// <summary>The language, in that language, and the keyboard: "Español (México), Latin American".</summary>
    public string FullName => Below == "" ? Title : $"{Title}, {Below}";

    /// <summary>The language, in that language, or the keyboard if Windows doesn't say.</summary>
    public string Title => Culture(Language) is { } culture ? Titled(culture) : Name;
    /// <summary>The keyboard, if Title doesn't say it already.</summary>
    public string Below => Culture(Language) == null ? "" : Name;

    /// <summary>What the menu bar shows for each: "ES", or "ES-MX" when another one has the same language for another region.</summary>
    public static IReadOnlyList<string> Codes(IReadOnlyList<KeyboardLayout> layouts)
    {
        List<string> plain = layouts.Select(l => Part(l, 0)).ToList();
        return layouts.Select((l, i) => layouts.Where((o, j) => plain[j] == plain[i] && !Same(o, l)).Any() && Part(l, -1) is { Length: 2 } region ? $"{plain[i]}-{region}" : plain[i]).ToList();

        static bool Same(KeyboardLayout a, KeyboardLayout b) => a.Language.Equals(b.Language, StringComparison.OrdinalIgnoreCase);
    }

    static string Part(KeyboardLayout layout, int which)
    {
        string[] parts = layout.Language.Split('-');
        string part = which == 0 ? parts[0] : parts[^1];
        return part != "" ? part.ToUpperInvariant() : layout.Name.Length > 3 ? layout.Name[..3].ToUpperInvariant() : layout.Name.ToUpperInvariant();
    }

    static string Titled(CultureInfo culture) => culture.NativeName is { Length: > 0 } name ? culture.TextInfo.ToUpper(name[0]) + name[1..] : culture.Name;

    static CultureInfo? Culture(string language)
    {
        if (language == "") return null;
        try { return CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { return null; } // the name of the keyboard has to do
    }
}
