using System.Text.Json.Serialization;

namespace OpalShell.Core;

/// <summary>An app pinned in the launcher, or a folder of them.</summary>
/// <param name="Name">The folder's name. Null for a single app.</param>
/// <param name="Apps">Their targets. Some may not be installed any more; they are back in their place if they return.</param>
public sealed record LauncherPin([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name, IReadOnlyList<string> Apps)
{
    [JsonIgnore] public bool IsFolder => Name != null;
    /// <summary>Stands for it among the launcher's items. An app is in one place only, so this is unique.</summary>
    [JsonIgnore] public string Target => IsFolder ? @"opalshell:folder\" + Apps[0] : Apps[0];
}

/// <summary>One place in the launcher's grid: an app, or a folder with the installed apps in it.</summary>
public sealed record LauncherItem(string Target, string Name, InstalledApp? App, LauncherPin? Folder, IReadOnlyList<InstalledApp> Inside)
{
    public LauncherItem(InstalledApp app) : this(app.Target, app.Name, app, null, []) { }
}

/// <summary>
/// What is pinned in the launcher, in the user's order. Each change gives a new list. An app is never in two places, and no
/// folder is empty.
/// </summary>
public sealed class LauncherPins
{
    public static string NewName => Words.Of("launcher.newFolder");
    public const int LongestName = 40;
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;

    public IReadOnlyList<LauncherPin> List { get; }
    public IEnumerable<LauncherPin> Folders => List.Where(p => p.IsFolder);

    LauncherPins(IEnumerable<LauncherPin> list) => List = list.Where(p => p.Apps.Count > 0).ToList();

    /// <summary>From the settings file, which may have been edited by hand.</summary>
    public static LauncherPins From(IEnumerable<LauncherPin?>? saved)
    {
        var seen = new HashSet<string>(Same);
        return new((saved ?? []).OfType<LauncherPin>().Select(p =>
        {
            List<string> apps = (p.Apps ?? []).Where(a => !string.IsNullOrWhiteSpace(a) && seen.Add(a)).ToList();
            return new LauncherPin(p.Name == null && apps.Count < 2 ? null : Tidy(p.Name) ?? NewName, apps);
        }));
    }

    /// <summary>A name that can be shown, or null if nothing is left of it.</summary>
    static string? Tidy(string? name)
    {
        name = new string((name ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (name.Length > LongestName) name = name[..(char.IsHighSurrogate(name[LongestName - 1]) ? LongestName - 1 : LongestName)].TrimEnd();
        return name == "" ? null : name;
    }

    public bool Has(string app) => List.Any(p => p.Apps.Contains(app, Same));

    /// <summary>The folder an app is in, or null.</summary>
    public LauncherPin? FolderOf(string app) => Folders.FirstOrDefault(f => f.Apps.Contains(app, Same));

    /// <summary>What the grid shows. Apps that aren't installed are left out, and so are folders without any that are.</summary>
    /// <param name="apps">All installed apps, in order.</param>
    public IReadOnlyList<LauncherItem> Arrange(IReadOnlyList<InstalledApp> apps)
    {
        var installed = apps.ToDictionary(a => a.Target, Same);
        var items = new List<LauncherItem>();
        foreach (LauncherPin pin in List)
            if (!pin.IsFolder) { if (installed.TryGetValue(pin.Apps[0], out InstalledApp? app)) items.Add(new(app)); }
            else if (Inside(pin, apps) is { Count: > 0 } inside) items.Add(new(pin.Target, pin.Name!, null, pin, inside));
        return items;
    }

    /// <summary>The installed apps of a folder, in the order of all apps.</summary>
    public static IReadOnlyList<InstalledApp> Inside(LauncherPin folder, IReadOnlyList<InstalledApp> apps)
    {
        var inside = folder.Apps.ToHashSet(Same);
        return apps.Where(a => inside.Contains(a.Target)).ToList();
    }

    /// <summary>Pins an app after the others, unless it is there already.</summary>
    public LauncherPins Pin(string app) => Has(app) ? this : new(List.Append(new(null, [app])));

    /// <summary>Takes an app away, also out of a folder. A folder goes with its last app.</summary>
    public LauncherPins Unpin(string app) => Has(app) ? new(Without([app])) : this;

    /// <summary>Moves an app or a folder, given by its target.</summary>
    /// <param name="before">The target it goes in front of, or null for the end.</param>
    public LauncherPins Move(string target, string? before)
    {
        if (Same.Equals(target, before) || List.FirstOrDefault(p => Same.Equals(p.Target, target)) is not { } moved) return this;
        List<LauncherPin> rest = List.Where(p => p != moved).ToList();
        int at = rest.FindIndex(p => Same.Equals(p.Target, before));
        rest.Insert(at < 0 ? rest.Count : at, moved);
        return new(rest);
    }

    /// <summary>Makes a folder of these apps, in the place of the first one, or at the end if that isn't pinned.</summary>
    public (LauncherPins Pins, LauncherPin Made) CreateFolder(params IReadOnlyList<string> apps)
    {
        var made = new LauncherPin(NewName, apps.Distinct(Same).ToList());
        bool placed = false;
        var list = new List<LauncherPin>();
        foreach (var (old, left) in List.Zip(Without(apps)))
        {
            if (left.Apps.Count > 0) list.Add(left);
            if (!old.Apps.Contains(apps[0], Same)) continue;
            list.Add(made);
            placed = true;
        }
        if (!placed) list.Add(made);
        return (new(list), made);
    }

    /// <summary>Puts an app in a folder, taking it from any other place.</summary>
    public (LauncherPins Pins, LauncherPin Changed) Add(LauncherPin folder, string app)
    {
        if (folder.Apps.Contains(app, Same)) return (this, folder);
        LauncherPin changed = folder with { Apps = [.. folder.Apps, app] };
        return (new(Without([app]).Select(p => p.IsFolder && p.Apps.SequenceEqual(folder.Apps) ? changed : p)), changed);
    }

    /// <summary>Takes an app out of its folder and pins it behind that.</summary>
    public LauncherPins TakeOut(string app)
    {
        if (FolderOf(app) is not { } folder) return this;
        return new(List.Zip(Without([app])).SelectMany(p => p.First == folder ? new[] { p.Second, new(null, [app]) } : [p.Second]));
    }

    /// <summary>An empty name changes nothing.</summary>
    public (LauncherPins Pins, LauncherPin Changed) Rename(LauncherPin folder, string name)
    {
        LauncherPin changed = folder with { Name = Tidy(name) ?? folder.Name };
        return (new(List.Select(p => p.Target == folder.Target ? changed : p)), changed);
    }

    /// <summary>Replaces a folder with its apps.</summary>
    public LauncherPins Ungroup(LauncherPin folder) =>
        new(List.SelectMany(p => p.Target == folder.Target ? p.Apps.Select(a => new LauncherPin(null, [a])) : [p]));

    /// <summary>As many as before; some may be empty now.</summary>
    IEnumerable<LauncherPin> Without(IReadOnlyList<string> apps) =>
        List.Select(p => p.Apps.Any(a => apps.Contains(a, Same)) ? p with { Apps = p.Apps.Where(a => !apps.Contains(a, Same)).ToList() } : p);
}
