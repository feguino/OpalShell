namespace OpalShell.Core.Tests;

public class PositionTests
{
    static readonly Box Work = new(100, 50, 1920, 1032);

    static DockGeometry Create(DockPosition position, bool reach = false, double scale = 1) => DockGeometry.Create(new Theme(), 3, 2, scale, position, reach);

    /// <summary>The bar at rest, on the screen.</summary>
    static Box Bar(DockGeometry g)
    {
        Box window = g.OnScreen(Work), bar = g.Bar;
        return bar with { X = window.X + bar.X, Y = window.Y + bar.Y };
    }

    [Fact]
    public void A_window_beside_the_dock_does_not_overlap_it()
    {
        Box bar = Bar(Create(DockPosition.Bottom, true));
        Assert.True(Work.Overlaps(bar)); // a maximized window
        Assert.True(new Box(bar.X + 10, bar.Y + 5, 20, 5).Overlaps(bar)); // inside it
        Assert.True(new Box(0, 0, bar.X + 1, bar.Y + 1).Overlaps(bar));
        Assert.False((Work with { Height = bar.Y - Work.Y }).Overlaps(bar)); // ends where the bar begins, over the room for labels
        Assert.False((Work with { Width = bar.X - Work.X }).Overlaps(bar));
        Assert.False((Work with { X = Work.Right }).Overlaps(bar)); // on the next screen
    }

    [Fact]
    public void Icons_rest_on_whole_pixels_at_every_scale()
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 2.25, 0.83 })
            for (int spacing = 0; spacing <= 15; spacing++)
            {
                DockGeometry g = DockGeometry.Create(new Theme { Spacing = spacing }, 3, 2, scale);
                foreach (DockSlot slot in g.Layout.Slots) Whole(g.BarLeft + slot.Center - g.IconSize / 2);
                Whole(g.BarLeft + g.Layout.Separator!.Value);
                Whole(g.IconBottom - g.IconSize);

                void Whole(double at) => Assert.True(at == Math.Round(at), $"{at} at scale {scale} with spacing {spacing}");
            }
    }

    [Theory]
    [InlineData(DockPosition.Bottom)]
    [InlineData(DockPosition.Left)]
    public void A_crowded_dock_shrinks_until_it_fits(DockPosition position)
    {
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
            for (int items = 1; items <= 80; items++)
            {
                DockGeometry g = DockGeometry.Fit(Work, new Theme(), items, 3, scale, position, false, false);
                Assert.InRange(g.Width, 1, g.Upright ? Work.Height : Work.Width);
            }
        Assert.Equal(1.25f, DockGeometry.Fit(Work, new Theme(), 3, 2, 1.25, position, false, false).Scale); // room enough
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
        // The last pixel toward the edge is the last pixel of the usable screen.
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
