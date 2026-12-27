namespace OpalShell.Core;

/// <summary>An app the user can open. Target is written like a pin.</summary>
/// <param name="Program">The program it starts, if that is certain. See StartLink.</param>
/// <param name="File">Where it is on the disk, or null for a Store app.</param>
/// <param name="Elevates">Whether Windows can run it as administrator.</param>
public sealed record InstalledApp(string Target, string Name, string? Program = null, string? File = null, bool Elevates = false)
{
    // What installers also put in the Start menu.
    static readonly string[] documents = [".chm", ".doc", ".docx", ".hlp", ".htm", ".html", ".ini", ".log", ".md", ".mht", ".pdf", ".rtf", ".txt", ".url", ".xml", ".xps"];
    static readonly string[] pages = ["http:", "https:", "file:"];

    /// <summary>Whether a Start menu entry is an app, and not a manual, a website or an uninstaller.</summary>
    /// <param name="id">Its Start menu ID. For a web link, that is the address.</param>
    /// <param name="opens">What it opens, or null for a Store app.</param>
    public static bool IsApp(string id, string? opens, string? arguments)
    {
        opens ??= "";
        arguments ??= "";
        if (pages.Any(p => Starts(id, p) || Starts(opens, p))) return false; // but not "steam:", which starts a game
        if (documents.Contains(Path.GetExtension(opens), StringComparer.OrdinalIgnoreCase)) return false;

        string program = Path.GetFileNameWithoutExtension(opens).TrimEnd("0123456789".ToCharArray());
        if (Is(program, "unins") || Is(program, "uninst") || Is(program, "uninstall") || Is(program, "uninstaller")) return false;
        return !arguments.Split(' ').Any(a => a.Length > 1 && a[0] is '-' or '/' && (Is(a.TrimStart('-', '/'), "uninstall") || Is(program, "msiexec") && Starts(a[1..], "x")));
    }

    /// <summary>In the order of the user's language, each app once.</summary>
    public static List<InstalledApp> Sort(IEnumerable<InstalledApp> apps) =>
        [.. apps.DistinctBy(a => a.Target, StringComparer.OrdinalIgnoreCase).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Target, StringComparer.OrdinalIgnoreCase)];

    static bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    static bool Starts(string a, string b) => a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
}
