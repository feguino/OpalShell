using OpalShell.Core;

public sealed class ThemeTests
{
    static readonly string Folder = Path.Combine(FindRoot(), "src", "OpalShell.App", "themes");

    static string FindRoot()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "OpalShell.slnx"))) folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("OpalShell.slnx");
        return folder;
    }

    public static TheoryData<string> Files => new(Directory.GetFiles(Folder).Select(f => Path.GetFileName(f)!));

    static Theme Load(string file) => Theme.Parse(File.ReadAllText(Path.Combine(Folder, file)));

    [Theory, MemberData(nameof(Files))]
    public void Text_is_readable_over_any_wallpaper(string file)
    {
        Theme theme = Load(file);
        foreach (Argb tint in theme.Bar.Concat(theme.Panel).Append(theme.LabelBackground))
            foreach (Argb wallpaper in new[] { Argb.Parse("#FFFFFF"), Argb.Parse("#000000") })
            {
                Argb back = Over(tint, wallpaper);
                Assert.True(Contrast(Over(theme.Label, back), back) >= 4.5, $"{theme.Name} over {wallpaper}: {Contrast(Over(theme.Label, back), back):0.0}");
            }
    }

    [Theory, MemberData(nameof(Files))]
    public void Text_on_the_strongest_colour_is_readable(string file)
    {
        Theme theme = Load(file);
        Assert.True(Contrast(theme.OnAccent, theme.ActiveIndicator) >= 4.5);
    }

    [Fact]
    public void Everything_that_opens_has_the_same_colours()
    {
        Argb own = Argb.Parse("#F0102030"), bar = Argb.Parse("#F0405060"), black = Argb.Parse("#000000"), white = Argb.Parse("#FFFFFF");
        var theme = new Theme();
        Assert.Equal([theme.LabelBackground], theme.Panel); // a theme from before
        Assert.Equal(theme.Panel, theme.Bar);
        theme = Theme.Parse((theme with { Surface = [own] }).ToJson());
        Assert.Equal([own], theme.Panel);
        Assert.Equal([own], theme.Bar);
        Assert.Equal([bar], (theme with { BarTint = [bar] }).Bar);
        Assert.Equal([black], theme.WithContrast(black, white, white).Panel);
        Assert.Null(Theme.Parse("""{ "surface": [] }""").Surface);
    }

    [Fact]
    public void Onyx_keeps_its_own_menu_bar_until_Windows_wants_contrast()
    {
        Theme onyx = Load("onyx.json");
        Assert.True(onyx is { Name: "Onyx", IsDark: true, Vertical: true, BarTint.Count: 2, BarBorder.Count: 1 });
        Assert.True(Theme.Parse(onyx.ToJson()) is { Vertical: true, BarTint.Count: 2 });
        Argb black = Argb.Parse("#000000"), white = Argb.Parse("#FFFFFF");
        Assert.True(onyx.WithContrast(black, white, white) is { BarTint: null, BarBorder: null });
    }

    [Fact]
    public void Themes_without_menu_bar_colours_stay_as_they_were()
    {
        string json = Load("opal.json").ToJson();
        Assert.DoesNotContain("bar", json);
        Assert.DoesNotContain("vertical", json);
        Assert.Null(Theme.Parse("""{ "barTint": [] }""").BarTint);
    }

    static Argb Over(Argb top, Argb below)
    {
        double a = top.A / 255.0;
        return new(255, Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));

        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
    }

    /// <summary>The contrast ratio of the accessibility guidelines (WCAG).</summary>
    static double Contrast(Argb a, Argb b)
    {
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);

        static double Light(Argb c) => 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        static double Part(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }
}
