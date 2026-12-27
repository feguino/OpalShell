namespace OpalShell.Core;

/// <summary>A font for OpalShell's own text.</summary>
/// <param name="Family">Null for Windows' own.</param>
/// <param name="Files">The start of its file names, in the folder "fonts" beside the program. Empty for one that is installed on this PC.</param>
public sealed record AppFont(string Id, string? Family = null, string Files = "")
{
    public const string Default = "inter";

    public static IReadOnlyList<AppFont> All { get; } = [new(Default, "Inter", "Inter"), new("dm-sans", "DM Sans", "DMSans"), new("system")];

    const string InstalledMark = "installed:";

    /// <summary>One of the PC's own fonts. OpalShell keeps only its name.</summary>
    public static AppFont Installed(string family) => new(InstalledMark + family, family);
    public bool IsInstalled => Family != null && Files == "";

    /// <summary>An unknown one is the default. Whether an installed one is still there, TextFont knows.</summary>
    public static AppFont Find(string id) => id.StartsWith(InstalledMark, StringComparison.OrdinalIgnoreCase) && id[InstalledMark.Length..].Trim() is { Length: > 0 } family
        ? Installed(family) : All.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public string Name => Family ?? Words.Of("font.system");
    public override string ToString() => Name; // what a screen reader says
}
