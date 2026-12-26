using System.Text.Json;

namespace OpalShell.Core;

/// <summary>A theme's id is its file name without ".json".</summary>
public readonly record struct ThemeEntry(string Id, string Name)
{
    public override string ToString() => Name; // what a screen reader says
}

/// <summary>Themes that come with OpalShell, plus the user's own. A user's theme replaces a bundled one with the same id.</summary>
public sealed class ThemeStore(string bundled, string user, Action<string> log)
{
    public IReadOnlyList<ThemeEntry> List() => new[] { bundled, user }.Where(Directory.Exists)
        .SelectMany(folder => Directory.EnumerateFiles(folder, "*.json"))
        .Select(file => Path.GetFileNameWithoutExtension(file)).Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(id => (Id: id, Theme: TryLoad(id))).Where(t => t.Theme != null)
        .Select(t => new ThemeEntry(t.Id, t.Theme!.Name))
        .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Null, with a line in the log, if the theme is missing or can't be understood.</summary>
    public Theme? TryLoad(string id)
    {
        try { return Theme.Parse(File.ReadAllText(Find(id))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"theme {id}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Adds a theme to the user's own without replacing any: a different theme with the same name gets a number.</summary>
    /// <returns>The theme's id. If the same theme is already there, that one's.</returns>
    public string Add(Theme theme)
    {
        string slug = string.Join('-', new string(theme.Name.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (slug == "") slug = "theme";
        for (int n = 1; ; n++)
        {
            string id = n == 1 ? slug : $"{slug}-{n}";
            string json = (n == 1 ? theme : theme with { Name = $"{theme.Name} {n}" }).ToJson();
            if (File.Exists(Find(id)))
            {
                if (TryLoad(id)?.ToJson() == json) return id;
                continue;
            }
            Directory.CreateDirectory(user);
            File.WriteAllText(Path.Combine(user, id + ".json"), json);
            return id;
        }
    }

    string Find(string id)
    {
        string file = Path.GetFileName(id) + ".json"; // never outside the two folders
        string own = Path.Combine(user, file);
        return File.Exists(own) ? own : Path.Combine(bundled, file);
    }
}
