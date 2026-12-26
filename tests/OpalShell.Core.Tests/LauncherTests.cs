using OpalShell.Core;
using static OpalShell.Core.LauncherMove;

public class LauncherTests
{
    static LauncherLayout Grid(int count, int width = 1920, int height = 1032, double scale = 1) => LauncherLayout.Create(count, new(0, 0, width, height), scale);

    [Theory]
    [InlineData(1920, 1032, 1.0)]
    [InlineData(1080, 1920, 1.0)]
    [InlineData(1366, 728, 1.25)]
    [InlineData(3840, 2100, 2.5)]
    [InlineData(1280, 680, 2.0)]
    public void Always_fits_the_screen(int width, int height, double scale)
    {
        LauncherLayout g = Grid(167, width, height, scale);
        Assert.InRange(g.Width, 1, width);
        Assert.InRange(g.Height, 1, height);
        Assert.True(g.Columns >= 2);
    }

    [Fact]
    public void A_few_apps_need_a_smaller_panel_and_no_scrolling()
    {
        LauncherLayout g = Grid(9);
        Assert.Equal((7, 2, 0), (g.Columns, g.Rows, g.MaxScroll));
        Assert.Equal(1, Grid(0).Rows);
    }

    [Fact]
    public void Finds_the_app_under_the_pointer_also_after_scrolling()
    {
        LauncherLayout g = Grid(167);
        foreach (int scroll in new[] { 0, 50, g.MaxScroll })
        {
            var (first, end) = g.Visible(scroll);
            Assert.True(first < end);
            for (int i = first; i < end; i++)
            {
                Box c = g.Cell(i);
                int x = g.Padding + c.X + c.Width / 2, y = g.View.Y + c.Y + c.Height / 2 - scroll;
                if (g.View.Contains(x, y)) Assert.Equal(i, g.At(x, y, scroll));
            }
        }
        Assert.Equal(-1, g.At(2, 2, 0)); // the margin
        Assert.Equal(-1, g.At(g.Search.X + 5, g.Search.Y + 5, 0));
        Assert.Equal(167, g.Visible(g.MaxScroll).End);
        Assert.Equal(-1, g.At(g.View.Right - 1, g.View.Bottom - 1, g.MaxScroll)); // the last line isn't full
    }

    [Theory]
    [InlineData(0, Left, 0)]
    [InlineData(6, Right, 7)] // on to the next line
    [InlineData(19, Right, 19)]
    [InlineData(3, Up, 3)]
    [InlineData(10, Up, 3)]
    [InlineData(3, Down, 10)]
    [InlineData(13, Down, 19)] // nothing below in this column
    [InlineData(17, Down, 17)]
    [InlineData(5, PageDown, 19)]
    [InlineData(19, PageUp, 5)]
    [InlineData(9, First, 0)]
    [InlineData(9, Last, 19)]
    public void Moves_with_the_keyboard(int from, LauncherMove move, int to) => Assert.Equal(to, Grid(20).Move(from, move)); // lines of 7, 7 and 6

    [Fact]
    public void Scrolls_only_as_far_as_needed()
    {
        LauncherLayout g = Grid(167);
        Assert.Equal(0, g.Reveal(20, 0));
        Assert.Equal(g.CellHeight, g.Reveal(5 * 7, 0));
        Assert.Equal(0, g.Reveal(0, 500));
        Assert.Equal(g.MaxScroll, g.Reveal(166, 0));
        Assert.Equal(-1, Grid(0).Move(0, Down));
    }

    [Fact]
    public void The_button_is_a_pin_that_may_be_shared_and_is_not_an_app()
    {
        Assert.False(PinTarget.IsApp(PinTarget.Launcher));
        Assert.False(PinTarget.IsLink(PinTarget.Launcher));
        Assert.True(Profile.Allowed(PinTarget.Launcher));
        Assert.False(Profile.Allowed("opalshell:other"));
    }

    [Fact]
    public void Off_until_the_button_or_the_shortcut_is_wanted()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName;
        try
        {
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Null(Open().LauncherShortcut);
            Assert.False(Open().UsesLauncher);
            Open().SetLauncherShortcut(new(ShortcutKeys.Ctrl | ShortcutKeys.Alt, 'A'));
            Assert.Equal("Ctrl+Alt+A", Open().LauncherShortcut.ToString());
            Assert.True(Open().UsesLauncher);
            Open().SetLauncherShortcut(null);
            Open().SavePins([PinTarget.Launcher]);
            Assert.True(Open().UsesLauncher);
        }
        finally { Directory.Delete(folder, true); }
    }
}
