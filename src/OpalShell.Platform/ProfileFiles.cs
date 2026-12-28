using System.Text.Json;
using OpalShell.Core;

namespace OpalShell.Platform;

/// <summary>Saves the pinned apps and theme to a file the user chooses, and reads them from one.</summary>
public static class ProfileFiles
{
    /// <exception cref="IOException">The file could not be written.</exception>
    public static void Export(nint owner, Preferences preferences)
    {
        if (Dialogs.Save(owner, Words.Of("profile.export"), Words.Of("profile.kind") + ".json") is { } path) preferences.Export(path);
    }

    /// <summary>Says what will change, and asks first.</summary>
    /// <returns>Whether the preferences have changed.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="JsonException">It isn't a profile this version can use.</exception>
    public static bool Import(nint owner, Preferences preferences, Action<string> log)
    {
        if (Dialogs.Open(owner, Words.Of("profile.import")) is not { } path) return false;
        if (new FileInfo(path).Length > 1 << 20) throw new JsonException(Words.Of("profile.error.large"));
        Profile profile = Profile.Parse(File.ReadAllText(path));
        bool own = preferences.IsBackup(path);
        var (usable, skipped) = Preferences.Check(profile, own);
        List<string> links = usable.Where(PinTarget.IsLink).Select(PinTarget.LinkName).ToList();
        List<string> parts = [Words.Of("profile.replace", usable.Count(p => !PinTarget.IsSeparator(p)), profile.Theme!.Name)];
        if (links.Count > 0) parts.Add($"{Words.Of("profile.links")}\n{Some(links)}");
        if (skipped.Count > 0) parts.Add($"{Words.Of("profile.skipped")}\n{Some(skipped)}");
        parts.Add(Words.Of("profile.backup", preferences.BackupFile));
        if (!Dialogs.Confirm(owner, string.Join("\n\n", parts))) return false;
        preferences.Import(profile, own);
        log($"imported a profile: {usable.Count} pins, {skipped.Count} left out, theme {preferences.ThemeId}");
        return true;

        static string Some(IReadOnlyList<string> all) => string.Join("\n", all.Take(8).Select(Foreign.Line)) + (all.Count > 8 ? "\n" + Words.Of("profile.more", all.Count - 8) : "");
    }
}
