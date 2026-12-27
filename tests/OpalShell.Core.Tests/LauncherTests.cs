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

    [Theory]
    [InlineData(4, 10, 1.0)]
    [InlineData(12, 80, 1.0)]
    [InlineData(12, 80, 2.5)]
    [InlineData(99, 999, 1.25)] // from a file edited by hand
    [InlineData(-1, -5, 1.5)]
    public void Chosen_columns_and_space_fit_the_screen_and_change_only_the_grid(int columns, int space, double scale)
    {
        LauncherLook look = new(columns, space);
        LauncherLayout g = LauncherLayout.Create(167, new(0, 0, 1920, 1032), scale, look);
        Assert.InRange(g.Width, 1, 1920);
        Assert.InRange(g.Height, 1, 1032);
        Assert.InRange(g.Columns, 1, look.Limited().Columns);
        if (scale == 1) Assert.Equal(columns, g.Columns);
        Assert.Equal(Grid(167, scale: scale).IconSize, g.IconSize);
        Assert.Equal((int)Math.Round(look.Limited().RowSpace * scale), g.CellHeight - (int)Math.Round(94 * scale));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(22)]
    [InlineData(80)]
    public void Without_names_the_lines_move_together_and_the_panel_keeps_its_size(int space)
    {
        LauncherLayout named = LauncherLayout.Create(167, new(0, 0, 1920, 1032), 1, new(7, space)), g = named with { Names = false };
        Assert.Equal((named.Width, named.Height, named.View), (g.Width, g.Height, g.View));
        Assert.Equal(space, g.CellHeight - g.IconSize);
        Assert.True(g.MaxScroll < named.MaxScroll);
        Assert.Equal(g.MaxScroll, g.Reveal(166, 0));
        Assert.Equal(167, g.Visible(g.MaxScroll).End);
        Assert.Equal(g.View.Height / g.CellHeight * 7, g.Move(0, PageDown));
        foreach (LauncherLayout l in new[] { named, g })
        {
            Assert.InRange(l.Selection.Height, l.IconSize, l.CellHeight - 1);
            Assert.True(l.IconTop + l.IconSize <= (l.CellHeight + l.Selection.Height) / 2); // the mark goes around the icon
        }
    }

    [Fact]
    public void The_look_is_saved()
    {
        string folder = Directory.CreateTempSubdirectory("opal").FullName;
        try
        {
            Preferences Open() => new(folder, folder, () => false, _ => { });
            Assert.Equal(new LauncherLook(7, 22, true), Open().LauncherLook);
            Open().SetLauncherLook(new(10, 500, false));
            Assert.Equal(new LauncherLook(10, LauncherLook.MostSpace, false), Open().LauncherLook);
        }
        finally { Directory.Delete(folder, true); }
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
    [InlineData(10, 0, true, 0, false, false)] // left edge: in front of it
    [InlineData(58, 0, true, 0, true, false)] // middle: into it
    [InlineData(110, 0, true, 1, false, true)] // right edge: behind it
    [InlineData(50, 0, false, 0, false, false)] // folders don't go into anything
    [InlineData(60, 0, false, 1, false, true)]
    [InlineData(6 * 116 + 110, 0, true, 7, false, true)] // the end of a line
    [InlineData(6 * 116 + 58, 2 * 116 + 5, true, 20, false, true)] // after the last one
    public void Dragged_items_go_between_or_into_others(int x, int y, bool mayGroup, int index, bool into, bool atEnd)
    {
        LauncherLayout g = Grid(20);
        Assert.Equal(new LauncherPlace(index, into, atEnd), g.Place(g.View.X + x, g.View.Y + y, 0, mayGroup));
        Assert.Null(g.Place(5, 5, 0, mayGroup));
    }

    [Theory]
    [InlineData(1920, 1032, 1.0)]
    [InlineData(1366, 728, 1.25)]
    [InlineData(1280, 680, 2.0)]
    public void Buttons_are_found_and_overlap_nothing(int width, int height, double scale)
    {
        LauncherLayout g = Grid(100, width, height, scale) with { AccountWidth = (int)(100 * scale) };
        Box panel = new(0, 0, g.Width, g.Height);
        LauncherButton[] all = Enum.GetValues<LauncherButton>();
        foreach (LauncherButton button in all)
        {
            Box b = g.Button(button);
            Assert.True(panel.Contains(b.X, b.Y) && panel.Contains(b.Right - 1, b.Bottom - 1));
            Assert.Equal(button, g.ButtonAt(b.X + b.Width / 2, b.Y + b.Height / 2));
            foreach (Box other in all.Where(o => o != button).Select(g.Button).Append(g.View).Append(g.Search))
                Assert.True(b.Right <= other.X || other.Right <= b.X || b.Bottom <= other.Y || other.Bottom <= b.Y);
        }
        Assert.Null(g.ButtonAt(g.View.X + 5, g.View.Y + 5));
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
