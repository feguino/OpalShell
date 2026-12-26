using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>A group of apps in the launcher.</summary>
/// <param name="Apps">Their targets. Some may not be installed any more; they are back in the folder if they return.</param>
public sealed record AppFolder(string Name, IReadOnlyList<string> Apps)
{
    /// <summary>Stands for the folder among the launcher's items. An app is in one folder only, so this is unique.</summary>
    [JsonIgnore] public string Target => @"opalshell:folder\" + Apps[0];
}

/// <summary>One place in the launcher's grid: an app, or a folder with the installed apps in it.</summary>
public sealed record LauncherItem(string Target, string Name, InstalledApp? App, AppFolder? Folder, IReadOnlyList<InstalledApp> Inside)
{
    public LauncherItem(InstalledApp app) : this(app.Target, app.Name, app, null, []) { }
}

/// <summary>The launcher's folders. Each change gives a new list. An app is never in two folders, and no folder is empty.</summary>
public sealed class AppFolders
{
    public const string NewName = "New folder";
    public const int LongestName = 40;
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    public IReadOnlyList<AppFolder> List { get; }

    AppFolders(IEnumerable<AppFolder> list) => List = list.Where(f => f.Apps.Count > 0).ToList();

    /// <summary>From the settings file, which may have been edited by hand.</summary>
    public static AppFolders From(IEnumerable<AppFolder?>? saved)
    {
        var seen = new HashSet<string>(Same);
        return new((saved ?? []).OfType<AppFolder>().Select(f =>
            new AppFolder(Tidy(f.Name) ?? NewName, (f.Apps ?? []).Where(a => !string.IsNullOrWhiteSpace(a) && seen.Add(a)).ToList())));
    }

    /// <summary>A name that can be shown, or null if nothing is left of it.</summary>
    static string? Tidy(string? name)
    {
        name = new string((name ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (name.Length > LongestName) name = name[..(char.IsHighSurrogate(name[LongestName - 1]) ? LongestName - 1 : LongestName)].TrimEnd();
        return name == "" ? null : name;
    }

    /// <summary>The folder an app is in, or null.</summary>
    public AppFolder? Of(string app) => List.FirstOrDefault(f => f.Apps.Contains(app, Same));

    /// <summary>What the grid shows: first the folders, then the apps that are in none. A folder without installed apps is left out.</summary>
    /// <param name="apps">All installed apps, in order.</param>
    public IReadOnlyList<LauncherItem> Arrange(IReadOnlyList<InstalledApp> apps)
    {
        var filed = List.SelectMany(f => f.Apps).ToHashSet(Same);
        return List.Select(f => new LauncherItem(f.Target, f.Name, null, f, Inside(f, apps))).Where(i => i.Inside.Count > 0)
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Concat(apps.Where(a => !filed.Contains(a.Target)).Select(a => new LauncherItem(a))).ToList();
    }

    /// <summary>The installed apps of a folder, in the order of all apps.</summary>
    public static IReadOnlyList<InstalledApp> Inside(AppFolder folder, IReadOnlyList<InstalledApp> apps)
    {
        var inside = folder.Apps.ToHashSet(Same);
        return apps.Where(a => inside.Contains(a.Target)).ToList();
    }

    /// <summary>Makes a folder of these apps, taking them out of any other.</summary>
    public (AppFolders Folders, AppFolder Made) Create(params IReadOnlyList<string> apps)
    {
        var made = new AppFolder(NewName, apps.Distinct(Same).ToList());
        return (new(Without(apps).Append(made)), made);
    }

    /// <summary>Puts an app in a folder, taking it out of any other.</summary>
    public (AppFolders Folders, AppFolder Changed) Add(AppFolder folder, string app)
    {
        if (folder.Apps.Contains(app, Same)) return (this, folder);
        AppFolder changed = folder with { Apps = [.. folder.Apps, app] };
        return (new(Without([app]).Select(f => f.Apps.SequenceEqual(folder.Apps) ? changed : f)), changed);
    }

    /// <summary>Takes an app out of its folder. A folder goes with its last app.</summary>
    /// <returns>Also what is left of the folder, or null.</returns>
    public (AppFolders Folders, AppFolder? Left) Remove(string app)
    {
        if (Of(app) is not { } folder) return (this, null);
        var folders = new AppFolders(Without([app]));
        return (folders, folder.Apps.FirstOrDefault(a => !Same.Equals(a, app)) is { } other ? folders.Of(other) : null);
    }

    /// <summary>An empty name changes nothing.</summary>
    public (AppFolders Folders, AppFolder Changed) Rename(AppFolder folder, string name)
    {
        AppFolder changed = folder with { Name = Tidy(name) ?? folder.Name };
        return (new(List.Select(f => f.Target == folder.Target ? changed : f)), changed);
    }

    /// <summary>Removes a folder. Its apps are on their own again.</summary>
    public AppFolders Ungroup(AppFolder folder) => new(List.Where(f => f.Target != folder.Target));

    IEnumerable<AppFolder> Without(IReadOnlyList<string> apps) =>
        List.Select(f => f.Apps.Any(a => apps.Contains(a, Same)) ? f with { Apps = f.Apps.Where(a => !apps.Contains(a, Same)).ToList() } : f);
}
