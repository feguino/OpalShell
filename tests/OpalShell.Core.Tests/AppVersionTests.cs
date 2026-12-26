using OpalShell.Core;

public sealed class AppVersionTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    string At(string path) => Path.Combine(dir, path);

    string Install(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
        File.WriteAllText(At(path), "");
        return At(path);
    }

    [Fact]
    public void An_updaters_newest_folder_is_used_even_if_the_old_one_is_there()
    {
        string old = Install(@"D\app-1.0.9\d.exe"), now = Install(@"D\app-1.0.10\d.exe");
        Directory.CreateDirectory(At(@"D\app-1.0.11")); // still being installed
        Install(@"D\d.exe");
        Assert.Equal(now, AppVersion.Find(old));
        Assert.Null(AppVersion.Find(now));
        Assert.Null(AppVersion.Find(At(@"D\d.exe")));
    }

    [Fact]
    public void Plain_versions_change_only_when_the_program_is_gone()
    {
        string old = Install(@"E\2.9.0\bin\e.exe"), now = Install(@"E\2.10.0\bin\e.exe");
        Install(@"E\2.11.0\other.exe");
        Install(@"E\app-9.0\bin\e.exe"); // another way of numbering
        Assert.Null(AppVersion.Find(old));
        File.Delete(old);
        Assert.Equal(now, AppVersion.Find(old));
    }

    [Theory]
    [InlineData("app-2.0.0-beta2", "app-2.0.0")]
    [InlineData("app-2.0.0-beta2", "app-2.0.0-beta10")]
    [InlineData("app-9", "app-10")]
    [InlineData("app-1.99999999999999999999", "app-1.100000000000000000000")]
    public void Versions_are_compared_as_numbers(string older, string newer)
    {
        string old = Install($@"F\{older}\f.exe"), now = Install($@"F\{newer}\f.exe");
        Assert.Equal(now, AppVersion.Find(old));
        Assert.Null(AppVersion.Find(now));
    }

    [Fact]
    public void Nothing_better_leaves_the_path_alone()
    {
        Assert.Null(AppVersion.Find(At(@"gone\app-1.0\x.exe")));
        Assert.Null(AppVersion.Find(At(@"gone\x.exe")));
        Assert.Null(AppVersion.Find(@"\\server\share\app-1.0\x.exe"));
        Assert.Null(AppVersion.Find(@"shell:AppsFolder\X\app-1.0\x.exe"));
    }

    [Theory]
    [InlineData(@"C:\G\app-4.0.0\G.exe", @"c:\g\APP-4.0.1\g.exe", true, true)]
    [InlineData(@"C:\G\G.exe", @"C:\G\app-4.0.1\G.exe", true, true)] // the launcher
    [InlineData(@"C:\U\2022.3.1f1\U.exe", @"C:\U\2023.1.0f1\U.exe", true, false)]
    [InlineData(@"C:\P\3.11\p.exe", @"C:\P\3.12\q.exe", false, false)]
    [InlineData(@"C:\PG\16\p.exe", @"C:\PG\17\p.exe", false, false)]
    [InlineData(@"C:\a.exe", @"D:\a.exe", false, false)]
    [InlineData(@"C:\docs\1.0\a.txt", @"C:\docs\2.0\a.txt", false, false)]
    public void Versions_of_one_app_are_recognised(string a, string b, bool any, bool install)
    {
        Assert.Equal(any, AppVersion.AnyVersion.Equals(a, b));
        Assert.Equal(install, AppVersion.SameInstall.Equals(a, b));
        if (any) Assert.Equal(AppVersion.AnyVersion.GetHashCode(a), AppVersion.AnyVersion.GetHashCode(b));
    }

    [Fact]
    public void Dock_keeps_one_item_and_its_place()
    {
        const string v1 = @"C:\D\app-1.0\D.exe", v2 = @"C:\D\app-1.1\D.exe", git = @"shell:AppsFolder\Git";
        var m = new DockModel(["a", v1, git]);
        m.SetProgram(git, @"C:\G\G.exe");
        m.Update([new(1, v2), new(2, @"C:\G\app-4.0\G.exe")], 1);
        Assert.Equal(["a", v1, git], m.Items.Select(i => i.Target));
        Assert.All(m.Items.Skip(1), i => Assert.True(i.Running));
        m.BeginDrag("a");
        Assert.False(m.MovePin(v1, v2));
        m.EndDrag(false);
        Assert.True(m.MovePin(v1, v2));
        Assert.Equal(["a", v2, git], m.Items.Select(i => i.Target));
        Assert.True(m.Items[1].Active);
        Assert.False(m.MovePin(v1, v2));
        m.Pin(v1);
        m.MovePin(v1, v2);
        Assert.Equal(["a", v2, git], m.Pins);
    }

    [Fact]
    public void Pins_and_chosen_icons_follow_an_update_while_opalshell_was_closed()
    {
        string old = Install(@"D\app-1.0\d.exe");
        Preferences Open() => new(At("data"), At("bundled"), () => false, _ => { });
        Preferences p = Open();
        p.SavePins(["x", old]);
        p.ChooseIcon([old], p.CopyIcon(Install("pic.png")));
        string now = Install(@"D\app-1.1\d.exe");
        Directory.Delete(At(@"D\app-1.0"), true);

        p = Open();
        Assert.Equal(["x", now], p.Pins);
        Assert.NotNull(p.ChosenIcon(now));
        p.ChooseIcon([now], null);
        Assert.Null(Open().ChosenIcon(old));
        Assert.Equal([now], Preferences.Check(Profile.Create([old], new Theme())).Usable);
    }
}
