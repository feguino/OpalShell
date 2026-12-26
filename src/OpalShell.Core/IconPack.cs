using System.Text.Json;

namespace OpalShell.Core;

/// <summary>What "pack.json" says about a folder of images. Only the name is needed.</summary>
public sealed record IconPack
{
    public const string FileName = "pack.json";
    const int MaxBytes = 1 << 20, MaxName = 60;

    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Licence { get; set; } = "";
    /// <summary>An image's name, and the apps it is for besides the one it is named after.</summary>
    public IReadOnlyDictionary<string, string[]?> Apps { get; set; } = new Dictionary<string, string[]?>();

    /// <summary>Null if the folder has no pack.json, or, with a line in the log, one that can't be understood.</summary>
    public static IconPack? TryRead(string folder, Action<string> log)
    {
        string file = Path.Combine(folder, FileName);
        try
        {
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > MaxBytes) throw new JsonException("The file is too large.");
            IconPack pack = JsonSerializer.Deserialize(File.ReadAllText(file), Json.Default.IconPack) ?? throw new JsonException("The file is empty.");
            string name = new string((pack.Name ?? "").Where(c => !char.IsControl(c)).Take(MaxName).ToArray()).Trim();
            return pack with { Name = name == "" ? Path.GetFileName(folder) : name, Apps = pack.Apps ?? new Dictionary<string, string[]?>() };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log($"{file}: {ex.Message}");
            return null;
        }
    }
}

/// <summary>A pack's id is the name of its folder.</summary>
public readonly record struct IconPackEntry(string Id, string Name)
{
    public override string ToString() => Name; // what a screen reader says
}

/// <summary>
/// The icon packs that come with OpalShell, plus the user's own: each is a folder with a pack.json. A user's pack replaces a
/// bundled one with the same id. Images directly in the user's folder belong to no pack, and come before those of any.
/// </summary>
public sealed class IconPackStore(string bundled, string user, Action<string> log)
{
    public const string Default = "opalshell";
    const string HelpFile = "how-to.txt";

    readonly Lazy<IReadOnlyDictionary<string, string[]>> names = new(() => IconSet.ReadNames(Path.Combine(bundled, "names.json"), log));

    /// <summary>Where the user's packs are. It may not exist yet.</summary>
    public string UserFolder => user;

    public IReadOnlyList<IconPackEntry> List() => new[] { user, bundled }.Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories)
        .Select(folder => (Id: Path.GetFileName(folder), Pack: IconPack.TryRead(folder, log))).Where(p => p.Pack != null)
        .DistinctBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(p => new IconPackEntry(p.Id, p.Pack!.Name))
        .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>The images of a pack. If it is gone, those that come with OpalShell. Null for "", which means apps' own icons.</summary>
    public IconSet? Open(string id)
    {
        if (id == "") return null;
        if (Find(id) is not { } folder)
        {
            log($"icon pack {id} is missing");
            folder = Find(Default) ?? Path.Combine(bundled, Default);
        }
        return new IconSet([user, folder], names.Value, log);
    }

    /// <summary>The pack that <see cref="Open"/> uses for an id.</summary>
    public string InUse(string id) => id == "" || Find(id) != null ? id : Default;

    /// <summary>Makes a folder for a new pack, with instructions. It has no images yet, so nothing changes until the user chooses it.</summary>
    /// <param name="pins">The apps whose names the instructions list.</param>
    /// <returns>The folder.</returns>
    public string Create(IEnumerable<string> pins)
    {
        IEnumerable<string> images = pins.Select(IconSet.AppName).Where(a => a != "").Select(a => names.Value.TryGetValue(a, out string[]? group) ? group[0] : a)
            .Append(IconSet.Launcher).Append(IconSet.EmptyBin).Append(IconSet.FullBin).Distinct(StringComparer.OrdinalIgnoreCase);
        for (int n = 1; ; n++)
        {
            string id = n == 1 ? "my-icons" : $"my-icons-{n}", folder = Path.Combine(user, id);
            if (Path.Exists(folder)) continue;
            Directory.CreateDirectory(folder);
            var pack = new IconPack { Name = n == 1 ? Words.Of("pack.name") : $"{Words.Of("pack.name")} {n}" };
            File.WriteAllText(Path.Combine(folder, IconPack.FileName), JsonSerializer.Serialize(pack, Json.Default.IconPack));
            File.WriteAllText(Path.Combine(folder, HelpFile), Words.Of("pack.help", string.Join("\n", images.Select(i => $"  {i}.png")), IconSet.Launcher, IconSet.EmptyBin, IconSet.FullBin).ReplaceLineEndings());
            return folder;
        }
    }

    string? Find(string id)
    {
        string name = Path.GetFileName(id); // never outside the two folders
        return name is "" or "." or ".." ? null : new[] { user, bundled }.Select(f => Path.Combine(f, name)).FirstOrDefault(f => File.Exists(Path.Combine(f, IconPack.FileName)));
    }
}
