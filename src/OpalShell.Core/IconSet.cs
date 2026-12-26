using System.Text.Json;

namespace OpalShell.Core;

/// <summary>
/// Images to show instead of apps' own icons. Each folder may hold "name.png" or "name.ico", versions for one kind of
/// theme in "light" and "dark", and a "pack.json" that says which other apps an image is for.
/// </summary>
/// <param name="folders">The first folder with an image for an app wins.</param>
/// <param name="names">Names that mean the same app, so an image may have any of them: see <see cref="ReadNames"/>.</param>
public sealed class IconSet(IReadOnlyList<string> folders, IReadOnlyDictionary<string, string[]> names, Action<string> log)
{
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
    const string AppsFolder = @"shell:AppsFolder\";
    public const string EmptyBin = "trash_empty", FullBin = "trash_full", Launcher = "launchpad";

    // Read when first needed, off the UI thread.
    readonly Lazy<List<(string Folder, Dictionary<string, string> Images)>> sets = new(() => folders.Select(f => (f, ReadMap(f, log))).ToList());

    /// <summary>The image for an app, or null to use its own icon.</summary>
    public string? Find(string target, bool dark)
    {
        string app = AppName(target);
        return app == "" ? null : FindNamed(app, dark);
    }

    /// <summary>The image for the Recycle Bin, or null.</summary>
    public string? FindBin(bool empty, bool dark) => FindNamed(empty ? EmptyBin : FullBin, dark);

    /// <summary>The image for the launcher's button, or null.</summary>
    public string? FindLauncher(bool dark) => FindNamed(Launcher, dark);

    string? FindNamed(string app, bool dark)
    {
        foreach (var (folder, images) in sets.Value)
        {
            IEnumerable<string> known = [app, .. names.GetValueOrDefault(app) ?? []];
            foreach (string name in images.TryGetValue(app, out string? mapped) ? known.Prepend(mapped) : known)
                foreach (string place in new[] { Path.Combine(folder, dark ? "dark" : "light"), folder })
                    foreach (string type in new[] { ".png", ".ico" })
                        if (Path.Combine(place, name + type) is var file && File.Exists(file)) return file;
        }
        return null;
    }

    /// <summary>"chrome" for C:\...\chrome.exe, a Store app's ID without its publisher and entry point, or "" if it is not an app.</summary>
    public static string AppName(string target)
    {
        if (!PinTarget.IsApp(target)) return "";
        if (!target.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) || target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return Path.GetFileNameWithoutExtension(target);
        string id = target[AppsFolder.Length..];
        int end = id.IndexOfAny(['_', '!']);
        id = end < 0 ? id : id[..end];
        return id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? id : "";
    }

    /// <summary>Reads "names.json": the usual name of an app's image, and the app's other names.</summary>
    /// <returns>For each name, all names of that app, the usual one first.</returns>
    public static IReadOnlyDictionary<string, string[]> ReadNames(string file, Action<string> log)
    {
        var all = new Dictionary<string, string[]>(Same);
        try
        {
            foreach (var (image, apps) in JsonSerializer.Deserialize(File.ReadAllText(file), Json.Default.IconMap) ?? [])
            {
                string[] group = [image, .. (apps ?? []).OfType<string>()];
                foreach (string name in group) all[name] = group;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { log($"{file}: {ex.Message}"); }
        return all;
    }

    static Dictionary<string, string> ReadMap(string folder, Action<string> log)
    {
        var images = new Dictionary<string, string>(Same);
        foreach (var (image, apps) in IconPack.TryRead(folder, log)?.Apps ?? new Dictionary<string, string[]?>())
            foreach (string app in apps ?? [])
                if (app != null) images[app] = Path.GetFileName(image); // never outside the folder
        return images;
    }
}
