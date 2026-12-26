namespace OpalShell.Core.Tests;

public class PositionTests
{
    static readonly Box Work = new(100, 50, 1920, 1032);

    static DockGeometry Create(DockPosition position, bool reach = false, double scale = 1) => DockGeometry.Create(new Theme(), 3, 2, scale, position, reach);

    /// <summary>The bar at rest, on the screen.</summary>
    static Box Bar(DockGeometry g)
    {
        Box window = g.OnScreen(Work), bar = g.Area((int)g.BarLeft, (int)g.BarTop, (int)g.BarRight, (int)(g.BarTop + g.BarHeight));
        return bar with { X = window.X + bar.X, Y = window.Y + bar.Y };
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(1.5, false)]
    [InlineData(1.5, true)]
    public void The_bar_keeps_the_margin_from_its_edge(double scale, bool reach)
    {
        int margin = (int)(new Theme().BottomMargin * scale);
        Assert.Equal(Work.Bottom - margin, Bar(Create(DockPosition.Bottom, reach, scale)).Bottom);
        Assert.Equal(Work.X + margin, Bar(Create(DockPosition.Left, reach, scale)).X);
        Assert.Equal(Work.Right - margin, Bar(Create(DockPosition.Right, reach, scale)).Right);
    }

    [Theory]
    [InlineData(DockPosition.Bottom)]
    [InlineData(DockPosition.Left)]
    [InlineData(DockPosition.Right)]
    public void The_dock_is_in_the_middle_and_inside_the_screen(DockPosition position)
    {
        DockGeometry g = Create(position);
        Box bar = Bar(g);
        Assert.Equal(g.Upright, bar.Height > bar.Width);
        int off = g.Upright ? bar.Y + bar.Bottom - Work.Y - Work.Bottom : bar.X + bar.Right - Work.X - Work.Right;
        Assert.InRange(off, -3, 3);
        Assert.True(Work.Contains(bar.X, bar.Y) && Work.Contains(bar.Right - 1, bar.Bottom - 1));
    }

    [Theory]
    [InlineData(DockPosition.Bottom)]
    [InlineData(DockPosition.Left)]
    [InlineData(DockPosition.Right)]
    public void Pointing_undoes_placing(DockPosition position)
    {
        DockGeometry g = Create(position, true);
        Box one = g.Area(40, 7, 41, 8);
        Assert.Equal((40, 7), g.FromWindow(one.X, one.Y));
        Box window = g.OnScreen(Work);
        Assert.Equal((window.Width, window.Height), g.Upright ? (g.Depth, g.Width) : (g.Width, g.Depth));
        // The last pixel towards the edge is the last pixel of the usable screen.
        Box last = g.Area(40, g.Edge - 1, 41, g.Edge);
        Assert.Equal(position switch { DockPosition.Bottom => Work.Bottom - 1, DockPosition.Left => Work.X, _ => Work.Right - 1 },
            g.Upright ? window.X + last.X : window.Y + last.Y);
    }

    [Fact]
    public void An_unknown_position_is_the_bottom_and_keeps_the_other_settings()
    {
        string folder = Directory.CreateTempSubdirectory("opalshell").FullName;
        try
        {
            string file = Path.Combine(folder, "settings.json");
            Preferences Open() => new(folder, folder, () => false, _ => { });
            File.WriteAllText(file, """{ "position": "top", "previews": false }""");
            Assert.True(Open() is { Position: DockPosition.Bottom, Previews: false });
            Open().SetPosition(DockPosition.Left);
            Assert.True(Open() is { Position: DockPosition.Left, Previews: false });
            Assert.Contains("\"left\"", File.ReadAllText(file));
        }
        finally { Directory.Delete(folder, true); }
    }
}
