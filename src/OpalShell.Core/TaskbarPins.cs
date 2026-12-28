using System.Text;
using System.Text.RegularExpressions;

namespace OpalShell.Core;

/// <summary>Something that is pinned to Windows' taskbar.</summary>
/// <param name="Target">Written like a pin, or the taskbar's own shortcut file: see TaskbarPins.IsShortcut.</param>
/// <param name="OnDock">The Dock has it already.</param>
public sealed record TaskbarPin(string Target, string Name, bool OnDock);

/// <summary>
/// Finds out what is pinned to Windows' taskbar. Windows has no supported way to read that. Desktop apps leave a shortcut in a folder.
/// Store apps are only in a registry value without a documented format, in which this looks for the names that they must have.
/// </summary>
public static partial class TaskbarPins
{
    // Name_publisher!App: the publisher is always 13 of these letters and digits.
    [GeneratedRegex(@"[A-Za-z0-9][A-Za-z0-9.\-]{2,49}_[a-hjkmnp-tv-z0-9]{13}![A-Za-z][A-Za-z0-9.\-_]{0,63}", RegexOptions.CultureInvariant)]
    private static partial Regex StoreApp { get; }

    /// <summary>The IDs of what look like Store apps, in their order on the taskbar. Some may not exist.</summary>
    /// <param name="list">The registry value.</param>
    public static IReadOnlyList<(string Id, int Place)> StoreApps(byte[] list) =>
        [.. new[] { 0, 1 }.Where(from => from < list.Length) // a letter takes 2 bytes, and can start at any
            .SelectMany(from => StoreApp.Matches(Encoding.Unicode.GetString(list, from, (list.Length - from) & ~1)).Select(m => (Id: m.Value, Place: from + m.Index * 2)))
            .OrderBy(a => a.Place).DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Where the list has a shortcut, or after everything else if it doesn't.</summary>
    public static int Place(byte[] list, string file) => list.AsSpan().IndexOf(Encoding.Unicode.GetBytes(file + '\0')) is >= 0 and var at ? at : int.MaxValue;

    /// <summary>The app that a shortcut opens, or null if it is something else, such as an app with a document.</summary>
    /// <param name="id">What the shortcut says its Start menu ID is.</param>
    /// <param name="opens">What it opens, if that is a file.</param>
    public static string? AppOf(string? id, string? opens, string? arguments, IReadOnlyList<InstalledApp> apps)
    {
        if (id != null && apps.FirstOrDefault(a => a.Target.Equals(@"shell:AppsFolder\" + id, StringComparison.OrdinalIgnoreCase)) is { } same) return same.Target;
        if (StartLink.Program(opens, arguments) is not { } program) return null;
        return apps.FirstOrDefault(a => a.Program != null && AppVersion.SameInstall.Equals(a.Program, program))?.Target ?? program;
    }

    /// <summary>Whether it is a shortcut that the taskbar keeps. Windows deletes it when it is unpinned there, so the Dock needs a copy.</summary>
    public static bool IsShortcut(string target) => target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the Dock has an app, also under its other name.</summary>
    /// <param name="programs">Of the Dock's pins: the program that each starts, or the pin itself.</param>
    public static bool Has(IReadOnlyList<string> pins, IReadOnlyList<string> programs, string target, string? program) =>
        pins.Contains(target, StringComparer.OrdinalIgnoreCase) || program != null && programs.Contains(program, AppVersion.SameInstall);
}
