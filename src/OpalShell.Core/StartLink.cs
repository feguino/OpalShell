namespace OpalShell.Core;

public static class StartLink
{
    /// <summary>
    /// The program whose windows belong to a Start menu entry, or null when that is not certain. Entries with arguments
    /// are left out: many share one program, such as the developer prompts, which all start cmd.exe.
    /// </summary>
    public static string? Program(string? path, string? arguments)
    {
        if (path == null || !Path.IsPathFullyQualified(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        string rest = arguments?.Trim() ?? "";
        // Chrome and Edge only note here that they were started from the Start menu.
        bool plain = rest.Length == 0 || (rest.StartsWith("--source-shortcut-location=", StringComparison.Ordinal) && !rest.Contains(' '));
        return plain ? path : null;
    }
}
