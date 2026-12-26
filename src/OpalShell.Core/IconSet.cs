using System.Text.Json;

namespace OpalShell.Core;

/// <summary>
/// Images to show instead of apps' own icons. Each folder may hold "name.png" or "name.ico", versions for one kind of
/// theme in "light" and "dark", and an "icons.json" that says which apps an image is for.
/// </summary>
/// <param name="folders">The first folder with an image for an app wins.</param>
public sealed class IconSet(IReadOnlyList<string> folders, Action<string> log)
{
    static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
    const string AppsFolder = @"shell:AppsFolder\";

    // Read when first needed, off the UI thread.
    readonly Lazy<List<(string Folder, Dictionary<string, string> Images)>> sets = new(() => folders.Select(f => (f, ReadMap(f, log))).ToList());

    public bool Any { get; } = folders.Any(f => Directory.Exists(f) && Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories).Any(IsImage));

    /// <summary>The image for an app, or null to use its own icon.</summary>
    public string? Find(string target, bool dark)
    {
        string app = AppName(target);
        return app == "" ? null : FindNamed(app, dark);
    }

    /// <summary>The image for the Recycle Bin, or null.</summary>
    public string? FindBin(bool empty, bool dark) => FindNamed(empty ? "trash_empty" : "trash_full", dark);

    /// <summary>The image for the launcher's button, or null.</summary>
    public string? FindLauncher(bool dark) => FindNamed("launchpad", dark);

    string? FindNamed(string app, bool dark)
    {
        foreach (var (folder, images) in sets.Value)
            foreach (string name in images.TryGetValue(app, out string? mapped) ? [mapped, app] : new[] { app })
                foreach (string place in new[] { Path.Combine(folder, dark ? "dark" : "light"), folder })
                    foreach (string type in new[] { ".png", ".ico" })
                        if (Path.Combine(place, name + type) is var file && File.Exists(file)) return file;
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

    static bool IsImage(string file) => Path.GetExtension(file).ToLowerInvariant() is ".png" or ".ico";

    static Dictionary<string, string> ReadMap(string folder, Action<string> log)
    {
        var images = new Dictionary<string, string>(Same);
        string file = Path.Combine(folder, "icons.json");
        if (!File.Exists(file)) return images;
        try
        {
            foreach (var (image, apps) in JsonSerializer.Deserialize<Dictionary<string, string[]?>>(File.ReadAllText(file), Json.Options) ?? [])
                foreach (string app in apps ?? [])
                    if (app != null) images[app] = Path.GetFileName(image); // never outside the folder
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { log($"{file}: {ex.Message}"); }
        return images;
    }
}
