namespace OpalShell.Core.Tests;

public class ScreenTests
{
    static readonly Screen Side = new("side", 1, new(1920, -476, 1080, 1920), new(1920, -476, 1080, 1872), false);
    static readonly Screen Main = new("Main one", 2, new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), true);

    [Theory]
    [InlineData("main", "Main one")]
    [InlineData("MAIN ONE", "Main one")]
    [InlineData("side", "side")]
    [InlineData("unplugged", "Main one")]
    [InlineData("all", "side,Main one")]
    public void Picks_the_screens_for_a_choice(string choice, string expected) =>
        Assert.Equal(expected, string.Join(",", Screen.Pick([Side, Main], choice).Select(s => s.Id)));

    [Fact]
    public void Copes_with_no_main_screen_or_none_at_all()
    {
        Assert.Equal([Side], Screen.Pick([Side], "main"));
        Assert.Empty(Screen.Pick([], "main"));
        Assert.Empty(Screen.Pick([], "all"));
    }

    [Fact]
    public void The_choice_is_saved()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName;
        try
        {
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Equal(Screen.MainScreen, Open().Screen);
            Open().SetScreen("side");
            Assert.Equal("side", Open().Screen);
            File.WriteAllText(Path.Combine(folder, "settings.json"), """{ "screen": null }""");
            Assert.Equal(Screen.MainScreen, Open().Screen);
        }
        finally { Directory.Delete(folder, true); }
    }
}
