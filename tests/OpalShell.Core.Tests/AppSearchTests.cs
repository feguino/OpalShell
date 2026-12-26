using OpalShell.Core;

public class AppSearchTests
{
    static readonly string[] names = ["Access", "Android Studio", "Calculator", "Command Prompt", "Excel", "File Explorer", "Firefox", "Google Chrome", "Intel® Graphics Command Center",
        "Media Player", "Microsoft Edge", "Notepad", "Node.js", "Outlook", "Outlook (classic)", "PowerPoint", "Registry Editor", "Sticky Notes", "Visual Studio Code", "Visual Studio Installer", "Word", "WordCraft", "Édition Photo"];

    static InstalledApp App(string name) => new(name switch { "Registry Editor" => @"shell:AppsFolder\{F38B}\regedit.exe", "Command Prompt" => @"shell:AppsFolder\{1AC1}\cmd.exe", _ => name }, name);
    static string[] Find(string text, params string[] used) =>
        new AppSearch(names.Select(App)).Find(text, t => Array.IndexOf(used, t) is >= 0 and var i ? used.Length - i : 0).Select(a => a.Name).ToArray();

    [Theory]
    [InlineData("exc", "Excel")]
    [InlineData("EXCEL", "Excel")]
    [InlineData("chrome", "Google Chrome")]
    [InlineData("code", "Visual Studio Code")]
    [InlineData("studio code", "Visual Studio Code")]
    [InlineData("code vis", "Visual Studio Code")] // any order
    [InlineData("vsc", "Visual Studio Code")]
    [InlineData("vscode", "Visual Studio Code")]
    [InlineData("point", "PowerPoint")]
    [InlineData("edition", "Édition Photo")]
    [InlineData("nodejs", "Node.js")]
    [InlineData("node.js", "Node.js")]
    [InlineData("regedit", "Registry Editor")]
    [InlineData("cmd", "Command Prompt")]
    [InlineData("(cl", "Outlook (classic)")]
    [InlineData("refox", "Firefox")]
    public void Finds(string text, string name) => Assert.Equal(name, Find(text)[0]);

    [Theory]
    [InlineData("crome", "Google Chrome")] // a letter missing
    [InlineData("chrrome", "Google Chrome")] // one too many
    [InlineData("exvel", "Excel")] // a wrong one
    [InlineData("wrod", "Word")] // two swapped
    [InlineData("calculatro", "Calculator")]
    [InlineData("powerpiont", "PowerPoint")]
    [InlineData("visaul studoi code", "Visual Studio Code")]
    [InlineData("firfx", null)] // two mistakes in a short word
    [InlineData("xyz", null)]
    [InlineData("qqqqqqqq", null)]
    public void Forgives_small_typing_mistakes(string text, string? name) => Assert.Equal(name, Find(text).FirstOrDefault());

    [Fact]
    public void Guesses_only_when_nothing_fits() => Assert.Equal(["Word", "WordCraft"], Find("word"));

    [Fact]
    public void One_letter_finds_the_starts_of_words_first()
    {
        Assert.Equal(["Notepad", "Node.js", "Sticky Notes"], Find("n"));
        Assert.Equal(["Firefox", "Intel® Graphics Command Center"], new AppSearch(new[] { "Firefox", "Intel® Graphics Command Center" }.Select(App)).Find("r", _ => 0).Select(a => a.Name)); // none starts with it
    }

    [Fact]
    public void Apps_used_most_come_first_among_those_that_fit()
    {
        Assert.Equal("Outlook", Find("out")[0]);
        Assert.Equal("Outlook (classic)", Find("out", "Outlook (classic)")[0]);
        Assert.Equal(["Visual Studio Code", "Visual Studio Installer", "Android Studio"], Find("studio", "Visual Studio Code", "Visual Studio Installer"));
        Assert.Equal("Excel", Find("ex", "Firefox")[0]); // "Firefox" doesn't start with it
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Nothing_typed_shows_all(string text) => Assert.Equal(names, Find(text, "Word"));

    [Theory]
    [InlineData("\uD83D")] // half a character
    [InlineData("...")]
    [InlineData("\u0301")]
    public void Odd_text_does_no_harm(string text) => Assert.True(Find(text).Length <= names.Length);

    [Fact]
    public void Use_fades_and_survives_a_restart_and_a_damaged_file()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory("opalshell").FullName, "app-use.json");
        try
        {
            var today = new DateOnly(2026, 12, 26);
            var use = new AppUse(file, _ => Assert.Fail("logged"));
            use.Add("A", today);
            use.Add("a", today)();
            use = new AppUse(file, _ => Assert.Fail("logged"));
            Assert.Equal(2, use.Score("A", today));
            Assert.Equal(1, use.Score("A", today.AddDays(30)), 3);
            Assert.Equal(2, use.Score("A", today.AddDays(-9))); // the clock was wrong
            Assert.Equal(0, use.Score("B", today));
            for (int i = 0; i < 300; i++) use.Add($"app {i}", today);
            Assert.Equal(2, use.Score("A", today));
            Assert.InRange(Enumerable.Range(0, 300).Count(i => use.Score($"app {i}", today) > 0), 1, 200);

            File.WriteAllText(file, "{ \"A\": nonsense");
            int logged = 0;
            use = new AppUse(file, _ => logged++);
            Assert.Equal((0, 1), (use.Score("A", today), logged));
            use.Add("A", today)();
            Assert.Equal(1, new AppUse(file, _ => Assert.Fail("logged")).Score("A", today));
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }
}
