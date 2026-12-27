using OpalShell.Core;

public sealed class IconSetTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    string Add(string path, string text = "")
    {
        string file = Path.Combine(dir, path.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    readonly List<string> log = [];
    IconSet Open() => new([Path.Combine(dir, "mine"), Path.Combine(dir, "bundled")], new Dictionary<string, string[]>(), log.Add);
    IconPackStore Store() => new(Path.Combine(dir, "bundled"), Path.Combine(dir, "mine"), log.Add);

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome")]
    [InlineData(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Microsoft.WindowsCalculator")]
    [InlineData(@"shell:AppsFolder\MSEdge", "MSEdge")]
    [InlineData(@"shell:AppsFolder\{6D809377-6AF0-444B-8957-A3773F02200E}\Plex\Plex\Plex.exe", "Plex")]
    [InlineData(@"shell:AppsFolder\Microsoft.Office.WINWORD.EXE.15", "Microsoft.Office.WINWORD.EXE.15")]
    [InlineData(@"shell:AppsFolder\..\..\secret", "")]
    [InlineData(@"C:\notes\chrome.txt", "")]
    [InlineData(@"C:\chrome", "")]
    [InlineData("https://example.com/chrome.exe", "")]
    public void Apps_are_known_by_a_short_name(string target, string name) => Assert.Equal(name, IconSet.AppName(target));

    [Fact]
    public void Images_match_by_list_or_by_their_own_name()
    {
        string chrome = Add("bundled/google_chrome.png"), zoom = Add("bundled/zoom.ico");
        Add("bundled/pack.json", """{ "name": "x", "apps": { "google_chrome": [ "chrome" ] } }""");
        Assert.Equal(chrome, Open().Find(@"C:\x\Chrome.exe", true));
        Assert.Equal(zoom, Open().Find(@"C:\x\zoom.exe", true));
        Assert.Null(Open().Find(@"C:\x\other.exe", true));
    }

    [Fact]
    public void The_bin_has_an_image_for_each_state()
    {
        string empty = Add("bundled/trash_empty.png"), full = Add("bundled/trash_full.png"), dark = Add("bundled/dark/trash_full.png");
        Assert.Equal(empty, Open().FindBin(true, true));
        Assert.Equal(full, Open().FindBin(false, false));
        Assert.Equal(dark, Open().FindBin(false, true));
        Assert.Null(Open().Find(PinTarget.RecycleBin, true));
        Assert.False(PinTarget.IsApp(PinTarget.RecycleBin));
    }

    [Fact]
    public void Light_and_dark_versions_come_first_and_the_users_own_before_all()
    {
        string any = Add("bundled/a.png"), dark = Add("bundled/dark/a.png");
        Assert.Equal(dark, Open().Find(@"C:\a.exe", true));
        Assert.Equal(any, Open().Find(@"C:\a.exe", false));
        string mine = Add("mine/a.png");
        Assert.Equal(mine, Open().Find(@"C:\a.exe", true));
    }

    [Fact]
    public void A_broken_or_hostile_list_is_harmless()
    {
        string outside = Add("outside.png");
        Add("mine/pack.json", "{ nonsense");
        Add("bundled/pack.json", """{ "apps": { "../outside": [ "a", null ], "b": null } }""");
        Assert.True(File.Exists(outside));
        Assert.Null(Open().Find(@"C:\a.exe", true));
    }

    // ---------- packs ----------

    [Fact]
    public void A_pack_is_a_folder_with_a_name()
    {
        Add("bundled/opalshell/pack.json", """{ "name": "OpalShell" }""");
        Add("mine/neon/pack.json", """{ "name": " Neon\nlights ", "author": "Me", "licence": "CC0" }""");
        Add("mine/plain/pack.json", "{}");
        Add("mine/broken/pack.json", "nonsense");
        Add("mine/light/a.png");
        Assert.Equal([new("neon", "Neonlights"), new("opalshell", "OpalShell"), new("plain", "plain")], Store().List());
        Assert.Single(log);
    }

    [Fact]
    public void The_users_pack_replaces_a_bundled_one_and_single_images_come_before_both()
    {
        Add("bundled/names.json", "{}");
        Add("bundled/opalshell/pack.json", """{ "name": "OpalShell" }""");
        string bundled = Add("bundled/opalshell/a.png");
        Assert.Equal(bundled, Store().Open("opalshell")!.Find(@"C:\a.exe", true));
        Add("mine/opalshell/pack.json", """{ "name": "Mine" }""");
        string mine = Add("mine/opalshell/a.png");
        Assert.Equal("Mine", Assert.Single(Store().List()).Name);
        Assert.Equal(mine, Store().Open("opalshell")!.Find(@"C:\a.exe", true));
        string single = Add("mine/a.png");
        Assert.Equal(single, Store().Open("opalshell")!.Find(@"C:\a.exe", true));
    }

    [Fact]
    public void Without_a_pack_apps_keep_their_icons_and_a_lost_pack_becomes_the_bundled_one()
    {
        Add("bundled/names.json", "{}");
        Add("bundled/opalshell/pack.json", "{}");
        string image = Add("bundled/opalshell/a.png");
        Add("outside/pack.json", "{}");
        Assert.Null(Store().Open(""));
        Assert.Equal("", Store().InUse(""));
        foreach (string id in new[] { "gone", @"..\outside", "..", "." })
        {
            Assert.Equal(image, Store().Open(id)!.Find(@"C:\a.exe", true));
            Assert.Equal("opalshell", Store().InUse(id));
        }
    }

    [Theory]
    [InlineData("microsoft_visual_studio_code")]
    [InlineData("code")]
    [InlineData("Microsoft.VisualStudioCode")]
    public void An_image_may_have_any_name_of_its_app(string name)
    {
        Add("bundled/names.json", """{ "microsoft_visual_studio_code": [ "code", "Microsoft.VisualStudioCode" ] }""");
        Add("mine/x/pack.json", "{}");
        string image = Add($"mine/x/{name}.png");
        IconSet set = Store().Open("x")!;
        Assert.Equal(image, set.Find(@"C:\vs\Code.exe", true), ignoreCase: true);
        Assert.Equal(image, set.Find(@"shell:AppsFolder\Microsoft.VisualStudioCode", true), ignoreCase: true);
        Assert.Null(set.Find(@"C:\other.exe", true));
    }

    [Fact]
    public void A_new_pack_can_be_chosen_and_never_replaces_another()
    {
        Add("bundled/names.json", """{ "google_chrome": [ "chrome" ] }""");
        string[] pins = [@"C:\x\chrome.exe", @"C:\x\zoom.exe", @"C:\folder", PinTarget.RecycleBin];
        string first = Store().Create(pins), second = Store().Create(pins);
        Assert.NotEqual(first, second);
        Assert.Equal(["My icons", "My icons 2"], Store().List().Select(p => p.Name));
        Assert.Equal(["  google_chrome.png", "  zoom.png", "  launchpad.png", "  trash_empty.png", "  trash_full.png"], File.ReadAllLines(Path.Combine(first, "how-to.txt")).Where(l => l.StartsWith("  ")));
        Assert.Null(Store().Open("my-icons")!.Find(@"C:\x\chrome.exe", true));
        Assert.Empty(log);
    }

    [Fact]
    public void The_choice_of_a_pack_is_saved()
    {
        Preferences New() => new(Path.Combine(dir, "settings"), dir, () => false, log.Add);
        Preferences first = New();
        Assert.Equal("opalshell", first.IconPack);
        first.SetIconPack("neon");
        int edition = first.IconEdition;
        first.SetIconPack("neon"); // reads its images again
        Assert.NotEqual(edition, first.IconEdition);
        Assert.Equal("neon", New().IconPack);
        New().SetIconPack("");
        Assert.Equal("", New().IconPack);
    }

    [Fact]
    public void Every_image_of_the_bundled_pack_is_used_and_has_its_drawing()
    {
        string icons = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(icons, "OpalShell.slnx"))) icons = Path.GetDirectoryName(icons)!;
        icons = Path.Combine(icons, "icons");
        var names = IconSet.ReadNames(Path.Combine(icons, "names.json"), log.Add);
        string pack = Path.Combine(icons, IconPackStore.Default);
        Assert.NotNull(IconPack.TryRead(pack, log.Add));
        string[] images = Names(pack, "*.png"), dark = Names(Path.Combine(pack, "dark"), "*.png");
        Assert.NotEmpty(images);
        Assert.Equal(images, Names(Path.Combine(pack, "drawings"), "*.svg"));
        Assert.NotEmpty(dark);
        Assert.Equal(dark, Names(Path.Combine(pack, "drawings", "dark"), "*.svg"));
        Assert.Empty(dark.Except(images)); // or light themes would have none
        Assert.DoesNotContain(images, i => !names.ContainsKey(i) && i is not (IconSet.EmptyBin or IconSet.FullBin or IconSet.Launcher));
        Assert.Empty(log);

        static string[] Names(string folder, string kind) => Directory.GetFiles(folder, kind).Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal).ToArray();
    }
}
