namespace OpalShell.Core.Tests;

public class AccessTests
{
    [Theory]
    [InlineData("Ctrl+Alt+D", "Ctrl+Alt+D")]
    [InlineData("shift + WIN + f12", "Win+Shift+F12")]
    [InlineData("alt+space", "Alt+Space")]
    [InlineData("Ctrl+1", "Ctrl+1")]
    [InlineData("Shift+D", null)] // would get in the way of typing
    [InlineData("D", null)]
    [InlineData("F5", null)]
    [InlineData("Ctrl+", null)]
    [InlineData("Ctrl+Home", null)]
    [InlineData("Hyper+D", null)]
    [InlineData("", null)]
    public void Reads_and_writes_shortcuts(string text, string? expected) =>
        Assert.Equal(expected, Shortcut.TryParse(text, out Shortcut? s) ? s.ToString() : null);

    [Fact]
    public void The_shortcut_is_saved_and_can_be_off()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName;
        try
        {
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Equal("Ctrl+Alt+D", Open().Shortcut.ToString());
            Open().SetShortcut(new(ShortcutKeys.Win | ShortcutKeys.Shift, 'K'));
            Assert.Equal("Win+Shift+K", Open().Shortcut.ToString());
            Open().SetShortcut(null);
            Assert.Null(Open().Shortcut);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void A_contrast_theme_only_uses_the_users_colours_and_nothing_see_through()
    {
        Argb back = Argb.Parse("#000000"), text = Argb.Parse("#FFFFFF"), highlight = Argb.Parse("#FFFF00");
        Theme t = new Theme { IconSize = 60 }.WithContrast(back, text, highlight);
        Assert.Equal(60, t.IconSize);
        Assert.Equal([back], t.Tint);
        Assert.All(new[] { t.Border[0], t.Indicator, t.Separator, t.Label }, c => Assert.Equal(text, c));
        Assert.Equal((highlight, back), (t.ActiveIndicator, t.LabelBackground));
    }

    [Fact]
    public void Pins_can_be_moved_one_place_at_a_time()
    {
        var model = new DockModel(["a", "b", "c"]);
        Assert.True(model.Step("a", 1));
        Assert.Equal(["b", "a", "c"], model.Pins);
        Assert.True(model.Step("c", -1));
        Assert.Equal(["b", "c", "a"], model.Pins);
        Assert.False(model.Step("b", -1));
        Assert.False(model.Step("a", 1));
        Assert.False(model.Step("not pinned", 1));
    }
}
