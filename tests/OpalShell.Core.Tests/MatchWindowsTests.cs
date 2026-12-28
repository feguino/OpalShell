using OpalShell.Core;

public sealed class MatchWindowsTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    bool light;
    Argb? windows = Argb.Parse("#0078D4");
    public void Dispose() => Directory.Delete(dir, true);

    Preferences Open() => new(dir, AppContext.BaseDirectory, () => light, _ => { }, () => windows); // the bundled themes are copied there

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
        window.SetIconPack("");
        dock.Reload();
        Assert.True(dock is { ThemeId: "pearl", Previews: false, IconPack: "", MatchWindows: false });
        Assert.False(dock.Theme.IsDark);
        Assert.Equal(["a"], dock.Pins);
        window.SetMatchWindows(true);
        dock.Reload();
        Assert.True(dock is { ThemeId: "opal", MatchWindows: true });
    }

    [Fact]
    public void Accent_color_comes_from_the_theme_Windows_or_the_user()
    {
        Preferences p = Open();
        Argb own = p.Theme.ActiveIndicator;
        Assert.False(p.FollowWindows());
        p.SetAccent("windows");
        Assert.Equal(windows, p.Theme.ActiveIndicator);
        Assert.False(p.FollowWindows());
        windows = Argb.Parse("#FFE81123");
        Assert.True(p.FollowWindows());
        Assert.Equal(windows, p.Theme.ActiveIndicator);
        p.UseTheme("pearl");
        Assert.Equal(windows, p.Theme.ActiveIndicator);
        windows = null; // Windows doesn't say
        Assert.True(p.FollowWindows());
        Assert.Equal(p.LoadTheme("pearl")!.ActiveIndicator, p.Theme.ActiveIndicator);
        p.SetAccent("#107c10");
        Assert.Equal("#107C10", Open().Accent);
        Assert.Equal(Argb.Parse("#107C10"), Open().Theme.ActiveIndicator);
        p.UseTheme("opal");
        p.SetAccent("nonsense");
        Assert.Equal(("theme", own), (Open().Accent, Open().Theme.ActiveIndicator));
    }

    [Theory]
    [InlineData("opal")]
    [InlineData("pearl")]
    [InlineData("onyx")]
    public void Any_accent_color_can_be_seen(string id)
    {
        Preferences p = Open();
        p.UseTheme(id);
        foreach (string color in new[] { "#000000", "#FFFFFF", "#0000FF", "#FFFF00", "#808080", "#232840" })
        {
            p.SetAccent(color);
            Assert.InRange(Theme.Contrast(p.Theme.ActiveIndicator, p.Theme.LabelBackground), 3, 21);
        }
    }

    [Fact]
    public void Dates_and_delays_are_kept_within_limits()
    {
        Preferences p = Open();
        Assert.Equal((100, 800, "", null), (p.ShowDelay, p.HideDelay, p.DateFormat, p.FirstDay));
        p.SetDelays(-5, 99999);
        p.SetDateFormat(" HH:mm\n");
        p.SetFirstDay(DayOfWeek.Monday);
        p = Open();
        Assert.Equal((0, 2000, "HH:mm", DayOfWeek.Monday), (p.ShowDelay, p.HideDelay, p.DateFormat, p.FirstDay));
        File.WriteAllText(Path.Combine(dir, "settings.json"), """{ "firstDay": "someday", "dateFormat": null, "accent": null }""");
        p = Open();
        Assert.Equal((100, 800, "", null, "theme"), (p.ShowDelay, p.HideDelay, p.DateFormat, p.FirstDay, p.Accent));
    }

    [Fact]
    public void Ways_to_hide_are_kept_and_old_files_keep_their_meaning()
    {
        Assert.Equal(HideWhen.Never, Open().Hide);
        foreach (HideWhen when in new[] { HideWhen.Overlapped, HideWhen.Always, HideWhen.Never })
        {
            Open().SetHide(when);
            Assert.Equal(when, Open().Hide);
        }
        File.WriteAllText(Path.Combine(dir, "settings.json"), """{ "autoHide": true }""");
        Assert.Equal(HideWhen.Always, Open().Hide);
        File.WriteAllText(Path.Combine(dir, "settings.json"), """{ "autoHide": false }""");
        Assert.Equal(HideWhen.Never, Open().Hide);
    }

    [Fact]
    public void A_dock_that_hides_can_show_itself_when_it_is_wanted()
    {
        Preferences p = Open();
        Assert.Equal((false, false, false), (p.ShowOnDesktop, p.ShowWithLauncher, p.FollowsDesktop));
        p.SetShowOnDesktop(true);
        Assert.Equal((true, false, false), (Open().ShowOnDesktop, Open().ShowWithLauncher, p.FollowsDesktop)); // the dock is always there
        p.SetHide(HideWhen.Always);
        Assert.True(p.FollowsDesktop);
        p.SetShowOnDesktop(false);
        p.SetShowWithLauncher(true);
        Assert.Equal((false, true, false), (Open().ShowOnDesktop, Open().ShowWithLauncher, p.FollowsDesktop));
    }

    [Fact]
    public void Windows_are_followed_only_while_something_hides_for_them()
    {
        Preferences p = Open();
        Assert.Equal((HideWhen.Never, false), (p.BarHide, p.HidesForWindows));
        p.SetBarHide(HideWhen.Overlapped);
        Assert.Equal((HideWhen.Overlapped, false), (Open().BarHide, p.HidesForWindows)); // there is no menu bar
        p.SetMenuBar(true);
        Assert.True(p.HidesForWindows);
        p.SetBarHide(HideWhen.Always);
        Assert.False(p.HidesForWindows);
        p.SetHide(HideWhen.Overlapped);
        Assert.True(p.HidesForWindows);
        foreach (string odd in new[] { "\"sometimes\"", "\"7\"", "null" })
        {
            File.WriteAllText(Path.Combine(dir, "settings.json"), $"{{ \"barHide\": {odd} }}");
            Assert.Equal(HideWhen.Never, Open().BarHide);
        }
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
