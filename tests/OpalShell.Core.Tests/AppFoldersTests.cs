using OpalShell.Core;

public class AppFoldersTests
{
    static readonly InstalledApp[] apps = [.. "abcdef".Select(c => new InstalledApp(c.ToString(), "App " + c))];
    static readonly AppFolders none = AppFolders.From(null);

    static string[] Shown(AppFolders folders) => folders.Arrange(apps).Select(i => i.Folder == null ? i.Target : $"{i.Name}({string.Concat(i.Inside.Select(a => a.Target))})").ToArray();

    [Fact]
    public void Folders_come_first_and_their_apps_only_in_them()
    {
        Assert.Equal(["a", "b", "c", "d", "e", "f"], Shown(none));
        var (folders, made) = none.Create("e", "B");
        Assert.Equal(["New folder(be)", "a", "c", "d", "f"], Shown(folders));
        (folders, _) = folders.Rename(made, "Work");
        (folders, made) = folders.Create("c");
        (folders, _) = folders.Rename(made, "Games");
        Assert.Equal(["Games(c)", "Work(be)", "a", "d", "f"], Shown(folders));
    }

    [Fact]
    public void An_app_is_in_one_folder_only()
    {
        var (folders, first) = none.Create("a", "b");
        (folders, var second) = folders.Create("c", "A");
        Assert.Equal(["b"], folders.List[0].Apps);
        (folders, second) = folders.Add(second, "b"); // the first is empty now
        Assert.Equal(second, Assert.Single(folders.List));
        Assert.Equal(["c", "A", "b"], second.Apps);
        Assert.Same(folders, folders.Add(second, "B").Folders);
        Assert.Equal(["a"], none.Create("a", "A").Made.Apps);
    }

    [Fact]
    public void Taking_apps_out_leaves_the_rest_until_the_last()
    {
        var (folders, _) = none.Create("a", "b");
        (folders, AppFolder? left) = folders.Remove("A"); // the one that the folder's target is made of
        Assert.Equal(["b"], left!.Apps);
        Assert.Same(left, folders.Of("b"));
        Assert.Null(folders.Of("a"));
        (folders, left) = folders.Remove("b");
        Assert.Null(left);
        Assert.Empty(folders.List);
        Assert.Same(folders, folders.Remove("b").Folders);
    }

    [Fact]
    public void Ungrouping_keeps_the_apps()
    {
        var (folders, made) = none.Create("a", "b");
        Assert.Equal(["a", "b", "c", "d", "e", "f"], Shown(folders.Ungroup(made)));
    }

    [Theory]
    [InlineData("  Games ", "Games")]
    [InlineData("", "New folder")]
    [InlineData(" \t", "New folder")]
    [InlineData("a\nb", "a b")]
    [InlineData("123456789 123456789 123456789 123456789 123", "123456789 123456789 123456789 123456789")]
    [InlineData("123456789 123456789 123456789 123456789\U0001F600", "123456789 123456789 123456789 123456789")] // not half a character
    public void Names_are_tidy(string typed, string name)
    {
        var (folders, made) = none.Create("a");
        Assert.Equal(name, folders.Rename(made, typed).Changed.Name);
        Assert.Equal(name, AppFolders.From([new(typed, ["a"])]).List[0].Name);
    }

    [Fact]
    public void Apps_that_are_gone_keep_their_place()
    {
        AppFolders folders = AppFolders.From([new("Old", ["gone"]), new("Mixed", ["gone too", "a"])]);
        Assert.Equal(["Mixed(a)", "b", "c", "d", "e", "f"], Shown(folders));
        Assert.Equal(2, folders.List.Count);
    }

    [Fact]
    public void Are_saved_and_survive_careless_edits()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName;
        try
        {
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Empty(Open().LauncherFolders.List);
            Open().SetLauncherFolders(none.Create("a", "b").Folders);
            Assert.DoesNotContain("opalshell:folder", File.ReadAllText(Path.Combine(folder, "settings.json")));
            Open().SetBadges(false); // other changes keep them
            Assert.Equal(["a", "b"], Assert.Single(Open().LauncherFolders.List).Apps);

            File.WriteAllText(Path.Combine(folder, "settings.json"), """{ "launcherFolders": [null, {}, { "name": "x", "apps": [null, " ", "a", "A"] }, { "apps": ["a"] }] }""");
            AppFolder only = Assert.Single(Open().LauncherFolders.List);
            Assert.Equal("x", only.Name);
            Assert.Equal(["a"], only.Apps);
            File.WriteAllText(Path.Combine(folder, "settings.json"), """{ "launcherFolders": null }""");
            Assert.Empty(Open().LauncherFolders.List);
        }
        finally { Directory.Delete(folder, true); }
    }
}
