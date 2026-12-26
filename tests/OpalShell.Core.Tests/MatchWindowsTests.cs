using OpalShell.Core;

public sealed class MatchWindowsTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    bool light;
    public void Dispose() => Directory.Delete(dir, true);

    Preferences Open() => new(dir, AppContext.BaseDirectory, () => light, _ => { }); // the bundled themes are copied there

    [Theory]
    [InlineData("opal", true)]
    [InlineData("pearl", false)]
    public void Bundled_themes_are_dark_and_light(string id, bool dark) =>
        Assert.Equal(dark, new ThemeStore(AppContext.BaseDirectory, dir, Assert.Fail).TryLoad(id)!.IsDark);

    [Fact]
    public void It_is_off_until_chosen()
    {
        light = true;
        Preferences p = Open();
        Assert.False(p.MatchWindows);
        Assert.False(p.FollowWindows());
        Assert.Equal("opal", p.ThemeId);
    }

    [Fact]
    public void Theme_follows_Windows_now_and_after_a_restart()
    {
        Preferences p = Open();
        light = true;
        p.SetMatchWindows(true);
        Assert.Equal("pearl", p.ThemeId);
        light = false;
        Assert.True(p.FollowWindows());
        Assert.False(p.FollowWindows()); // Windows announces each change more than once
        Assert.Equal("opal", p.ThemeId);
        light = true;
        Assert.Equal("pearl", Open().ThemeId);
    }

    [Fact]
    public void Choosing_a_theme_stops_matching_but_is_remembered_for_later()
    {
        Theme night = new() { Name = "Night", IconSize = 60 };
        new ThemeStore(AppContext.BaseDirectory, Path.Combine(dir, "themes"), _ => { }).Add(night);
        Preferences p = Open();
        p.SetMatchWindows(true);
        Assert.True(p.UseTheme("night"));
        Assert.False(p.MatchWindows);
        light = true;
        p.SetMatchWindows(true);
        Assert.Equal("pearl", p.ThemeId);
        light = false;
        Assert.Equal("night", Open().ThemeId);
    }

    [Fact]
    public void Turning_it_off_keeps_the_current_theme()
    {
        light = true;
        Preferences p = Open();
        p.SetMatchWindows(true);
        p.SetMatchWindows(false);
        light = false;
        Assert.Equal("pearl", Open().ThemeId);
    }

    [Fact]
    public void A_missing_theme_leaves_the_current_one()
    {
        Settings.Change(Path.Combine(dir, "settings.json"), s => s with { MatchWindows = true, LightTheme = "gone" }, _ => { });
        light = true;
        Assert.Equal("opal", Open().ThemeId);
    }
}
