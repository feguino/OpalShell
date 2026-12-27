namespace OpalShell.Core;

/// <summary>A licence that comes with OpalShell.</summary>
/// <param name="Name">What it is for.</param>
public sealed record Licence(string Name, string File)
{
    public override string ToString() => Name; // what a screen reader says
}

/// <summary>The licence texts in the "licences" folder beside the program.</summary>
public static class Licences
{
    /// <summary>OpalShell's own first. Those that .NET brings with it are only in the package.</summary>
    public static IReadOnlyList<Licence> List(string folder) => new Licence[]
    {
        new("OpalShell", "opalshell.txt"), new("MacDock", "macdock.txt"), new(".NET", "dotnet.txt"), new(Words.Of("about.notices"), "dotnet-notices.txt"), new(".NET Library", "dotnet-library.txt"),
        new("Inter", "inter.txt"), new("DM Sans", "dm-sans.txt"), new("C#/WinRT", "cswinrt.txt"), new("Windows SDK", "windows-sdk.txt"),
    }.Select(l => l with { File = Path.Combine(folder, l.File) }).Where(l => File.Exists(l.File)).ToList();
}
