using System.Text.Json;
using OpalShell.Core;

public sealed class ProfileTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    readonly string exe = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    public void Dispose() => Directory.Delete(dir, true);

    Preferences Open(string name) => new(Path.Combine(dir, name), Path.Combine(dir, "bundled"), () => false, _ => { });
    static Theme Mine => Theme.Parse("""{ "name": "Mine", "iconSize": 60, "tint": ["#80102030"] }""");

    [Fact]
    public void Profile_survives_export_and_import()
    {
        string file = Path.Combine(dir, "profile.json");
        Preferences a = Open("a");
        a.Import(Profile.Create([exe, @"shell:AppsFolder\Some.App!App"], Mine));
        a.Export(file);

        Open("b").Import(Profile.Parse(File.ReadAllText(file)));
        Preferences b = Open("b"); // as after a restart
        Assert.Equal(a.Pins, b.Pins);
        Assert.Equal(Mine.ToJson(), b.Theme.ToJson());
        Assert.Equal("mine", b.ThemeId);
    }

    [Fact]
    public void Import_backs_up_the_current_setup()
    {
        Preferences p = Open("a");
        p.Import(Profile.Create([exe], Mine));
        p.Import(Profile.Create([], new Theme { Name = "Other" }));
        Assert.Empty(p.Pins);
        p.Import(Profile.Parse(File.ReadAllText(p.BackupFile)));
        Assert.Equal([exe], p.Pins, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("Mine", p.Theme.Name);
    }

    [Fact]
    public void Exported_paths_hide_the_user_folder()
    {
        string home = Environment.GetEnvironmentVariable("USERPROFILE")!;
        Assert.Equal([@"%USERPROFILE%\x\app.exe"], Profile.Create([home + @"\x\app.exe"], Mine).Pins);
    }

    [Theory]
    [InlineData(@"C:\Apps\a.exe", true)]
    [InlineData(@"%WINDIR%\explorer.exe", true)]
    [InlineData(@"shell:AppsFolder\Some.App!App", true)]
    [InlineData(@"shell:AppsFolder\{6D809377-6AF0-444B-8957-A3773F02200E}\App\app.exe", true)]
    [InlineData(@"shell:AppsFolder\\\server\share\a.exe", false)]
    [InlineData(@"\\server\share\a.exe", false)]
    [InlineData(@"\\?\UNC\server\share\a.exe", false)]
    [InlineData("//server/share/a.exe", false)]
    [InlineData(@"shell:AppsFolder\..\a", false)]
    [InlineData(@"C:\Apps\a.bat", false)]
    [InlineData("https://example.com/a", true)]
    [InlineData("https://bank.com@example.com/", false)]
    [InlineData("file://server/share/a.exe", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(@"%WINDIR%\Fonts", true)]
    [InlineData(@"%WINDIR%\win.ini", false)]
    [InlineData(@"\server\share", false)]
    [InlineData("shell:RecycleBinFolder", true)]
    [InlineData("shell:Startup", false)]
    [InlineData("%NOT_SET%\\a.exe", false)]
    [InlineData(null, false)]
    public void Only_apps_local_folders_and_links_are_allowed(string? pin, bool allowed) => Assert.Equal(allowed, Profile.Allowed(pin));

    [Theory]
    [InlineData("{}")]
    [InlineData("nonsense")]
    [InlineData("""{ "format": "OpalShell profile", "version": 1, "pins": [] }""")]
    [InlineData("""{ "format": "OpalShell profile", "version": 9, "pins": [], "theme": {} }""")]
    public void Other_files_are_refused(string json) => Assert.ThrowsAny<JsonException>(() => Profile.Parse(json));

    [Fact]
    public void Missing_programs_are_left_out()
    {
        var (usable, skipped) = Preferences.Check(Profile.Create([exe, @"C:\no such\a.exe"], Mine));
        Assert.Single(usable);
        Assert.Equal([@"C:\no such\a.exe"], skipped);
    }

    [Fact]
    public void Files_come_back_only_from_the_own_backup()
    {
        string note = Path.Combine(dir, "note.txt");
        File.WriteAllText(note, "");
        Preferences p = Open("a");
        string[] pins = [exe, note, dir, "https://example.com/"];
        p.SavePins(pins);
        p.Import(Profile.Create([], Mine));
        Assert.True(p.IsBackup(p.BackupFile.ToUpperInvariant()));
        Assert.False(p.IsBackup(note));
        Profile backup = Profile.Parse(File.ReadAllText(p.BackupFile));
        Assert.Equal([exe, dir, "https://example.com/"], Preferences.Check(backup).Usable.Select(Environment.ExpandEnvironmentVariables));
        p.Import(backup, own: true);
        Assert.Equal(pins, Open("a").Pins);
    }

    [Theory]
    [InlineData("https://www.example.com/", "example.com")]
    [InlineData("http://localhost:8080/a%20b/?q=1#x", "localhost:8080/a b")]
    [InlineData("https://ex\u0430mple.com/", "xn--exmple-4nf.com")] // a Cyrillic letter
    [InlineData("https://example.com/%00", "example.com/%00")] // would end the question before the other links
    [InlineData("https://example.com/%0A%0AChecked", "example.com/%0A%0AChecked")]
    [InlineData("https://example.com/%E2%80%AEgnp.exe", "example.com/%E2%80%AEgnp.exe")] // writes backwards
    [InlineData("https://example.com/caf%C3%A9", "example.com/caf\u00e9")]
    public void Links_have_short_honest_names(string link, string name) => Assert.Equal(name, PinTarget.LinkName(link));

    [Fact]
    public void A_website_without_a_possible_name_is_no_link() => Assert.False(PinTarget.IsLink("https://a\uFFFF.com/"));

    [Fact]
    public void Text_from_others_stays_on_its_line()
    {
        Assert.Equal("a\uFFFDb\uFFFDc\uFFFD", Foreign.Line("a\nb\0c\u202E"));
        Assert.Equal(301, Foreign.Line(new string('x', 5000)).Length);
        Assert.Equal("ab", Theme.Parse("""{ "name": "a\u202E\u0000b" }""").Name);
        Assert.Equal("Untitled", Theme.Parse("""{ "name": "\u0000" }""").Name);
    }

    [Fact]
    public void A_huge_theme_is_not_read()
    {
        File.WriteAllText(Path.Combine(dir, "big.json"), $$"""{ "name": "{{new string('a', 2 << 20)}}" }""");
        var log = new List<string>();
        Assert.Null(new ThemeStore(dir, dir, log.Add).TryLoad("big"));
        Assert.Contains("too large", Assert.Single(log));
    }

    [Theory]
    [InlineData("  https://example.com/a \r\n", "https://example.com/a")]
    [InlineData("see https://example.com", null)]
    [InlineData("example.com", null)]
    [InlineData("C:\\a.txt", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Copied_links_are_found(string? text, string? link) => Assert.Equal(link, PinTarget.FindLink(text));

    [Fact]
    public void Adding_a_theme_never_replaces_another()
    {
        string bundled = Directory.CreateDirectory(Path.Combine(dir, "bundled")).FullName;
        File.WriteAllText(Path.Combine(bundled, "mine.json"), Mine.ToJson());
        var store = new ThemeStore(bundled, Path.Combine(dir, "user"), _ => { });
        Assert.Equal("mine", store.Add(Mine)); // the same one
        Theme other = Mine with { IconSize = 30 };
        Assert.Equal("mine-2", store.Add(other));
        Assert.Equal("mine-2", store.Add(other));
        Assert.Equal(["Mine", "Mine 2"], store.List().Select(t => t.Name));
        Assert.Equal(60, store.TryLoad("mine")!.IconSize);
    }

    [Fact]
    public void Switching_theme_is_saved_and_a_missing_one_is_refused()
    {
        Preferences p = Open("a");
        string id = new ThemeStore(Path.Combine(dir, "bundled"), Path.Combine(dir, "a", "themes"), _ => { }).Add(Mine);
        Assert.True(p.UseTheme(id));
        Assert.False(p.UseTheme("gone"));
        Assert.Equal("Mine", Open("a").Theme.Name);
        Assert.Equal(p.Pins, Open("a").Pins);
    }

    [Fact]
    public void Switching_theme_keeps_pins_edited_by_hand()
    {
        Preferences p = Open("a");
        string id = new ThemeStore(Path.Combine(dir, "bundled"), Path.Combine(dir, "a", "themes"), _ => { }).Add(Mine);
        Settings.Change(Path.Combine(dir, "a", "settings.json"), s => s with { Pins = ["by hand"] }, _ => { });
        p.UseTheme(id);
        Assert.Equal(["by hand"], Open("a").Pins);
    }

    [Theory]
    [InlineData("opal")]
    [InlineData("pearl")]
    public void Bundled_themes_load(string id) =>
        Assert.Equal(id, new ThemeStore(AppContext.BaseDirectory, dir, Assert.Fail).TryLoad(id)!.Name, ignoreCase: true);

    [Fact]
    public void Replacing_pins_keeps_running_apps()
    {
        var model = new DockModel(["a", "b"]);
        model.Update([new(1, "a"), new(2, "c")], 0);
        model.SetPins(["c", "d"]);
        Assert.Equal(["c", "d", "a"], model.Items.Select(i => i.Target));
        Assert.Equal([true, false, true], model.Items.Select(i => i.Running));
    }
}
