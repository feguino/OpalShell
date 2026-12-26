using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>What an app wants the user to know.</summary>
/// <param name="Count">Unread messages, or 0 if the app doesn't say.</param>
/// <param name="Attention">It has asked for attention and hasn't been looked at since.</param>
public readonly partial record struct Badge(int Count, bool Attention)
{
    // The title of a browser window is about the page in it, so a count there isn't the browser's.
    static readonly HashSet<string> browsers = new(["chrome", "msedge", "firefox", "308046B0AF4A39CB", "brave", "opera", "vivaldi"], StringComparer.OrdinalIgnoreCase);

    public bool Any => Count > 0 || Attention;
    /// <summary>Empty for a plain dot.</summary>
    public string Text => Count > 99 ? "99+" : Count > 0 ? Count.ToString() : "";

    /// <summary>The unread count that some apps put in their window's title: "(3) Discord" or "Telegram (3)".</summary>
    /// <param name="app">The app, written like a pin.</param>
    /// <param name="name">The app's name. A number at the end only counts right after it: "Report (2)" is a document.</param>
    public static int CountIn(string title, string app, string name)
    {
        if (browsers.Contains(IconSet.AppName(app))) return 0;
        Match m = AtStart().Match(title);
        if (!m.Success) m = AtEnd().Match(title) is { Success: true } end && end.Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase) ? end : Match.Empty;
        return m.Success ? int.Parse(m.Groups["count"].Value) : 0;
    }

    [GeneratedRegex(@"^\((?<count>[0-9]{1,3})\+?\) \S")] private static partial Regex AtStart(); // a longer number is a year or an ID
    [GeneratedRegex(@"^(?<name>.+) \((?<count>[0-9]{1,3})\+?\)$")] private static partial Regex AtEnd();
}
