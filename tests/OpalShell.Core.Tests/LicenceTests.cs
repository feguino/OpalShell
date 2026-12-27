using OpalShell.Core;

public sealed class LicenceTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("opal").FullName;
    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public void OpalShells_own_is_first_and_missing_ones_are_left_out()
    {
        foreach (string file in new[] { "macdock.txt", "opalshell.txt", "other.txt" }) File.WriteAllText(Path.Combine(folder, file), "?");
        Assert.Equal(["OpalShell", "MacDock"], Licences.List(folder).Select(l => l.Name));
        Assert.Empty(Licences.List(Path.Combine(folder, "gone")));
    }

    [Fact]
    public void Every_text_in_the_project_is_shown()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "OpalShell.slnx"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("OpalShell.slnx");
        string licences = Path.Combine(root, "licences");
        Assert.Equal(Directory.GetFiles(licences).Order(StringComparer.Ordinal), Licences.List(licences).Select(l => l.File).Order(StringComparer.Ordinal));
    }
}
