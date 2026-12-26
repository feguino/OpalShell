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

    [Theory]
    [InlineData("")]
    [InlineData("{ \"theme\": \"mi")]
    [InlineData("\0\0\0\0\0\0")] // what a power cut can leave
    [InlineData("null")]
    [InlineData("{ \"version\": 99 }")]
    public void Damaged_file_is_replaced_by_the_backup(string damage)
    {
        Settings.Change(File_, s => s with { Theme = "old" }, _ => { });
        Settings.Change(File_, s => s with { Theme = "mine", Pins = ["a"] }, _ => { });
        File.WriteAllText(File_, damage);
        var logged = new List<string>();
        Settings s = Settings.Load(File_, logged.Add);
        Assert.Equal("mine", s.Theme);
        Assert.Equal(["a"], s.Pins);
        Assert.Contains("Restored the backup", Assert.Single(logged));
        Assert.Equal(damage, File.ReadAllText(File_ + ".bad"));
        Assert.Equal("mine", Settings.Load(File_, _ => Assert.Fail("logged")).Theme);
    }

    [Fact]
    public void Change_to_a_file_damaged_since_startup_keeps_the_rest()
    {
        Settings.Change(File_, s => s with { Theme = "mine" }, _ => { });
        File.WriteAllText(File_, "{");
        Assert.True(Settings.Load(File_, _ => { }) is { AutoHide: false, HideTaskbar: false }); // only if asked for
        Settings.Change(File_, s => s with { Previews = false, AutoHide = true, HideTaskbar = true }, _ => { });
        Assert.True(Settings.Load(File_, _ => Assert.Fail("logged")) is { Theme: "mine", Previews: false, AutoHide: true, HideTaskbar: true });
    }

    [Fact]
    public void Hand_edits_are_backed_up_when_loaded()
    {
        Settings.Load(File_, _ => { });
        File.WriteAllText(File_, """{ "theme": "edited" } // note""");
        Settings.Load(File_, _ => { });
        File.WriteAllText(File_, "{");
        Assert.Equal("edited", Settings.Load(File_, _ => { }).Theme);
        Assert.Contains("// note", File.ReadAllText(File_));
    }

    [Fact]
    public void Two_damaged_files_give_the_defaults()
    {
        File.WriteAllText(File_, "{");
        File.WriteAllText(Settings.BackupOf(File_), "[");
        var logged = new List<string>();
        Assert.Equal(new Settings().Pins, Settings.Load(File_, logged.Add).Pins);
        Assert.Contains("Using defaults", logged[^1]);
        Settings.Load(File_, _ => Assert.Fail("logged"));
    }

    [Fact]
    public void A_backup_that_cant_be_written_doesnt_stop_saving()
    {
        Directory.CreateDirectory(Settings.BackupOf(File_)); // in the way
        var logged = new List<string>();
        Settings.Change(File_, s => s with { Theme = "mine" }, logged.Add);
        Assert.NotEmpty(logged);
        Assert.Equal("mine", Settings.Load(File_, _ => { }).Theme);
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
