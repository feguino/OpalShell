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

    IconSet Open() => new([Path.Combine(dir, "mine"), Path.Combine(dir, "bundled")], _ => { });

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
        Add("bundled/icons.json", """{ "google_chrome": [ "chrome" ] }""");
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
        Add("mine/icons.json", "{ nonsense");
        Add("bundled/icons.json", """{ "../outside": [ "a", null ], "b": null }""");
        Assert.True(File.Exists(outside));
        Assert.Null(Open().Find(@"C:\a.exe", true));
    }

    [Fact]
    public void Empty_folders_count_as_no_set()
    {
        Directory.CreateDirectory(Path.Combine(dir, "bundled", "dark"));
        Assert.False(Open().Any);
        Add("bundled/a.png");
        Assert.True(Open().Any);
    }
}
