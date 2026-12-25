using System.Text.Json;
using OpalShell.Core;

public sealed class SettingsTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("opalshell-test").FullName;
    string File_ => Path.Combine(dir, "settings.json");
    public void Dispose() => Directory.Delete(dir, true);

    [Fact]
    public void First_run_writes_defaults_that_load_again()
    {
        Settings first = Settings.Load(File_, _ => { });
        Settings again = Settings.Load(File_, _ => Assert.Fail("logged"));
        Assert.Equal(first.Pins, again.Pins);
    }

    [Fact]
    public void Saving_pins_keeps_other_edits()
    {
        File.WriteAllText(File_, """{ "theme": "mine", "pins": ["a"] }""");
        Settings.Change(File_, s => s with { Pins = ["b", "a"] }, _ => Assert.Fail("logged"));
        Settings s = Settings.Load(File_, _ => { });
        Assert.Equal("mine", s.Theme);
        Assert.Equal(["b", "a"], s.Pins);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{ \"version\": 99 }")]
    public void Unreadable_file_is_kept(string text)
    {
        File.WriteAllText(File_, text);
        string? logged = null;
        Assert.NotEmpty(Settings.Load(File_, m => logged = m).Pins);
        Assert.NotNull(logged);
        Assert.Equal(text, File.ReadAllText(File_ + ".bad"));
    }

    [Fact]
    public void Theme_values_are_limited()
    {
        Theme t = Theme.Parse("""{ "iconSize": 9000, "magnification": 0, "tint": [] }""");
        Assert.Equal(128, t.IconSize);
        Assert.Equal(1, t.Magnification);
        Assert.NotEmpty(t.Tint);
    }

    [Fact]
    public void Bundled_theme_loads()
    {
        Theme t = Theme.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "opal.json")));
        Assert.Equal("Opal", t.Name);
        Assert.Equal(3, t.Border.Count);
    }

    [Fact]
    public void Colours_parse()
    {
        Assert.Equal(new Argb(255, 1, 2, 3), Argb.Parse("#010203"));
        Assert.Equal(new Argb(128, 1, 2, 3), Argb.Parse("#80010203"));
        Assert.Throws<JsonException>(() => Argb.Parse("red"));
    }
}
