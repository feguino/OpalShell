namespace OpalShell.Core;

/// <summary>A notification of another program.</summary>
/// <param name="App">Who sent it. Empty if Windows doesn't say.</param>
/// <param name="Target">The app, to open it and for its icon, or null if it isn't in the Start menu.</param>
public sealed record Notice(uint Id, string App, string Title, string Body, string? Target, DateTimeOffset At)
{
    /// <summary>Windows can tell late, for example after the PC has slept. By then it is old news.</summary>
    static readonly TimeSpan fresh = TimeSpan.FromSeconds(30);

    /// <summary>On one line.</summary>
    public string Text => Title == "" || Body == "" ? Title + Body : $"{Title} \u00B7 {Body}";

    /// <param name="texts">As the program wrote them: a title, and what comes below it.</param>
    /// <returns>Null if there is nothing to read in it.</returns>
    public static Notice? From(uint id, string? app, IEnumerable<string?> texts, string? target, DateTimeOffset at)
    {
        List<string> lines = texts.Select(t => Foreign.Name(t?.ReplaceLineEndings(" "), 600)).Where(t => t != "").ToList();
        return lines.Count == 0 ? null : new(id, Foreign.Name(app, 100), lines[0], string.Join(" ", lines.Skip(1)), target, at);
    }

    /// <summary>The latest of those that weren't there before, or null.</summary>
    /// <param name="seen">The numbers of the earlier ones.</param>
    public static (uint Id, DateTimeOffset At)? Latest(IEnumerable<(uint Id, DateTimeOffset At)> all, IReadOnlySet<uint> seen, DateTimeOffset now) =>
        all.Where(n => !seen.Contains(n.Id) && now - n.At < fresh).OrderByDescending(n => n.At).ThenByDescending(n => n.Id).Cast<(uint, DateTimeOffset)?>().FirstOrDefault();
}
