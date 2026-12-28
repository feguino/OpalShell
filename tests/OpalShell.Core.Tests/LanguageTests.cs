using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpalShell.Core;

public sealed class LanguageTests : IDisposable
{
    readonly string bundled = Directory.CreateTempSubdirectory("opal-bundled").FullName, user = Directory.CreateTempSubdirectory("opal-user").FullName;
    readonly List<string> log = [];

    public void Dispose() { Directory.Delete(bundled, true); Directory.Delete(user, true); }

    LanguageStore Store(string windows = "en-GB") => new(bundled, user, () => CultureInfo.GetCultureInfo(windows), log.Add);
    static void Put(string folder, string id, string json) => File.WriteAllText(Path.Combine(folder, id + ".json"), json);

    // ---------- the files in "languages" ----------

    static readonly string Root = FindRoot();

    static string FindRoot()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "OpalShell.slnx"))) folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException("OpalShell.slnx");
        return folder;
    }

    public static TheoryData<string> Files => new(Directory.GetFiles(Path.Combine(Root, "languages")).Select(f => Path.GetFileName(f)!));

    [Theory, MemberData(nameof(Files))]
    public void A_language_file_is_named_by_its_code(string file)
    {
        Assert.Matches("^[a-z]{2,3}(-[A-Z][a-z]{3})?(-[A-Z]{2})?\\.json$", file);
        Assert.False(CultureInfo.GetCultureInfo(Path.GetFileNameWithoutExtension(file)).EnglishName.StartsWith("Unknown"), "There is no such language.");
    }

    [Theory, MemberData(nameof(Files))]
    public void Every_translated_text_can_be_used(string file)
    {
        string json = File.ReadAllText(Path.Combine(Root, "languages", file));
        Language language = Language.Parse(Path.GetFileNameWithoutExtension(file), json, out var problems);
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(language.Has(Language.NameKey), "\"language\" is missing.");
        using var document = JsonDocument.Parse(json);
        Assert.Empty(document.RootElement.EnumerateObject().GroupBy(p => p.Name).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [Theory, MemberData(nameof(Files))]
    public void Every_underlined_letter_is_there_and_used_once(string file)
    {
        Language language = Language.Parse(Path.GetFileNameWithoutExtension(file), File.ReadAllText(Path.Combine(Root, "languages", file)), out _);
        var letters = new Dictionary<string, string>();
        foreach (var (name, english) in Language.Source)
        {
            MatchCollection found = Regex.Matches(language.Of(name), "_(.)");
            Assert.True(found.Count == (english.Contains('_') ? 1 : 0), $"\"{name}\" needs {(english.Contains('_') ? "one" : "no")} \"_\", which goes before the letter for the keyboard.");
            if (found.Count == 0) continue;
            string letter = found[0].Groups[1].Value.ToUpperInvariant();
            Assert.True(letters.TryAdd(letter, name), $"\"{name}\" and \"{letters[letter]}\" both use the letter {letter}.");
        }
    }

    // ---------- the code ----------

    static IEnumerable<(string File, string Text)> Code() => new[] { "*.cs", "*.xaml" }.SelectMany(p => Directory.EnumerateFiles(Path.Combine(Root, "src"), p, SearchOption.AllDirectories))
        .Where(f => !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]")).Select(f => (Path.GetRelativePath(Root, f), File.ReadAllText(f)));

    [Fact]
    public void The_code_and_the_English_file_have_the_same_names()
    {
        string all = string.Join("\n", Code().Select(c => c.Text));
        var asked = Regex.Matches(all, @"Words\.Of\(""([\w.]+)""|\{local:Word ([\w.]+)\}").Select(m => m.Groups[1].Value + m.Groups[2].Value).ToHashSet();
        Assert.NotEmpty(asked);
        Assert.Empty(asked.Except(Language.Source.Keys));
        Assert.DoesNotContain(Language.Source.Keys, n => n != Language.NameKey && !asked.Contains(n) && !all.Contains($"\"{n}\""));
    }

    [Fact]
    public void There_is_no_visible_text_in_the_code()
    {
        var menus = new Regex(@"AppendMenuW\([^;\n]*""[^""\n]*[A-Za-z]{2}[^""\n]*""\);");
        var windows = new Regex(@"(?<![\w.])(Text|Content|Title|Header|ToolTip|AutomationProperties\.\w+)=""(?!\{)[^""]*[A-Za-z]{2}[^""]*""");
        Assert.Empty(Code().SelectMany(c => (c.File.EndsWith(".xaml") ? windows : menus).Matches(c.Text).Select(m => m.Value).Where(t => !t.Contains("Words.Of(") && !t.Contains("LiveSetting")).Select(t => $"{c.File}: {t}")));
    }

    // ---------- loading ----------

    [Fact]
    public void Missing_text_is_in_English()
    {
        Put(bundled, "fr", """{ "language": "Français", "menu.quit": "Quitter" }""");
        Language french = Store().Load("fr");
        Assert.Equal(("fr", "Français", false), (french.Id, french.Name, french.RightToLeft));
        Assert.Equal("Quitter", french.Of("menu.quit"));
        Assert.Equal("Pin to Dock", french.Of("menu.pin"));
        Assert.Empty(log);
    }

    [Fact]
    public void A_text_that_cannot_be_used_is_in_English_and_the_rest_is_kept()
    {
        Language language = Language.Parse("fr", """
            { "menu.pin": "Épingler", "menu.pni": "?", "menu.unpin": " ", "menu.add": null, "dock.openWith": "Ouvrir", "launcher.said.added": "{0} {1}",
              "bar.sound": "{0} {", "bar.battery": "{0:N}", "calendar.today": "{0}", "launcher.title.found": "{1} : {0}" }
            """, out var problems);
        Assert.Equal(8, problems.Count);
        Assert.Contains(problems, p => p.Contains("menu.pni"));
        Assert.Equal("Épingler", language.Of("menu.pin"));
        Assert.Equal("Open with Paint", language.Of("dock.openWith", "Paint"));
        Assert.Equal("Sound: 5%", language.Of("bar.sound", 5));
        Assert.Equal("Today", language.Of("calendar.today"));
        Assert.Equal("word : 3", language.Of("launcher.title.found", 3, "word")); // placeholders may move
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{ "menu.pin": 1 }""")]
    [InlineData("""{ "menu.pin": { "run": "calc.exe" } }""")]
    public void A_damaged_file_leaves_English(string json)
    {
        Put(user, "fr", json);
        Assert.Same(Language.English, Store().Load("fr"));
        Assert.Single(log);
        Assert.DoesNotContain(Store().List(), l => l.Id == "fr");
    }

    [Fact]
    public void A_name_with_braces_is_shown_as_it_is() => Assert.Equal("Open with {1} {x}", Language.English.Of("dock.openWith", "{1} {x}"));

    [Fact]
    public void The_users_own_file_comes_first()
    {
        Put(bundled, "fr", """{ "language": "Français", "menu.quit": "A" }""");
        Put(user, "fr", """{ "language": "Mon français", "menu.quit": "B" }""");
        Assert.Equal("B", Store().Load("fr").Of("menu.quit"));
        Assert.Equal(["English", "Mon français"], Store().List().Select(l => l.Name));
        Put(user, "en", """{ "menu.quit": "Bye" }""");
        Assert.Equal("Bye", Store().Load("").Of("menu.quit"));
    }

    [Theory]
    [InlineData("es-MX", "es")]
    [InlineData("es-ES", "es")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "en")]
    [InlineData("en-US", "en")]
    [InlineData("de-DE", "en")]
    public void Without_a_choice_it_follows_Windows(string windows, string expected)
    {
        foreach (string id in new[] { "es", "pt-BR" }) Put(bundled, id, "{}");
        Assert.Equal(expected, Store(windows).Load("").Id);
        Assert.Equal("es", Store(windows).Load("es").Id);
        Assert.Empty(log);
    }

    [Fact]
    public void A_choice_never_leaves_the_folders()
    {
        Put(Path.GetTempPath(), "opal-outside", """{ "menu.quit": "?" }""");
        try { Assert.Same(Language.English, Store().Load(@"..\opal-outside")); }
        finally { File.Delete(Path.Combine(Path.GetTempPath(), "opal-outside.json")); }
        Assert.Same(Language.English, Store().Load("gone"));
    }

    [Theory]
    [InlineData("ar", true)]
    [InlineData("he", true)]
    [InlineData("fr", false)]
    public void It_knows_which_languages_are_written_from_right_to_left(string id, bool expected) => Assert.Equal(expected, Language.Parse(id, "{}", out _).RightToLeft);

    [Fact]
    public void The_choice_is_saved()
    {
        Preferences New() => new(user, bundled, () => false, log.Add);
        Assert.Equal("", New().Language);
        New().SetLanguage("es");
        Assert.Equal("es", New().Language);
    }

    // ---------- from right to left ----------

    [Fact]
    public void The_menu_bar_starts_at_the_right()
    {
        BarLayout plain = BarLayout.Create(1000, new(1), ("app", 100), [("sound", 30), ("clock", 90)]), mirrored = BarLayout.Create(1000, new(1), ("app", 100), [("sound", 30), ("clock", 90)], mirrored: true);
        Assert.Equal(plain.Cells.Select(c => c.Key), mirrored.Cells.Select(c => c.Key));
        Assert.Equal(1000 - 6, mirrored.Find("app")!.Value.Right);
        Assert.Equal(6, mirrored.Find("clock")!.Value.X);
        Assert.Equal("clock", mirrored.At(10, 5));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public void The_launcher_starts_at_the_right(double scale)
    {
        LauncherLayout plain = LauncherLayout.Create(9, new(0, 0, 1920, 1040), scale) with { AccountWidth = 150 }, l = plain with { Mirrored = true };
        Assert.Equal(plain.Search.Mirror(plain.Width), l.Search);
        foreach (LauncherButton b in Enum.GetValues<LauncherButton>())
        {
            Assert.Equal(plain.Button(b).Mirror(plain.Width), l.Button(b));
            Assert.Equal(b, l.ButtonAt(l.Button(b).X + 1, l.Button(b).Y + 1));
        }
        Assert.Equal(l.View.Width, l.Cell(0).Right);
        for (int i = 0; i < 9; i++)
        {
            Box c = l.Cell(i);
            int y = l.View.Y + c.Y + 5;
            Assert.Equal(i, l.At(l.View.X + c.X, y, 0));
            Assert.Equal(i, l.At(l.View.X + c.Right - 1, y, 0));
            Assert.Equal(new LauncherPlace(i, false, false), l.Place(l.View.X + c.Right - 2, y, 0, true)); // the first half is the right one
            Assert.Equal(new LauncherPlace(i, true, false), l.Place(l.View.X + c.X + c.Width / 2, y, 0, true));
            Assert.Equal(new LauncherPlace(i + 1, false, true), l.Place(l.View.X + c.X + 2, y, 0, true));
        }
        Assert.Equal(l.Cell(3).Right, l.Mark(new(3, false, false)).X);
        Assert.Equal(l.Cell(3).X, l.Mark(new(4, false, true)).X);
        Assert.Equal(plain.Cell(3).Right, plain.Mark(new(4, false, true)).X);
    }

    [Fact]
    public void A_longer_button_takes_its_room_from_the_search_box()
    {
        LauncherLayout l = LauncherLayout.Create(9, new(0, 0, 1920, 1040), 1);
        LauncherLayout wide = l with { ToggleWidth = l.ToggleWidth + 60 };
        Assert.Equal(l.Search.Width - 60, wide.Search.Width);
        Assert.Equal(10, wide.Button(LauncherButton.All).X - wide.Search.Right);
        Assert.Equal(l.Button(LauncherButton.All).Right, wide.Button(LauncherButton.All).Right);
    }

    [Fact]
    public void Previews_start_at_the_right()
    {
        PreviewLayout plain = PreviewLayout.Create(3, 1, 2000), mirrored = PreviewLayout.Create(3, 1, 2000, mirrored: true);
        Assert.Equal(plain.Width, mirrored.Width);
        Assert.Equal(plain.Width - plain.Cards[0].Area.X, mirrored.Cards[0].Area.Right);
        Assert.True(mirrored.Cards[0].Close.Right < mirrored.Cards[0].Title.X);
    }

    [Fact]
    public void The_dock_starts_at_the_right_only_at_the_bottom()
    {
        DockGeometry g = DockGeometry.Create(new Theme(), 5, 2, 1.25, mirrored: true);
        Assert.True(g.Mirrored);
        Assert.Equal((0, 7), g.FromWindow(g.Width - 1, 7));
        Assert.Equal(new Box(g.Width - 30, 5, 20, 10), g.Area(10, 5, 30, 15));
        Assert.False(DockGeometry.Create(new Theme(), 5, 2, 1.25, DockPosition.Left, mirrored: true).Mirrored);
    }
}
