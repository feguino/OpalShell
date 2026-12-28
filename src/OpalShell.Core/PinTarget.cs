namespace OpalShell.Core;

/// <summary>What a pin points to: an app, a web link, the Recycle Bin, the launcher, a separator, or any other file or folder.</summary>
public static class PinTarget
{
    const string AppsFolder = @"shell:AppsFolder\";

    public const string RecycleBin = "shell:RecycleBinFolder";
    public static bool IsBin(string target) => target.Equals(RecycleBin, StringComparison.OrdinalIgnoreCase);

    /// <summary>The button that opens the app launcher. OpalShell's own name; Windows doesn't know it.</summary>
    public const string Launcher = "opalshell:launcher";
    public static bool IsLauncher(string target) => target.Equals(Launcher, StringComparison.OrdinalIgnoreCase);

    /// <summary>A thin line between two pins. Each has a number of its own, because no two pins are the same.</summary>
    const string Separator = "opalshell:separator:";
    public static bool IsSeparator(string target) => target.StartsWith(Separator, StringComparison.OrdinalIgnoreCase) && target.Length > Separator.Length && target[Separator.Length..].All(char.IsAsciiDigit);

    /// <summary>One that is not among these pins yet.</summary>
    public static string NewSeparator(IReadOnlyList<string> pins)
    {
        for (int n = 1; ; n++)
            if (Separator + n is var target && !pins.Contains(target, StringComparer.OrdinalIgnoreCase)) return target;
    }

    public static bool IsApp(string target) => target.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase)
        || (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !IsLink(target));

    /// <summary>An ordinary web address. One with a name or password in it is refused: it can pretend to be another site.</summary>
    public static bool IsLink(string target) => Parse(target) != null;

    /// <summary>The web address in some copied text, or null.</summary>
    public static string? FindLink(string? text) => text?.Trim() is { } link && IsLink(link) ? link : null;

    /// <summary>"example.com/page", without the parts nobody reads.</summary>
    public static string LinkName(string link)
    {
        if (Parse(link) is not { } uri) return link;
        string host = uri.IdnHost; // look-alike letters from other alphabets show as "xn--..."
        string path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
        return host + (uri.IsDefaultPort ? "" : $":{uri.Port}") + (path.Any(Foreign.Misleads) ? uri.AbsolutePath : path).TrimEnd('/');
    }

    static Uri? Parse(string text) =>
        text.Length <= 2000 && !text.Any(c => c <= ' ' || c is '"' or '<' or '>' or '\\') && Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme is "https" or "http") && uri.UserInfo == "" && HasHost(uri) ? uri : null;

    static bool HasHost(Uri uri)
    {
        try { return uri.IdnHost != ""; }
        catch (UriFormatException) { return false; } // .NET finds out only now that no website can have this name
    }
}
