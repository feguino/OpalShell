using OpalShell.Core;

public sealed class LookTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opal").FullName;
    public void Dispose() => Directory.Delete(dir, true);
    Preferences Open() => new(dir, AppContext.BaseDirectory, () => true, _ => { });

    static byte[] Pixel(byte grey, byte cover) => [grey, grey, grey, cover];

    [Fact]
    public void Full_colours_at_soft_edges_are_weakened_once()
    {
        byte[] icon = [.. Pixel(200, 255), .. Pixel(200, 128), .. Pixel(200, 0)];
        Picture.Premultiply(icon);
        byte[] right = [.. Pixel(200, 255), .. Pixel(100, 128), .. Pixel(0, 0)];
        Assert.Equal(right, icon);
        Picture.Premultiply(icon);
        Assert.Equal(right, icon);
    }

    /// <summary>A white square of 10 pixels in the corner of a larger picture.</summary>
    static byte[] Corner(int side)
    {
        var pixels = new byte[side * side * 4];
        for (int y = 0; y < 10; y++) Array.Fill(pixels, (byte)255, y * side * 4, 40);
        return pixels;
    }

    [Theory]
    [InlineData(20)] // smaller than asked: enlarged
    [InlineData(300)]
    public void An_icon_fills_its_place_whatever_border_it_had(int side)
    {
        byte[] icon = Picture.Fit(Corner(side), side, side, 50);
        Assert.Equal(50 * 50 * 4, icon.Length);
        var (left, top, right, bottom) = Picture.Visible(icon, 50, 50);
        Assert.InRange(left, 0, 2);
        Assert.InRange(right, 48, 50);
        Assert.Equal((left, right), (top, bottom));
        Assert.Equal(50, left + right); // in the middle
        Assert.Equal(255, icon[(25 * 50 + 25) * 4 + 3]);
        for (int i = 0; i < icon.Length; i += 4) Assert.True(icon[i] <= icon[i + 3]);
    }

    [Fact]
    public void A_wide_icon_keeps_its_shape_and_an_empty_one_is_no_problem()
    {
        var wide = new byte[40 * 20 * 4];
        Array.Fill(wide, (byte)255);
        var (left, top, right, bottom) = Picture.Visible(Picture.Fit(wide, 40, 20, 80), 80, 80);
        Assert.InRange((right - left) / (double)(bottom - top), 1.9, 2.1);
        Assert.All(Picture.Fit(new byte[40 * 20 * 4], 40, 20, 80), b => Assert.Equal(0, b));
    }

    [Fact]
    public void Transparency_starts_at_the_themes_and_reaches_both_ends()
    {
        Theme t = Theme.Parse("""{ "tint": ["#80102030", "#40102030"], "labelBackground": "#CC000000" }""");
        Assert.Equal((50, 20), (t.Get(Adjustable.Transparency), t.Get(Adjustable.BarTransparency)));
        Assert.Equal(["#80102030", "#40102030"], With(50));
        Assert.Equal(["#40102030", "#20102030"], With(75));
        Assert.Equal(["#FF102030", "#FF102030"], With(0));
        Assert.Equal(["#00102030", "#00102030"], With(100));
        Theme bar = new Adjustments { BarTransparency = 60 }.Apply(t);
        Assert.Equal(["#66000000"], bar.BarTint!.Select(c => c.ToString()));
        Assert.Equal((t.Tint, t.LabelBackground), (bar.Tint, bar.LabelBackground)); // the dock and the panels stay as they are

        IEnumerable<string> With(double value) => new Adjustments { Transparency = value }.Apply(t).Tint.Select(c => c.ToString());
    }

    [Fact]
    public void Background_and_sizes_are_reset_apart_and_kept_between_starts()
    {
        Open().SetAdjustments(new() { IconSize = 60, Transparency = 0, Blur = false });
        Preferences p = Open();
        Assert.True(p.Theme is { IconSize: 60, Blur: false } && p.Theme.Tint.All(c => c.A == 255));
        p.SetAdjustments(p.Adjustments.WithoutBackground());
        Assert.True(Open().Theme is { IconSize: 60, Blur: true });
        p.SetAdjustments(new Adjustments { IconSize = 60, BarTransparency = 10, Blur = false }.WithoutSizes());
        Assert.Equal(new Adjustments { BarTransparency = 10, Blur = false }, Open().Adjustments);
    }

    [Fact]
    public void The_menu_bar_has_its_own_sizes_within_limits()
    {
        Assert.Equal((16, 8), (new Theme().Get(Adjustable.BarItemSize), new Theme().Get(Adjustable.BarItemSpace)));
        Open().SetAdjustments(new() { IconSize = 60, BarItemSize = 99, BarItemSpace = 1, Blur = false });
        Preferences p = Open();
        Assert.Equal((32, 4), (p.Theme.Get(Adjustable.BarItemSize), p.Theme.Get(Adjustable.BarItemSpace)));
        Assert.Equal(new Adjustments { IconSize = 60, Blur = false }, p.Adjustments.WithoutBarSizes());
        Assert.Equal((99, 1), (p.Adjustments.WithoutSizes().WithoutBackground().BarItemSize, p.Adjustments.WithoutSizes().WithoutBackground().BarItemSpace));
    }

    [Fact]
    public void The_menu_bar_grows_with_its_items_but_not_with_the_space_between_them()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 }) // as it was before there were sizes
            Assert.Equal((scale, (int)Math.Round(32 * scale), (int)Math.Round(6 * scale)), (new BarMeasures(scale).Items, new BarMeasures(scale).Height, new BarMeasures(scale).Beside(6)));
        var large = new BarMeasures(1.5, 24, 12);
        Assert.Equal((2.25, 60, 14), (large.Items, large.Height, large.Beside(6)));
        foreach (double space in new[] { 4, 8, 24 }) Assert.Equal(60, new BarMeasures(1.5, 24, space).Height);
        BarLayout bar = BarLayout.Create(1000, large, null, [("clock", 150)]);
        Assert.Equal(new Box(836, 0, 150, 60), bar.Find("clock"));
    }

    [Fact]
    public void The_font_is_inter_unless_another_is_chosen()
    {
        Preferences p = Open();
        Assert.Equal("Inter", p.Font.Name);
        p.SetFont(AppFont.Find("DM-sans"));
        Assert.Equal("DM Sans", Open().Font.Name);
        Assert.Null(AppFont.Find("system").Family);
        Assert.Equal(AppFont.Default, AppFont.Find("gone").Id);
        Assert.Equal(AppFont.Default, AppFont.Find("installed: ").Id);
        Assert.DoesNotContain(AppFont.All, f => f.IsInstalled);
    }

    [Fact]
    public void One_of_the_PCs_own_fonts_is_kept_by_name()
    {
        Open().SetFont(AppFont.Installed("Comic Sans MS"));
        AppFont font = Open().Font;
        Assert.Equal(("Comic Sans MS", true), (font.Name, font.IsInstalled));
        Assert.Equal(AppFont.Installed("Comic Sans MS"), font);
    }

    [Fact]
    public void The_fonts_are_there_in_every_weight_that_is_used()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "OpalShell.slnx"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("OpalShell.slnx");
        foreach (AppFont font in AppFont.All.Where(f => f.Family != null))
            foreach (string weight in new[] { "Regular", "Medium", "SemiBold" }) Assert.True(File.Exists(Path.Combine(root, "fonts", $"{font.Files}-{weight}.ttf")));
    }
}
