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
    public void Changes_by_the_settings_window_reach_the_dock()
    {
        Preferences dock = Open(), window = Open();
        dock.SavePins(["a"]);
        window.Reload();
        window.UseTheme("pearl");
        window.SetPreviews(false);
        window.SetIconSet(false);
        dock.Reload();
        Assert.True(dock is { ThemeId: "pearl", Previews: false, IconSet: false, MatchWindows: false });
        Assert.False(dock.Theme.IsDark);
        Assert.Equal(["a"], dock.Pins);
        window.SetMatchWindows(true);
        dock.Reload();
        Assert.True(dock is { ThemeId: "opal", MatchWindows: true });
    }

    [Fact]
    public void Own_sizes_stay_when_the_theme_changes()
    {
        Preferences p = Open();
        double spacing = p.Theme.Spacing;
        p.SetAdjustments(new Adjustments { IconSize = 70 }.With(Adjustable.Magnification, 9));
        Assert.True(p.Theme is { IconSize: 70, Magnification: 2.5 });
        Assert.Equal(spacing, p.Theme.Spacing);
        p.UseTheme("pearl");
        Assert.Equal(70, p.Theme.IconSize);
        p.TryOut(Adjustable.IconSize, 90);
        Assert.Equal(90, p.Theme.IconSize);
        Assert.Equal(70, Open().Theme.IconSize); // only tried
        light = false;
        p.SetMatchWindows(true);
        Assert.True(p is { ThemeId: "opal", Theme.IconSize: 90 });
        p.SetAdjustments(new());
        Assert.Equal(new ThemeStore(AppContext.BaseDirectory, dir, Assert.Fail).TryLoad("opal")!.ToJson(), Open().Theme.ToJson());
    }

    [Fact]
    public void Profiles_carry_own_sizes_and_replace_them()
    {
        Preferences p = Open();
        p.SetAdjustments(new() { IconSize = 70 });
        p.Import(Profile.Create([], new Theme { Name = "Theirs", IconSize = 50 }));
        Assert.Equal(50, Open().Theme.IconSize);
        p.Import(Profile.Parse(File.ReadAllText(p.BackupFile)));
        Assert.Equal(70, Open().Theme.IconSize);
        Assert.False(p.Adjustments.Any);
    }

    [Fact]
    public async Task Two_processes_may_save_and_read_at_once()
    {
        Preferences dock = Open(), window = Open();
        Task reading = Task.Run(() => { for (int i = 0; i < 60; i++) dock.Reload(); });
        for (int i = 0; i < 30; i++) window.SetPreviews(i % 2 == 0);
        await reading;
        dock.Reload();
        Assert.False(dock.Previews);
    }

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
