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
    public void Coloured_text_on_a_card_is_readable(string file)
    {
        foreach (Theme theme in new[] { Load(file), Load(file) with { ActiveIndicator = Argb.Parse("#808080") } }) // the second accent is too close to every card
            foreach (Argb tint in theme.Panel)
                foreach (Argb wallpaper in new[] { Argb.Parse("#FFFFFF"), Argb.Parse("#000000") })
                {
                    Argb back = Over(tint, wallpaper);
                    Assert.True(Contrast(theme.AccentText, back) >= 4.5, $"{theme.Name} over {wallpaper}: {Contrast(theme.AccentText, back):0.0}");
                }
    }

    [Theory, MemberData(nameof(Files))]
    public void Text_on_the_strongest_colour_is_readable(string file)
    {
        Theme theme = Load(file);
        Assert.True(Contrast(theme.OnAccent, theme.ActiveIndicator) >= 4.5);
    }

    [Theory, MemberData(nameof(Files))]
    public void Quieter_text_on_the_menu_bar_is_readable(string file)
    {
        Theme theme = Load(file);
        Argb quiet = theme.Label with { A = (byte)(theme.Label.A * Theme.Quiet) };
        foreach (Argb tint in theme.Bar)
            foreach (Argb wallpaper in new[] { Argb.Parse("#FFFFFF"), Argb.Parse("#000000") })
            {
                Argb back = Over(tint, wallpaper);
                Assert.True(Contrast(Over(quiet, back), back) >= 4.5, $"{theme.Name} over {wallpaper}: {Contrast(Over(quiet, back), back):0.0}");
            }
    }

    [Theory, MemberData(nameof(Files))]
    public void The_glint_can_be_seen_all_along(string file)
    {
        Theme theme = Load(file);
        foreach (Argb part in theme.Mark)
            foreach (Argb surface in theme.Panel.Append(theme.LabelBackground)) Assert.True(Contrast(part, surface with { A = 255 }) >= 3, $"{theme.Name}: {part} on {surface}: {Contrast(part, surface with { A = 255 }):0.0}");
    }

    [Fact]
    public void The_glint_follows_the_accent_and_contrast_themes()
    {
        Argb blue = Argb.Parse("#0078D4"), black = Argb.Parse("#000000"), white = Argb.Parse("#FFFFFF");
        Theme opal = Load("opal.json");
        Assert.True(opal.Mark.Count > 1);
        Theme accented = WithBlue("opal");
        Assert.Equal([accented.ActiveIndicator], accented.Mark);
        Assert.Equal([blue], opal.WithContrast(black, white, blue).Mark);
        Assert.Null(Theme.Parse("""{ "glint": [] }""").Glint);
        Assert.Equal([new Theme().ActiveIndicator], new Theme().Mark); // a theme from before
    }

    [Fact]
    public void Thin_lines_on_the_menu_bar_never_disappear_in_it()
    {
        Theme onyx = Load("onyx.json"), opal = Load("opal.json");
        Assert.Equal(opal.ActiveIndicator, opal.BarAccent);
        Assert.Equal(onyx.Label with { A = 255 }, WithBlue("onyx").BarAccent); // it would hardly show on its lighter bar
    }

    static Theme WithBlue(string id)
    {
        string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
        try
        {
            var preferences = new Preferences(dir, Folder, () => false, _ => { });
            Assert.True(preferences.UseTheme(id));
            preferences.SetAccent("#0078D4");
            return preferences.Theme;
        }
        finally { Directory.Delete(dir, true); }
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
        string json = new Theme().ToJson();
        Assert.DoesNotContain("bar", json);
        Assert.DoesNotContain("glint", json);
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
