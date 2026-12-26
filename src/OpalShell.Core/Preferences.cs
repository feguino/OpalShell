namespace OpalShell.Core;

/// <summary>The user's current choices, saved as they change.</summary>
public sealed class Preferences
{
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    readonly string folder, file;
    readonly Action<string> log;
    readonly ThemeStore themes;
    Dictionary<string, string> written = []; // full path -> as written, so "%ProgramFiles%" stays as it is

    public string ThemeId { get; private set; }
    public Theme Theme { get; private set; }
    public bool Previews { get; private set; }
    /// <summary>Full paths, without variables.</summary>
    public IReadOnlyList<string> Pins { get; private set; } = [];
    public IReadOnlyList<ThemeEntry> Themes => themes.List();
    /// <summary>What was in use before the last import, as a profile.</summary>
    public string BackupFile => Path.Combine(folder, "before-import.json");

    public Preferences(string folder, string bundledThemes, Action<string> log)
    {
        (this.folder, this.log) = (folder, log);
        file = Path.Combine(folder, "settings.json");
        themes = new ThemeStore(bundledThemes, Path.Combine(folder, "themes"), log);
        Settings settings = Settings.Load(file, log);
        Remember(settings.Pins);
        Previews = settings.Previews;
        ThemeId = settings.Theme;
        Theme = themes.TryLoad(ThemeId) ?? new Theme();
    }

    public void SavePins(IEnumerable<string> pins)
    {
        Pins = pins.ToList();
        Save(s => s with { Pins = Written.ToList() });
    }

    /// <summary>Switches theme, reading its file again even if it is already the current one.</summary>
    public bool UseTheme(string id)
    {
        if (themes.TryLoad(id) is not { } theme) return false;
        (ThemeId, Theme) = (id, theme);
        Save(s => s with { Theme = id });
        return true;
    }

    public void SetPreviews(bool on)
    {
        Previews = on;
        Save(s => s with { Previews = on });
    }

    public void Export(string path) => File.WriteAllText(path, Profile.Create(Written, Theme).ToJson());

    /// <summary>The profile's pins that can be used on this PC, and those that can't.</summary>
    public static (IReadOnlyList<string> Usable, IReadOnlyList<string> Skipped) Check(Profile profile)
    {
        var usable = profile.Pins.ToLookup(p => Profile.Allowed(p)
            && (p.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) || File.Exists(Environment.ExpandEnvironmentVariables(p))));
        return (usable[true].ToList(), usable[false].ToList());
    }

    /// <summary>Replaces the pins and theme, after saving the current ones to <see cref="BackupFile"/>.</summary>
    public void Import(Profile profile)
    {
        Export(BackupFile);
        string id = themes.Add(profile.Theme!);
        Remember(Check(profile).Usable);
        (ThemeId, Theme) = (id, profile.Theme!);
        Save(s => s with { Pins = Written.ToList(), Theme = id });
    }

    IEnumerable<string> Written => Pins.Select(p => written.GetValueOrDefault(p, p));

    void Remember(IEnumerable<string> pins)
    {
        written = pins.DistinctBy(Environment.ExpandEnvironmentVariables, Same).ToDictionary(Environment.ExpandEnvironmentVariables, Same);
        Pins = written.Keys.ToList();
    }

    void Save(Func<Settings, Settings> change) => Settings.Change(file, change, log);
}
