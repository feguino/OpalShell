using OpalShell.Core;

public class LauncherPinsTests
{
    static readonly InstalledApp[] apps = [.. "abcdef".Select(c => new InstalledApp(c.ToString(), "App " + c))];
    static readonly LauncherPins none = LauncherPins.From(null);

    static string Shown(LauncherPins pins) => string.Join(" ", pins.Arrange(apps).Select(i => i.Folder == null ? i.Target : $"{i.Name}({string.Concat(i.Inside.Select(a => a.Target))})"));
    static LauncherPins Pinned(string targets) => targets.Aggregate(none, (pins, c) => pins.Pin(c.ToString()));

    [Fact]
    public void Pins_keep_the_order_of_the_user()
    {
        Assert.Equal("", Shown(none));
        LauncherPins pins = Pinned("dba");
        Assert.Equal("d b a", Shown(pins));
        Assert.Same(pins, pins.Pin("B"));
        Assert.Equal("d a", Shown(pins.Unpin("B")));
        Assert.Same(pins, pins.Unpin("f"));
    }

    [Theory]
    [InlineData("a", "c", "b a c d")]
    [InlineData("d", "a", "d a b c")]
    [InlineData("a", null, "b c d a")]
    [InlineData("b", "c", "a b c d")]
    [InlineData("b", "b", "a b c d")]
    [InlineData("x", "a", "a b c d")]
    public void Moves(string target, string? before, string shown) => Assert.Equal(shown, Shown(Pinned("abcd").Move(target, before)));

    [Fact]
    public void A_folder_takes_the_place_of_the_app_it_was_made_on()
    {
        var (pins, made) = Pinned("abcd").CreateFolder("c", "A");
        Assert.Equal("b New folder(ac) d", Shown(pins));
        (pins, made) = pins.Rename(made, "Work");
        Assert.Equal("b d Work(ac)", Shown(pins.Move(made.Target, null)));
        Assert.Equal("b c a d", Shown(pins.Ungroup(made)));
        Assert.Equal("a b New folder(e)", Shown(Pinned("ab").CreateFolder("e").Pins)); // it wasn't pinned
        Assert.Equal("New folder(a)", Shown(Pinned("a").CreateFolder("a", "A").Pins));
    }

    [Fact]
    public void An_app_is_in_one_place_only()
    {
        var (pins, _) = none.CreateFolder("a", "b");
        (pins, var second) = pins.CreateFolder("c", "A");
        Assert.Equal(["b"], pins.List[0].Apps);
        (pins, second) = pins.Add(second, "b"); // the first is empty now
        Assert.Equal(second, Assert.Single(pins.List));
        Assert.Equal(["c", "A", "b"], second.Apps);
        Assert.Same(pins, pins.Add(second, "B").Pins);
        (pins, second) = Pinned("abc").CreateFolder("a");
        Assert.Equal("New folder(ac) b", Shown(pins.Add(second, "c").Pins));
    }

    [Fact]
    public void Taking_apps_out_leaves_the_rest_until_the_last()
    {
        LauncherPins pins = Pinned("ab").CreateFolder("a", "c").Pins;
        pins = pins.TakeOut("A"); // the one that the folder's target is made of
        Assert.Equal("New folder(c) a b", Shown(pins));
        Assert.Null(pins.FolderOf("a"));
        Assert.Equal("a b", Shown(pins.Unpin("c")));
        Assert.Equal("c a b", Shown(pins.TakeOut("c")));
        Assert.Same(pins, pins.TakeOut("b"));
    }

    [Theory]
    [InlineData("  Games ", "Games")]
    [InlineData("", "New folder")]
    [InlineData(" \t", "New folder")]
    [InlineData("a\nb", "a b")]
    [InlineData("123456789 123456789 123456789 123456789 123", "123456789 123456789 123456789 123456789")]
    [InlineData("123456789 123456789 123456789 123456789\U0001F600", "123456789 123456789 123456789 123456789")] // not half a character
    public void Names_are_tidy(string typed, string name)
    {
        var (pins, made) = none.CreateFolder("a");
        Assert.Equal(name, pins.Rename(made, typed).Changed.Name);
        Assert.Equal(name, LauncherPins.From([new(typed, ["a"])]).List[0].Name);
    }

    [Fact]
    public void Apps_that_are_gone_keep_their_place()
    {
        LauncherPins pins = LauncherPins.From([new("Old", ["gone"]), new(null, ["gone 2"]), new("Mixed", ["gone 3", "a"])]);
        Assert.Equal("Mixed(a)", Shown(pins));
        Assert.Equal(3, pins.List.Count);
    }

    [Fact]
    public void Are_saved_and_survive_careless_edits()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName, file = Path.Combine(folder, "settings.json");
        try
        {
            LauncherPins Read() => Open().LauncherPins;
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Empty(Read().List);
            Open().SetLauncherPins(Pinned("ca").CreateFolder("a", "b").Pins);
            Open().SetBadges(false); // other changes keep them
            Assert.Equal("c New folder(ab)", Shown(Read()));
            Assert.DoesNotContain("opalshell:folder", File.ReadAllText(file));
            Assert.DoesNotContain("launcherFolders", File.ReadAllText(file));

            File.WriteAllText(file, """{ "launcherPins": [null, {}, { "name": "x", "apps": [null, " ", "a", "A"] }, { "apps": ["a"] }, { "apps": ["b"] }, { "apps": ["c", "d"] }] }""");
            Assert.Equal("x(a) b New folder(cd)", Shown(Read()));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Folders_from_before_there_were_pins_are_kept()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName, file = Path.Combine(folder, "settings.json");
        try
        {
            File.WriteAllText(file, """{ "launcherFolders": [{ "name": "Work", "apps": ["a", "b"] }] }""");
            var preferences = new Preferences(folder, folder, () => false, _ => { });
            Assert.Equal("Work(ab)", Shown(preferences.LauncherPins));
            preferences.SetLauncherPins(preferences.LauncherPins.Unpin("a").Unpin("b"));
            preferences.Reload();
            Assert.Empty(preferences.LauncherPins.List); // the old ones don't come back
        }
        finally { Directory.Delete(folder, true); }
    }
}
