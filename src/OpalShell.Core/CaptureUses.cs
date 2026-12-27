namespace OpalShell.Core;

/// <summary>An app that is using a microphone or a camera.</summary>
/// <param name="App">Its name. Empty if Windows doesn't say which it is.</param>
public readonly record struct CaptureUse(string App, bool Camera);

/// <summary>The apps that are using a microphone or a camera now, each once for either.</summary>
public sealed class CaptureUses
{
    public static readonly CaptureUses None = new([]);

    readonly IReadOnlyList<CaptureUse> all;

    CaptureUses(IReadOnlyList<CaptureUse> all) => this.all = all;

    /// <summary>In an order that doesn't depend on Windows'.</summary>
    public static CaptureUses From(IEnumerable<CaptureUse> found) => new(found.Select(u => u with { App = Foreign.Name(u.App, 60) }).Distinct()
        .OrderBy(u => u.App == "").ThenBy(u => u.App, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.App, StringComparer.Ordinal).ThenBy(u => u.Camera).ToList());

    public bool Any => all.Count > 0;
    public bool Microphone => all.Any(u => !u.Camera);
    public bool Camera => all.Any(u => u.Camera);

    /// <summary>The names of the apps that use it.</summary>
    /// <param name="camera">Or else the microphone. Null for either.</param>
    public IReadOnlyList<string> Apps(bool? camera = null) => all.Where(u => camera == null || u.Camera == camera).Select(u => u.App).Distinct().ToList();

    /// <summary>Something is in use that wasn't before, which is worth saying aloud.</summary>
    public bool IsMoreThan(CaptureUses before) => all.Except(before.all).Any();

    public bool Same(CaptureUses other) => all.SequenceEqual(other.all);
}
