namespace OpalShell.Core;

/// <summary>A font for OpalShell's own text.</summary>
/// <param name="Family">Null for Windows' own.</param>
/// <param name="Files">The start of its file names, in the folder "fonts" beside the program.</param>
public sealed record AppFont(string Id, string? Family = null, string Files = "")
{
    public const string Default = "inter";

    public static IReadOnlyList<AppFont> All { get; } = [new(Default, "Inter", "Inter"), new("dm-sans", "DM Sans", "DMSans"), new("system")];

    /// <summary>An unknown one is the default.</summary>
    public static AppFont Find(string id) => All.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public string Name => Family ?? Words.Of("font.system");
    public override string ToString() => Name; // what a screen reader says
}
